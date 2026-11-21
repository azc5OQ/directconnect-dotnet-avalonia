using DcAvalonia.Core.Common;
using Microsoft.Data.Sqlite;

namespace DcAvalonia.Core.Hashing;

/// <summary>
/// Class that stores file hashes and Tiger tree leaves in an SQLite database, so files are hashed only once.
/// </summary>
public sealed class HashStore : IDisposable
{
    /// <summary>
    /// Constructor that opens or creates hashes.db in the data directory.
    /// </summary>
    public HashStore(String dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        String path = Path.Combine(dataDirectory, "hashes.db");
        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
        };
        this._connection = new SqliteConnection(builder.ToString());
        this._connection.Open();
        this.Execute("PRAGMA journal_mode=WAL;");
        this.Execute("CREATE TABLE IF NOT EXISTS files (path TEXT PRIMARY KEY, size INTEGER NOT NULL, modified INTEGER NOT NULL, root TEXT NOT NULL);");
        this.Execute("CREATE TABLE IF NOT EXISTS trees (root TEXT PRIMARY KEY, size INTEGER NOT NULL, block_size INTEGER NOT NULL, leaves BLOB NOT NULL);");
        // Leaves of files that are downloading. They are kept apart from the leaves of shared files, so a request for the leaves of a
        // shared file never gets the leaves of a partial file, which is offered only while partial file sharing is on.
        this.Execute("CREATE TABLE IF NOT EXISTS download_trees (root TEXT PRIMARY KEY, size INTEGER NOT NULL, block_size INTEGER NOT NULL, leaves BLOB NOT NULL);");
    }

    /// <summary>
    /// Method that loads all file records, keyed by path. A share refresh uses it to avoid one query per file.
    /// </summary>
    public Dictionary<String, HashRecord> LoadAll()
    {
        Dictionary<String, HashRecord> records = new(StringComparer.Ordinal);
        lock (this._sync)
        {
            using SqliteCommand command = this._connection.CreateCommand();
            command.CommandText = "SELECT path, size, modified, root FROM files;";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                HashRecord record = new()
                {
                    Path = reader.GetString(0),
                    Size = reader.GetInt64(1),
                    ModifiedTicks = reader.GetInt64(2),
                    Root = reader.GetString(3),
                };
                records[record.Path] = record;
            }
        }
        return records;
    }

    /// <summary>
    /// Method that stores the hash of a file and its tree leaves.
    /// </summary>
    public void Save(String path, Int64 size, Int64 modifiedTicks, TigerTreeResult tree)
    {
        String root = tree.RootBase32;
        Byte[] leaves = tree.GetLeafBytes();
        lock (this._sync)
        {
            using SqliteTransaction transaction = this._connection.BeginTransaction();
            using SqliteCommand fileCommand = this._connection.CreateCommand();
            fileCommand.Transaction = transaction;
            fileCommand.CommandText = "INSERT OR REPLACE INTO files (path, size, modified, root) VALUES ($path, $size, $modified, $root);";
            fileCommand.Parameters.AddWithValue("$path", path);
            fileCommand.Parameters.AddWithValue("$size", size);
            fileCommand.Parameters.AddWithValue("$modified", modifiedTicks);
            fileCommand.Parameters.AddWithValue("$root", root);
            fileCommand.ExecuteNonQuery();
            using SqliteCommand treeCommand = this._connection.CreateCommand();
            treeCommand.Transaction = transaction;
            treeCommand.CommandText = "INSERT OR REPLACE INTO trees (root, size, block_size, leaves) VALUES ($root, $size, $blockSize, $leaves);";
            treeCommand.Parameters.AddWithValue("$root", root);
            treeCommand.Parameters.AddWithValue("$size", size);
            treeCommand.Parameters.AddWithValue("$blockSize", tree.BlockSize);
            treeCommand.Parameters.AddWithValue("$leaves", leaves);
            treeCommand.ExecuteNonQuery();
            transaction.Commit();
        }
    }

    /// <summary>
    /// Method that returns the stored leaf bytes for a TTH root, or null when the tree is unknown.
    /// </summary>
    public Byte[]? GetLeaves(String root)
    {
        lock (this._sync)
        {
            using SqliteCommand command = this._connection.CreateCommand();
            command.CommandText = "SELECT leaves FROM trees WHERE root = $root;";
            command.Parameters.AddWithValue("$root", root);
            Object? value = command.ExecuteScalar();
            return value as Byte[];
        }
    }

    /// <summary>
    /// Method that stores the leaf hashes another client sent for a file that is downloading, so they are known after a restart.
    /// </summary>
    public void SaveDownloadLeaves(String root, Int64 size, Int64 blockSize, Byte[] leaves)
    {
        lock (this._sync)
        {
            using SqliteCommand command = this._connection.CreateCommand();
            command.CommandText = "INSERT OR REPLACE INTO download_trees (root, size, block_size, leaves) VALUES ($root, $size, $blockSize, $leaves);";
            command.Parameters.AddWithValue("$root", root);
            command.Parameters.AddWithValue("$size", size);
            command.Parameters.AddWithValue("$blockSize", blockSize);
            command.Parameters.AddWithValue("$leaves", leaves);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Method that returns the stored leaf bytes of a file that is downloading, or null when none are stored.
    /// </summary>
    public Byte[]? GetDownloadLeaves(String root)
    {
        lock (this._sync)
        {
            using SqliteCommand command = this._connection.CreateCommand();
            command.CommandText = "SELECT leaves FROM download_trees WHERE root = $root;";
            command.Parameters.AddWithValue("$root", root);
            Object? value = command.ExecuteScalar();
            return value as Byte[];
        }
    }

    /// <summary>
    /// Method that deletes the stored leaves of a file that finished downloading or left the queue.
    /// </summary>
    public void RemoveDownloadLeaves(String root)
    {
        lock (this._sync)
        {
            using SqliteCommand command = this._connection.CreateCommand();
            command.CommandText = "DELETE FROM download_trees WHERE root = $root;";
            command.Parameters.AddWithValue("$root", root);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Method that deletes records of files that are no longer in the share.
    /// </summary>
    public void RemoveMissing(IReadOnlySet<String> existingPaths)
    {
        Dictionary<String, HashRecord> records = this.LoadAll();
        List<String> missing = records.Keys
            .Where(path => !existingPaths.Contains(path))
            .ToList();
        if (missing.Count == 0)
        {
            return;
        }
        lock (this._sync)
        {
            using SqliteTransaction transaction = this._connection.BeginTransaction();
            foreach (String path in missing)
            {
                using SqliteCommand command = this._connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM files WHERE path = $path;";
                command.Parameters.AddWithValue("$path", path);
                command.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        AppLog.Info($"Removed {missing.Count} hash records of files that left the share");
    }

    /// <summary>
    /// Method that closes the database.
    /// </summary>
    public void Dispose()
    {
        lock (this._sync)
        {
            this._connection.Dispose();
        }
    }

    /// <summary>
    /// Method that runs one SQL statement without results.
    /// </summary>
    private void Execute(String sql)
    {
        using SqliteCommand command = this._connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private readonly SqliteConnection _connection;
    private readonly Lock _sync = new();
}
