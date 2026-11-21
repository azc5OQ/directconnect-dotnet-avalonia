using DcAvalonia.Core.Common;
using Microsoft.Data.Sqlite;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that stores the upload history in uploads.db in the data directory. The history stays on this computer.
/// Nothing is recorded and the database file is not created until recording is turned on.
/// Delete removes the database files from the disk.
/// </summary>
public sealed class UploadHistory : IDisposable
{
    /// <summary>
    /// Constructor that stores the database path. The callback says whether new entries are recorded.
    /// </summary>
    public UploadHistory(String dataDirectory, Func<bool> isEnabled)
    {
        this._isEnabled = isEnabled;
        this._path = Path.Combine(dataDirectory, "uploads.db");
    }

    /// <summary>
    /// Method that stores an entry and raises RecordAdded. Nothing is stored while recording is turned off.
    /// </summary>
    public void Add(UploadRecord record)
    {
        bool enabled = this._isEnabled();
        if (!enabled)
        {
            return;
        }
        try
        {
            lock (this._sync)
            {
                SqliteConnection connection = this.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "INSERT INTO uploads (started, finished, nick, hub_name, hub_address, cid, ip, client, kind, file_name, local_path, requested_path, file_size, start_offset, bytes_sent, result) VALUES ($started, $finished, $nick, $hubName, $hubAddress, $cid, $ip, $client, $kind, $fileName, $localPath, $requestedPath, $fileSize, $startOffset, $bytesSent, $result);";
                command.Parameters.AddWithValue("$started", record.StartedAt.Ticks);
                command.Parameters.AddWithValue("$finished", record.FinishedAt.Ticks);
                command.Parameters.AddWithValue("$nick", record.Nick);
                command.Parameters.AddWithValue("$hubName", record.HubName);
                command.Parameters.AddWithValue("$hubAddress", record.HubAddress);
                command.Parameters.AddWithValue("$cid", record.Cid);
                command.Parameters.AddWithValue("$ip", record.Ip);
                command.Parameters.AddWithValue("$client", record.Client);
                command.Parameters.AddWithValue("$kind", (Int32)record.Kind);
                command.Parameters.AddWithValue("$fileName", record.FileName);
                command.Parameters.AddWithValue("$localPath", record.LocalPath);
                command.Parameters.AddWithValue("$requestedPath", record.RequestedPath);
                command.Parameters.AddWithValue("$fileSize", record.FileSize);
                command.Parameters.AddWithValue("$startOffset", record.StartOffset);
                command.Parameters.AddWithValue("$bytesSent", record.BytesSent);
                command.Parameters.AddWithValue("$result", (Int32)record.Result);
                command.ExecuteNonQuery();
                using SqliteCommand idCommand = connection.CreateCommand();
                idCommand.CommandText = "SELECT last_insert_rowid();";
                record.Id = (Int64)(idCommand.ExecuteScalar() ?? 0L);
            }
        }
        catch (SqliteException exception)
        {
            AppLog.Error($"Storing the upload of {record.FileName} to {record.Nick} failed", exception);
            return;
        }
        this.RecordAdded?.Invoke(this, record);
    }

