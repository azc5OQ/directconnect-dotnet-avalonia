using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using DcAvalonia.Core.Common;
using ICSharpCode.SharpZipLib.BZip2;

namespace DcAvalonia.Core.HubList;

/// <summary>
/// Class that downloads public hub lists (hublist.xml.bz2), parses them and keeps the last copy on disk.
/// </summary>
public class PublicHubListService
{
    /// <summary>
    /// Constructor that stores the folder for cached lists.
    /// </summary>
    public PublicHubListService(String dataDirectory)
    {
        this._cacheDirectory = Path.Combine(dataDirectory, "hublists");
        this._http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        this._http.DefaultRequestHeaders.UserAgent.ParseAdd($"{DcClient.ApplicationTag}/{DcClient.ApplicationVersion}");
    }

    /// <summary>
    /// Method that downloads and parses a list. When the download fails the cached copy is used.
    /// </summary>
    public async Task<IReadOnlyList<PublicHubEntry>> LoadAsync(String url, CancellationToken cancellationToken)
    {
        AppLog.Info($"Loading hub list {url}");
        String cachePath = this.GetCachePath(url);
        try
        {
            Byte[] data = await this._http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
            List<PublicHubEntry> hubs = Parse(data);
            Directory.CreateDirectory(this._cacheDirectory);
            await File.WriteAllBytesAsync(cachePath, data, cancellationToken).ConfigureAwait(false);
            this.LastLoadedFromCache = false;
            return hubs;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or XmlException or IOException)
        {
            AppLog.Warn($"Hub list {url} failed: {exception.Message}");
            bool status = File.Exists(cachePath);
            if (!status)
            {
                throw new IOException($"The hub list could not be loaded: {exception.Message}", exception);
            }
            Byte[] cached = await File.ReadAllBytesAsync(cachePath, cancellationToken).ConfigureAwait(false);
            this.LastLoadedFromCache = true;
            return Parse(cached);
        }
    }

    /// <summary>
    /// Method that parses a hub list, compressed with bzip2 or plain XML.
    /// </summary>
    public static List<PublicHubEntry> Parse(Byte[] data)
    {
        bool isBzip2 = data.Length > 3 && data[0] == (Byte)'B' && data[1] == (Byte)'Z' && data[2] == (Byte)'h';
        Byte[] xml = isBzip2 ? Decompress(data) : data;
        List<PublicHubEntry> hubs = [];
        using MemoryStream stream = new(xml);
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Ignore,
            IgnoreComments = true,
            CheckCharacters = false,
        };
        using XmlReader reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            bool isHub = reader.NodeType == XmlNodeType.Element && String.Equals(reader.LocalName, "Hub", StringComparison.OrdinalIgnoreCase);
            if (!isHub)
            {
                continue;
            }
            PublicHubEntry? hub = ReadHub(reader);
            if (hub != null)
            {
                hubs.Add(hub);
            }
        }
        return hubs;
    }

    /// <summary>
    /// Method that reads the attributes of one Hub element. Attribute names differ in case between lists, so they are compared without case.
    /// </summary>
    private static PublicHubEntry? ReadHub(XmlReader reader)
    {
        PublicHubEntry hub = new();
        bool hasAttribute = reader.MoveToFirstAttribute();
        while (hasAttribute)
        {
            String name = reader.LocalName.ToLowerInvariant();
            String value = reader.Value;
            switch (name)
            {
                case "name":
                    hub.Name = Windows1251Repair.Repair(value);
                    break;
                case "address":
                    hub.Address = value;
                    break;
                case "description":
                    hub.Description = Windows1251Repair.Repair(value);
                    break;
                case "country":
                    hub.Country = value;
                    break;
                case "users":
                    hub.Users = (Int32)ParseNumber(value);
                    break;
                case "shared":
                    hub.Shared = ParseNumber(value);
                    break;
                case "minshare":
                    hub.MinShare = ParseNumber(value);
                    break;
                case "minslots":
                    hub.MinSlots = (Int32)ParseNumber(value);
                    break;
                case "maxusers":
                    hub.MaxUsers = (Int32)ParseNumber(value);
                    break;
                case "reliability":
                    hub.Reliability = ParseDouble(value);
                    break;
            }
            hasAttribute = reader.MoveToNextAttribute();
        }
        reader.MoveToElement();

        // Some lists add notes with web links as rows. Only NMDC and ADC addresses are hubs.
        bool isWebLink = hub.Address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || hub.Address.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (hub.Address.Length == 0 || isWebLink)
        {
            return null;
        }
        return hub;
    }

    /// <summary>
    /// Method that decompresses bzip2 data.
    /// </summary>
    private static Byte[] Decompress(Byte[] data)
    {
        using MemoryStream input = new(data);
        using BZip2InputStream bzip = new(input);
        using MemoryStream output = new();
        bzip.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>
    /// Method that parses a whole number. Some lists write sizes with a fraction, so the value is read as a double first.
    /// </summary>
    private static Int64 ParseNumber(String text)
    {
        Double value = ParseDouble(text);
        return (Int64)value;
    }

    /// <summary>
    /// Method that parses a number with a dot as the decimal separator, returning zero for invalid text.
    /// </summary>
    private static Double ParseDouble(String text)
    {
        Double value = 0;
        Double.TryParse(text.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return value;
    }

    /// <summary>
    /// Method that returns the cache file path for a list address.
    /// </summary>
    private String GetCachePath(String url)
    {
        Byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        String name = Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        return Path.Combine(this._cacheDirectory, $"{name}.xml.bz2");
    }

    /// <summary>
    /// Whether the last LoadAsync call returned the cached copy.
    /// </summary>
    public bool LastLoadedFromCache { get; private set; }

    private readonly String _cacheDirectory;
    private readonly HttpClient _http;
}
