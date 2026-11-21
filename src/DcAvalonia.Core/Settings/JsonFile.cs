using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that loads and saves objects as indented JSON files.
/// </summary>
public static class JsonFile
{
    /// <summary>
    /// Method that loads an object from a JSON file. When the file is broken the backup copy is read,
    /// and when both are missing or broken a new object is returned.
    /// </summary>
    public static T Load<T>(String path) where T : new()
    {
        T? value = TryRead<T>(path);
        if (value != null)
        {
            return value;
        }
        T? backup = TryRead<T>($"{path}.bak");
        if (backup != null)
        {
            AppLog.Warn($"{Path.GetFileName(path)} could not be read, the backup copy is used");
            return backup;
        }
        return new T();
    }

    /// <summary>
    /// Method that reads one JSON file. It returns null when the file is missing or broken.
    /// </summary>
    private static T? TryRead<T>(String path)
    {
        try
        {
            bool status = File.Exists(path);
            if (!status)
            {
                return default;
            }
            String json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, _options);
        }
        catch (Exception exception)
        {
            AppLog.Error($"Reading {path} failed", exception);
            return default;
        }
    }

    /// <summary>
    /// Method that saves an object to a JSON file through a temporary file, so a crash never leaves half a file.
    /// </summary>
    public static void Save<T>(String path, T value)
    {
        // Two saves of the same file at the same time would both write the temporary file, and one of them would fail,
        // so saves of one file run one after another.
        Lock fileLock = _fileLocks.GetOrAdd(Path.GetFullPath(path), _ => new Lock());
        lock (fileLock)
        {
            SaveUnlocked(path, value);
        }
    }

    /// <summary>
    /// Method that writes the file through a temporary file and keeps the previous version as a backup. The caller holds the lock of the file.
    /// </summary>
    private static void SaveUnlocked<T>(String path, T value)
    {
        try
        {
            String? directory = Path.GetDirectoryName(path);
            if (directory != null)
            {
                Directory.CreateDirectory(directory);
            }
            String temporaryPath = $"{path}.tmp";
            String json = JsonSerializer.Serialize(value, _options);
            File.WriteAllText(temporaryPath, json);

            // The previous version stays as a backup, so a damaged file never loses the favorites or the settings.
            bool exists = File.Exists(path);
            if (exists)
            {
                File.Copy(path, $"{path}.bak", true);
            }
            File.Move(temporaryPath, path, true);
        }
        catch (Exception exception)
        {
            AppLog.Error($"Writing {path} failed", exception);
            throw new IOException($"Saving {Path.GetFileName(path)} failed: {exception.Message}", exception);
        }
    }

    private static readonly ConcurrentDictionary<String, Lock> _fileLocks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };
}