    /// <summary>
    /// Method that returns the newest entries, newest first. It returns an empty list when no history file exists.
    /// </summary>
    public List<UploadRecord> GetRecent(Int32 limit)
    {
        List<UploadRecord> records = [];
        lock (this._sync)
        {
            bool exists = this._connection != null || File.Exists(this._path);
            if (!exists)
            {
                return records;
            }
            SqliteConnection connection = this.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT started, finished, nick, hub_name, hub_address, cid, ip, client, kind, file_name, local_path, requested_path, file_size, start_offset, bytes_sent, result, id FROM uploads ORDER BY started DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$limit", limit);
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                records.Add(ReadRecord(reader));
            }
        }
        return records;
    }

    /// <summary>
    /// Method that removes entries older than the given number of days. Zero or less keeps everything.
    /// </summary>
    public void Prune(Int32 days)
    {
        if (days <= 0)
        {
            return;
        }
        Int64 limit = DateTime.Now.AddDays(-days).Ticks;
        lock (this._sync)
        {
            bool exists = this._connection != null || File.Exists(this._path);
            if (!exists)
            {
                return;
            }
            SqliteConnection connection = this.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "DELETE FROM uploads WHERE started < $limit;";
            command.Parameters.AddWithValue("$limit", limit);
            Int32 removed = command.ExecuteNonQuery();
            AppLog.Info($"Removed {removed} upload history entries older than {days} days");
        }
    }

    /// <summary>
    /// Method that closes the database and deletes its files, so no entry is left on the disk.
    /// A new file is created only when recording is on and the next upload is recorded.
    /// </summary>
    public void Delete()
    {
        lock (this._sync)
        {
            this.Close();
            // The write-ahead log and the shared memory file can still hold entries, so they go too.
            foreach (String path in new[] { this._path, $"{this._path}-wal", $"{this._path}-shm" })
            {
                File.Delete(path);
            }
        }
        AppLog.Info("Upload history deleted");
        this.Cleared?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that closes the database.
    /// </summary>
    public void Dispose()
    {
        lock (this._sync)
        {
            this.Close();
        }
    }

    /// <summary>
    /// Method that opens the database on first use and creates the table. The caller holds the lock.
    /// </summary>
    private SqliteConnection Open()
    {
        if (this._connection != null)
        {
            return this._connection;
        }
        String? directory = Path.GetDirectoryName(this._path);
        if (directory != null)
        {
            Directory.CreateDirectory(directory);
        }
        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = this._path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
        };
        SqliteConnection connection = new(builder.ToString());
        connection.Open();
        Execute(connection, "PRAGMA journal_mode=WAL;");
        Execute(connection, "CREATE TABLE IF NOT EXISTS uploads (id INTEGER PRIMARY KEY AUTOINCREMENT, started INTEGER NOT NULL, finished INTEGER NOT NULL, nick TEXT NOT NULL, hub_name TEXT NOT NULL, hub_address TEXT NOT NULL, cid TEXT NOT NULL, ip TEXT NOT NULL, client TEXT NOT NULL, kind INTEGER NOT NULL, file_name TEXT NOT NULL, local_path TEXT NOT NULL, requested_path TEXT NOT NULL, file_size INTEGER NOT NULL, start_offset INTEGER NOT NULL, bytes_sent INTEGER NOT NULL, result INTEGER NOT NULL);");
        Execute(connection, "CREATE INDEX IF NOT EXISTS uploads_started ON uploads (started);");
        this._connection = connection;
        return connection;
    }

    /// <summary>
    /// Method that closes the database if it is open. The caller holds the lock.
    /// </summary>
    private void Close()
    {
        if (this._connection == null)
        {
            return;
        }
        this._connection.Dispose();
        this._connection = null;
    }

    /// <summary>
    /// Method that runs a statement without parameters.
    /// </summary>
    private static void Execute(SqliteConnection connection, String sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Method that reads one entry from the current row.
    /// </summary>
    private static UploadRecord ReadRecord(SqliteDataReader reader)
    {
        return new UploadRecord
        {
            StartedAt = new DateTime(reader.GetInt64(0)),
            FinishedAt = new DateTime(reader.GetInt64(1)),
            Nick = reader.GetString(2),
            HubName = reader.GetString(3),
            HubAddress = reader.GetString(4),
            Cid = reader.GetString(5),
            Ip = reader.GetString(6),
            Client = reader.GetString(7),
            Kind = (UploadKind)reader.GetInt32(8),
            FileName = reader.GetString(9),
            LocalPath = reader.GetString(10),
            RequestedPath = reader.GetString(11),
            FileSize = reader.GetInt64(12),
            StartOffset = reader.GetInt64(13),
            BytesSent = reader.GetInt64(14),
            Result = (UploadResult)reader.GetInt32(15),
            Id = reader.GetInt64(16),
        };
    }

    /// <summary>
    /// Whether the history file exists on the disk.
    /// </summary>
    public bool HasFile => File.Exists(this._path);

    /// <summary>
    /// Full path of the history file.
    /// </summary>
    public String FilePath => this._path;

    /// <summary>
    /// Event raised after an entry was stored. It is raised on the network task.
    /// </summary>
    public event EventHandler<UploadRecord>? RecordAdded;

    /// <summary>
    /// Event raised after the history was deleted.
    /// </summary>
    public event EventHandler? Cleared;

    private readonly String _path;
    private readonly Func<bool> _isEnabled;
    private readonly Lock _sync = new();
    private SqliteConnection? _connection;
}
