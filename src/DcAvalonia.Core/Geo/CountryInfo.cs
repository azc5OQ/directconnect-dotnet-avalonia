namespace DcAvalonia.Core.Geo;

/// <summary>
/// Class that holds the country of an IP address.
/// </summary>
/// <param name="Code">Two-letter ISO 3166 country code in upper case, for example "DE".</param>
/// <param name="Name">English name of the country.</param>
public sealed record CountryInfo(String Code, String Name);
