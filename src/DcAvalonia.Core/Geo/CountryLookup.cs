using System.Net;

namespace DcAvalonia.Core.Geo;

/// <summary>
/// Class that finds the country of an IP address in a MaxMind DB country database, such as DB-IP Lite or GeoLite2 Country.
/// The lookup runs on this device. No address leaves it.
/// </summary>
public sealed class CountryLookup
{
    /// <summary>
    /// Constructor that reads the database from memory.
    /// </summary>
    public CountryLookup(Byte[] data)
    {
        this._reader = new MmdbReader(data);
    }

    /// <summary>
    /// Method that returns the country of an IP address, or null for unknown, local and invalid addresses.
    /// </summary>
    public CountryInfo? Find(String ip)
    {
        IPAddress? address = null;
        bool parsed = IPAddress.TryParse(ip, out address);
        if (!parsed || address == null)
        {
            return null;
        }
        Int32 offset = this._reader.FindDataOffset(address);
        if (offset < 0)
        {
            return null;
        }
        CountryInfo? cached = null;
        bool isCached = false;
        lock (this._cache)
        {
            isCached = this._cache.TryGetValue(offset, out cached);
        }
        if (isCached)
        {
            return cached;
        }
        Object? record = this._reader.DecodeAt(offset);
        CountryInfo? found = CountryLookup.ReadCountry(record);
        lock (this._cache)
        {
            this._cache[offset] = found;
        }
        return found;
    }

    /// <summary>
    /// Method that reads the country code and English name from a database record.
    /// </summary>
    private static CountryInfo? ReadCountry(Object? record)
    {
        Dictionary<String, Object?>? map = record as Dictionary<String, Object?>;
        if (map == null)
        {
            return null;
        }
        // Some networks only have the country they are registered in, for example anycast networks.
        Dictionary<String, Object?>? country = (map.GetValueOrDefault("country") ?? map.GetValueOrDefault("registered_country")) as Dictionary<String, Object?>;
        String? code = country?.GetValueOrDefault("iso_code") as String;
        if (country == null || String.IsNullOrEmpty(code))
        {
            return null;
        }
        Dictionary<String, Object?>? names = country.GetValueOrDefault("names") as Dictionary<String, Object?>;
        String name = names?.GetValueOrDefault("en") as String ?? code;
        return new CountryInfo(code.ToUpperInvariant(), name);
    }

    /// <summary>
    /// Type of the database, for example "DBIP-Country-Lite".
    /// </summary>
    public String DatabaseType => this._reader.DatabaseType;

    /// <summary>
    /// Time the database was built, in UTC.
    /// </summary>
    public DateTime BuildDate => this._reader.BuildDate;

    private readonly MmdbReader _reader;
    private readonly Dictionary<Int32, CountryInfo?> _cache = [];
}
