namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that parses a hub address such as dchub://host:411, nmdcs://host:411, adc://host:1511 or adcs://host:1511/?kp=SHA256/...
/// </summary>
public class HubAddress
{
    private const Int32 DefaultPort = 411;

    /// <summary>
    /// Method that parses an address. An address without a scheme is treated as NMDC. It returns null for an invalid address.
    /// </summary>
    public static HubAddress? Parse(String text)
    {
        String trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }
        Int32 schemeEnd = trimmed.IndexOf("://", StringComparison.Ordinal);
        String withScheme = schemeEnd < 0 ? $"dchub://{trimmed}" : trimmed;
        Uri? uri = null;
        bool status = Uri.TryCreate(withScheme, UriKind.Absolute, out uri);
        if (!status || uri == null || uri.Host.Length == 0)
        {
            return null;
        }
        String scheme = uri.Scheme.ToLowerInvariant();
        HubAddress address = new()
        {
            Host = uri.Host.Trim('[', ']'),
            Port = uri.Port > 0 ? uri.Port : DefaultPort,
        };
        switch (scheme)
        {
            case "dchub":
            case "nmdc":
                address.IsAdc = false;
                address.UseTls = false;
                break;
            case "nmdcs":
                address.IsAdc = false;
                address.UseTls = true;
                break;
            case "adc":
                address.IsAdc = true;
                address.UseTls = false;
                break;
            case "adcs":
                address.IsAdc = true;
                address.UseTls = true;
                break;
            default:
                return null;
        }
        address.Keyprint = ReadKeyprint(uri.Query);
        return address;
    }

    /// <summary>
    /// Method that reads the kp parameter from the query part of the address.
    /// </summary>
    private static String? ReadKeyprint(String query)
    {
        String trimmed = query.TrimStart('?');
        foreach (String pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            bool isKeyprint = pair.StartsWith("kp=", StringComparison.OrdinalIgnoreCase);
            if (!isKeyprint)
            {
                continue;
            }
            return Uri.UnescapeDataString(pair.Substring(3));
        }
        return null;
    }

    /// <summary>
    /// Method that returns the address in its normal form, for example adcs://host:1511.
    /// </summary>
    public override String ToString()
    {
        String scheme = this.IsAdc ? (this.UseTls ? "adcs" : "adc") : (this.UseTls ? "nmdcs" : "dchub");
        String host = this.Host.Contains(':') ? $"[{this.Host}]" : this.Host;
        String keyprint = this.Keyprint == null ? String.Empty : $"/?kp={this.Keyprint}";
        return $"{scheme}://{host}:{this.Port}{keyprint}";
    }

    /// <summary>
    /// Host name or IP address.
    /// </summary>
    public String Host { get; set; } = String.Empty;

    /// <summary>
    /// TCP port.
    /// </summary>
    public Int32 Port { get; set; }

    /// <summary>
    /// Whether the hub speaks ADC. False means NMDC.
    /// </summary>
    public bool IsAdc { get; set; }

    /// <summary>
    /// Whether the connection uses TLS.
    /// </summary>
    public bool UseTls { get; set; }

    /// <summary>
    /// Expected certificate keyprint in the "SHA256/base32" form, or null.
    /// </summary>
    public String? Keyprint { get; set; }
}
