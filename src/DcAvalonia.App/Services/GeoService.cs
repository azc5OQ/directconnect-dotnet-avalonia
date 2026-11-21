using System.Globalization;
using Avalonia.Platform;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Geo;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that loads the country database and finds the country of an IP address for the flags next to nicks.
/// The database built into the app is used until the user loads another file, which the app keeps in its data folder.
/// </summary>
public static class GeoService
{
    /// <summary>
    /// Address of the database built into the app.
    /// </summary>
    public const String BuiltInDatabaseUri = "avares://DcAvalonia/Assets/GeoIP/GeoLite2-Country.mmdb";

    /// <summary>
    /// Name of the loaded database file inside the data folder.
    /// </summary>
    public const String LoadedFileName = "country.mmdb";

    /// <summary>
    /// Method that sets the data folder and whether flags are shown.
    /// </summary>
    public static void Configure(String dataDirectory, bool enabled)
    {
        GeoService._loadedFilePath = Path.Combine(dataDirectory, GeoService.LoadedFileName);
        GeoService.SetEnabled(enabled);
    }

    /// <summary>
    /// Method that turns the flags on or off. The database is read in the background the first time flags are turned on.
    /// </summary>
    public static void SetEnabled(bool enabled)
    {
        GeoService.IsEnabled = enabled;
        if (enabled)
        {
            GeoService.StartLoading();
        }
        GeoService.Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Method that returns the country of an IP address, or null when flags are off, the database is not read yet or the address is unknown.
    /// </summary>
    public static CountryInfo? Find(String ip)
    {
        CountryLookup? lookup = GeoService._lookup;
        if (!GeoService.IsEnabled || lookup == null || ip.Length == 0)
        {
            return null;
        }
        try
        {
            return lookup.Find(ip);
        }
        catch (Exception exception) when (GeoService.IsDatabaseError(exception))
        {
            // A damaged file can fail for every user, so only the first failure is logged.
            if (!GeoService._reportedLookupError)
            {
                GeoService._reportedLookupError = true;
                AppLog.Warn($"Looking up the country of {ip} failed: {exception.Message}");
            }
            return null;
        }
    }

    /// <summary>
    /// Method that copies a database file into the data folder and uses it. It returns an error message, or null on success.
    /// </summary>
    public static async Task<String?> LoadFileAsync(Stream source)
    {
        String target = GeoService._loadedFilePath;
        String temporary = $"{target}.new";
        try
        {
            await using (FileStream output = File.Create(temporary))
            {
                await source.CopyToAsync(output);
            }
            Byte[] data = await File.ReadAllBytesAsync(temporary);
            CountryLookup lookup = await Task.Run(() => GeoService.CreateLookup(data));
            File.Move(temporary, target, true);
            GeoService.Use(lookup, true);
            AppLog.Info($"Loaded the country database {lookup.DatabaseType} built {lookup.BuildDate:yyyy-MM-dd}");
            return null;
        }
        catch (Exception exception) when (GeoService.IsDatabaseError(exception))
        {
            GeoService.TryDelete(temporary);
            AppLog.Warn($"Loading a country database failed: {exception.Message}");
            return $"The file is not a country database the app can read: {exception.Message}";
        }
    }

    /// <summary>
    /// Method that deletes the loaded database file and goes back to the database built into the app.
    /// </summary>
    public static async Task UseBuiltInAsync()
    {
        GeoService.TryDelete(GeoService._loadedFilePath);
        CountryLookup? lookup = await Task.Run(GeoService.TryLoadBuiltIn);
        GeoService.Use(lookup, false);
    }

    /// <summary>
    /// Method that starts reading the database in the background once.
    /// </summary>
    private static void StartLoading()
    {
        lock (GeoService._sync)
        {
            if (GeoService._loadStarted)
            {
                return;
            }
            GeoService._loadStarted = true;
        }
        Task.Run(GeoService.LoadInBackground);
    }

    /// <summary>
    /// Method that reads the loaded file, or the built-in database when there is none, and hands the result to the interface thread.
    /// </summary>
    private static void LoadInBackground()
    {
        CountryLookup? loaded = GeoService.TryLoadFile(GeoService._loadedFilePath);
        bool isLoadedFile = loaded != null;
        CountryLookup? lookup = loaded ?? GeoService.TryLoadBuiltIn();
        UiDispatcher.Post(() => GeoService.Use(lookup, isLoadedFile));
    }

    /// <summary>
    /// Method that reads a database file, or returns null when it is missing or cannot be read.
    /// </summary>
    private static CountryLookup? TryLoadFile(String path)
    {
        bool exists = File.Exists(path);
        if (!exists)
        {
            return null;
        }
        try
        {
            Byte[] data = File.ReadAllBytes(path);
            return GeoService.CreateLookup(data);
        }
        catch (Exception exception) when (GeoService.IsDatabaseError(exception))
        {
            AppLog.Warn($"Reading the country database {path} failed: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Method that reads the database built into the app.
    /// </summary>
    private static CountryLookup? TryLoadBuiltIn()
    {
        try
        {
            using Stream stream = AssetLoader.Open(new Uri(GeoService.BuiltInDatabaseUri));
            using MemoryStream memory = new();
            stream.CopyTo(memory);
            return GeoService.CreateLookup(memory.ToArray());
        }
        catch (Exception exception) when (GeoService.IsDatabaseError(exception) || exception is FileNotFoundException)
        {
            AppLog.Warn($"Reading the built-in country database failed: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Method that reads a database and checks it with one lookup, so a damaged file fails here and not for each user.
    /// </summary>
    private static CountryLookup CreateLookup(Byte[] data)
    {
        CountryLookup lookup = new(data);
        lookup.Find("8.8.8.8");
        return lookup;
    }

    /// <summary>
    /// Method that switches to a database and tells the open hubs to update their flags.
    /// </summary>
    private static void Use(CountryLookup? lookup, bool isLoadedFile)
    {
        GeoService._lookup = lookup;
        GeoService._isLoadedFile = lookup != null && isLoadedFile;
        GeoService._reportedLookupError = false;
        GeoService.Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Method that deletes a file and logs a failure.
    /// </summary>
    private static void TryDelete(String path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Deleting {path} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that checks whether an exception comes from a missing, locked or damaged database file.
    /// </summary>
    private static bool IsDatabaseError(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException;
    }

    /// <summary>
    /// Text that describes the database in use.
    /// </summary>
    public static String DatabaseText
    {
        get
        {
            CountryLookup? lookup = GeoService._lookup;
            if (lookup == null)
            {
                return GeoService._loadStarted ? "The country database could not be read. The log has the reason." : "The database is read when flags are turned on.";
            }
            String source = GeoService._isLoadedFile ? "loaded from a file" : "built into the app";
            String built = lookup.BuildDate.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            return $"{lookup.DatabaseType}, built on {built}, {source}.";
        }
    }

    /// <summary>
    /// Whether a database file loaded by the user is in use.
    /// </summary>
    public static bool IsLoadedFile => GeoService._isLoadedFile;

    /// <summary>
    /// Whether flags are shown.
    /// </summary>
    public static bool IsEnabled { get; private set; }

    /// <summary>
    /// Event raised on the interface thread when flags are turned on or off or another database is in use.
    /// </summary>
    public static event EventHandler? Changed;

    private static readonly Object _sync = new();
    private static String _loadedFilePath = LoadedFileName;
    private static bool _loadStarted;
    private static bool _isLoadedFile;
    private static bool _reportedLookupError;
    private static volatile CountryLookup? _lookup;
}
