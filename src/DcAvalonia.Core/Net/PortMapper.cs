using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that asks the router of the local network to forward the TCP and UDP port of the client to this computer,
/// so other clients can connect to it without a manual setting in the router. This is called port mapping.
/// Two methods are tried in this order: NAT-PMP, one small UDP request to the router, and UPnP, where the router is found
/// with a search message on the local network and then called over HTTP. The mapping has a lifetime, is renewed by the caller
/// and is removed when the client closes.
/// </summary>
public sealed class PortMapper
{
    private const Int32 NatPmpPort = 5351;
    private const Int32 LifetimeSeconds = 3600;
    private const String MappingName = "DC++ Avalonia";

    /// <summary>
    /// Constructor for normal use. The router is the default gateway of the network connection.
    /// </summary>
    public PortMapper()
    {
    }

    /// <summary>
    /// Constructor that names the router address and its NAT-PMP port, used by tests.
    /// </summary>
    internal PortMapper(IPAddress gateway, Int32 natPmpPort)
    {
        this._gatewayOverride = gateway;
        this._natPmpPort = natPmpPort;
    }

    /// <summary>
    /// Method that maps both ports. It returns true when the router forwards them and reports a public address.
    /// A router that itself has a private address, which is the case behind a second router or a provider that shares
    /// one public address between customers, cannot make the client reachable, so that counts as not mapped.
    /// </summary>
    public async Task<bool> MapAsync(Int32 tcpPort, Int32 udpPort, CancellationToken cancellationToken)
    {
        this.TcpPort = tcpPort;
        this.UdpPort = udpPort;
        this.IsMapped = false;
        this.Method = String.Empty;
        this.ExternalAddress = String.Empty;
        (IPAddress? Gateway, IPAddress? Local) route = this.FindRoute();
        if (route.Gateway == null || route.Local == null)
        {
            this.FailureReason = "No router was found on the network connection.";
            return false;
        }
        bool mapped = false;
        try
        {
            mapped = await this.MapWithNatPmpAsync(route.Gateway, cancellationToken).ConfigureAwait(false);
            if (!mapped && this._gatewayOverride == null)
            {
                mapped = await this.MapWithUpnpAsync(route.Local, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is SocketException or IOException or HttpRequestException or System.Xml.XmlException or FormatException)
        {
            AppLog.Info($"Port mapping failed: {exception.Message}");
        }
        if (!mapped)
        {
            this.FailureReason = "The router did not open the ports. Its UPnP or NAT-PMP function may be turned off.";
            return false;
        }
        bool isPublic = IsPublicAddress(this.ExternalAddress);
        if (!isPublic)
        {
            AppLog.Info($"The router opened the ports with {this.Method}, but its own address {this.ExternalAddress} is not a public address");
            this.FailureReason = $"The router opened the ports, but its own address {this.ExternalAddress} is not reachable from the internet. Your internet provider or a second router is in between.";
            return false;
        }
        this.IsMapped = true;
        this.FailureReason = String.Empty;
        AppLog.Info($"The router forwards TCP {tcpPort} and UDP {udpPort} to this computer ({this.Method}), public address {this.ExternalAddress}");
        return true;
    }

    /// <summary>
    /// Method that removes the mapping from the router. Errors are ignored, since the mapping also ends with its lifetime.
    /// </summary>
    public async Task RemoveAsync()
    {
        if (this.Method.Length == 0)
        {
            return;
        }
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(3));
        try
        {
            if (this.Method == "NAT-PMP" && this._natPmpGateway != null)
            {
                await this.SendNatPmpMappingAsync(this._natPmpGateway, 2, this.TcpPort, 0, limit.Token).ConfigureAwait(false);
                await this.SendNatPmpMappingAsync(this._natPmpGateway, 1, this.UdpPort, 0, limit.Token).ConfigureAwait(false);
                if (this.IsExtraUdpMapped)
                {
                    await this.SendNatPmpMappingAsync(this._natPmpGateway, 1, this.ExtraUdpPort, 0, limit.Token).ConfigureAwait(false);
                }
            }
            if (this.Method == "UPnP" && this._controlUrl != null)
            {
                await this.CallUpnpAsync("DeletePortMapping", DeleteArguments(this.TcpPort, "TCP"), limit.Token).ConfigureAwait(false);
                await this.CallUpnpAsync("DeletePortMapping", DeleteArguments(this.UdpPort, "UDP"), limit.Token).ConfigureAwait(false);
                if (this.IsExtraUdpMapped)
                {
                    await this.CallUpnpAsync("DeletePortMapping", DeleteArguments(this.ExtraUdpPort, "UDP"), limit.Token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is SocketException or IOException or HttpRequestException or OperationCanceledException)
        {
            AppLog.Info($"Removing the port mapping failed: {exception.Message}");
        }
        this.IsMapped = false;
        this.IsExtraUdpMapped = false;
        this.Method = String.Empty;
    }

    /// <summary>
    /// Method that tells whether an IPv4 address can be reached from the internet. Private ranges, the range providers use
    /// for shared addresses (100.64.0.0/10), loopback and link-local addresses cannot.
    /// </summary>
    public static bool IsPublicAddress(String text)
    {
        IPAddress? address = null;
        bool status = IPAddress.TryParse(text, out address);
        if (!status || address == null || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }
        Byte[] parts = address.GetAddressBytes();
        bool isPrivate = parts[0] == 10
            || (parts[0] == 172 && parts[1] >= 16 && parts[1] <= 31)
            || (parts[0] == 192 && parts[1] == 168)
            || (parts[0] == 100 && parts[1] >= 64 && parts[1] <= 127)
            || (parts[0] == 169 && parts[1] == 254)
            || parts[0] == 127
            || parts[0] == 0;
        return !isPrivate;
    }

    /// <summary>
    /// Method that finds the control address of the port mapping service in the description a UPnP router publishes.
    /// It returns null when the description names no such service.
    /// </summary>
    internal static (Uri ControlUrl, String ServiceType)? FindControlUrl(String descriptionXml, Uri location)
    {
        XDocument document = XDocument.Parse(descriptionXml);
        String? urlBase = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "URLBase")?.Value.Trim();
        Uri baseUri = String.IsNullOrEmpty(urlBase) ? location : new Uri(urlBase);
        foreach (XElement service in document.Descendants().Where(element => element.Name.LocalName == "service"))
        {
            String type = service.Elements().FirstOrDefault(element => element.Name.LocalName == "serviceType")?.Value.Trim() ?? String.Empty;
            bool isMappingService = type.Contains(":WANIPConnection:", StringComparison.Ordinal) || type.Contains(":WANPPPConnection:", StringComparison.Ordinal);
            if (!isMappingService)
            {
                continue;
            }
            String control = service.Elements().FirstOrDefault(element => element.Name.LocalName == "controlURL")?.Value.Trim() ?? String.Empty;
            if (control.Length == 0)
            {
                continue;
            }
            return (new Uri(baseUri, control), type);
        }
        return null;
    }

    /// <summary>
    /// Method that returns the router and the own address on the network connection that has a default gateway.
    /// </summary>
    private (IPAddress? Gateway, IPAddress? Local) FindRoute()
    {
        if (this._gatewayOverride != null)
        {
            return (this._gatewayOverride, IPAddress.Loopback);
        }
        foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }
            IPInterfaceProperties properties = adapter.GetIPProperties();
            IPAddress? gateway = properties.GatewayAddresses
                .Select(entry => entry.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any));
            IPAddress? local = properties.UnicastAddresses
                .Select(entry => entry.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
            if (gateway != null && local != null)
            {
                return (gateway, local);
            }
        }
        return (null, null);
    }

    /// <summary>
    /// Method that maps both ports with NAT-PMP and reads the public address of the router. It returns false when the router does not answer.
    /// </summary>
    private async Task<bool> MapWithNatPmpAsync(IPAddress gateway, CancellationToken cancellationToken)
    {
        Byte[]? addressReply = await this.ExchangeNatPmpAsync(gateway, [0, 0], 12, cancellationToken).ConfigureAwait(false);
        if (addressReply == null || BinaryPrimitives.ReadUInt16BigEndian(addressReply.AsSpan(2)) != 0)
        {
            return false;
        }
        String external = new IPAddress(addressReply.AsSpan(8, 4)).ToString();
        bool tcpMapped = await this.SendNatPmpMappingAsync(gateway, 2, this.TcpPort, LifetimeSeconds, cancellationToken).ConfigureAwait(false);
        bool udpMapped = tcpMapped && await this.SendNatPmpMappingAsync(gateway, 1, this.UdpPort, LifetimeSeconds, cancellationToken).ConfigureAwait(false);
        if (!udpMapped)
        {
            return false;
        }
        if (this.ExtraUdpPort > 0)
        {
            this.IsExtraUdpMapped = await this.SendNatPmpMappingAsync(gateway, 1, this.ExtraUdpPort, LifetimeSeconds, cancellationToken).ConfigureAwait(false);
        }
        this._natPmpGateway = gateway;
        this.ExternalAddress = external;
        this.Method = "NAT-PMP";
        return true;
    }

    /// <summary>
    /// Method that sends one NAT-PMP mapping request. The operation is 1 for UDP and 2 for TCP, and a lifetime of zero removes the mapping.
    /// It returns true when the router accepted the request and uses the same port number outside as inside,
    /// since other clients are told the inside number.
    /// </summary>
    private async Task<bool> SendNatPmpMappingAsync(IPAddress gateway, Byte operation, Int32 port, Int32 lifetime, CancellationToken cancellationToken)
    {
        Byte[] request = new Byte[12];
        request[1] = operation;
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(4), (UInt16)port);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(6), (UInt16)(lifetime == 0 ? 0 : port));
        BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(8), (UInt32)lifetime);
        Byte[]? reply = await this.ExchangeNatPmpAsync(gateway, request, 16, cancellationToken).ConfigureAwait(false);
        if (reply == null || BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(2)) != 0)
        {
            return false;
        }
        Int32 externalPort = BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(10));
        return lifetime == 0 || externalPort == port;
    }

    /// <summary>
    /// Method that sends a NAT-PMP request and waits for the answer, with three attempts and a longer wait each time.
    /// It returns null when no answer of the expected length arrives.
    /// </summary>
    private async Task<Byte[]?> ExchangeNatPmpAsync(IPAddress gateway, Byte[] request, Int32 replyLength, CancellationToken cancellationToken)
    {
        using UdpClient socket = new(AddressFamily.InterNetwork);
        IPEndPoint target = new(gateway, this._natPmpPort);
        Int32 waitMilliseconds = 250;
        for (Int32 attempt = 0; attempt < 3; attempt++)
        {
            await socket.SendAsync(request, target, cancellationToken).ConfigureAwait(false);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(waitMilliseconds);
            try
            {
                UdpReceiveResult result = await socket.ReceiveAsync(limit.Token).ConfigureAwait(false);
                bool isReply = result.Buffer.Length >= replyLength && result.Buffer[1] == (Byte)(128 + request[1]);
                if (isReply)
                {
                    return result.Buffer;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // No answer within the wait. The next attempt waits twice as long.
            }
            catch (SocketException)
            {
                // The computer at the gateway address refused the packet, which means it has no NAT-PMP service.
                return null;
            }
            waitMilliseconds *= 2;
        }
        return null;
    }

    /// <summary>
    /// Method that finds a UPnP router, maps both ports and reads its public address. It returns false when no router answers or it refuses.
    /// </summary>
    private async Task<bool> MapWithUpnpAsync(IPAddress local, CancellationToken cancellationToken)
    {
        Uri? location = await SearchUpnpRouterAsync(local, cancellationToken).ConfigureAwait(false);
        if (location == null)
        {
            return false;
        }
        String description = await _http.GetStringAsync(location, cancellationToken).ConfigureAwait(false);
        (Uri ControlUrl, String ServiceType)? service = FindControlUrl(description, location);
        if (service == null)
        {
            return false;
        }
        this._controlUrl = service.Value.ControlUrl;
        this._serviceType = service.Value.ServiceType;
        String? tcpReply = await this.CallUpnpAsync("AddPortMapping", AddArguments(this.TcpPort, "TCP", local), cancellationToken).ConfigureAwait(false);
        String? udpReply = tcpReply == null ? null : await this.CallUpnpAsync("AddPortMapping", AddArguments(this.UdpPort, "UDP", local), cancellationToken).ConfigureAwait(false);
        if (udpReply == null)
        {
            return false;
        }
        if (this.ExtraUdpPort > 0)
        {
            String? extraReply = await this.CallUpnpAsync("AddPortMapping", AddArguments(this.ExtraUdpPort, "UDP", local), cancellationToken).ConfigureAwait(false);
            this.IsExtraUdpMapped = extraReply != null;
        }
        String? addressReply = await this.CallUpnpAsync("GetExternalIPAddress", [], cancellationToken).ConfigureAwait(false);
        String external = addressReply == null ? String.Empty : XDocument.Parse(addressReply).Descendants().FirstOrDefault(element => element.Name.LocalName == "NewExternalIPAddress")?.Value.Trim() ?? String.Empty;
        this.ExternalAddress = external;
        this.Method = "UPnP";
        return true;
    }

    /// <summary>
    /// Method that sends the UPnP search message to the local network and returns the address of the description
    /// of the first router that answers within three seconds, or null.
    /// </summary>
    private static async Task<Uri?> SearchUpnpRouterAsync(IPAddress local, CancellationToken cancellationToken)
    {
        using UdpClient socket = new(new IPEndPoint(local, 0));
        IPEndPoint group = new(IPAddress.Parse("239.255.255.250"), 1900);
        foreach (String target in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2" })
        {
            String message = $"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {target}\r\n\r\n";
            await socket.SendAsync(Encoding.ASCII.GetBytes(message), group, cancellationToken).ConfigureAwait(false);
        }
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            while (true)
            {
                UdpReceiveResult result = await socket.ReceiveAsync(limit.Token).ConfigureAwait(false);
                String text = Encoding.ASCII.GetString(result.Buffer);
                String? line = text.Split("\r\n").FirstOrDefault(header => header.StartsWith("LOCATION:", StringComparison.OrdinalIgnoreCase));
                Uri? location = null;
                bool status = line != null && Uri.TryCreate(line.Substring(9).Trim(), UriKind.Absolute, out location);
                if (status && location != null)
                {
                    return location;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Method that calls one action of the port mapping service of the UPnP router. It returns the answer, or null when the router refused.
    /// </summary>
    private async Task<String?> CallUpnpAsync(String action, (String Name, String Value)[] arguments, CancellationToken cancellationToken)
    {
        if (this._controlUrl == null)
        {
            return null;
        }
        StringBuilder body = new();
        body.Append("<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>");
        body.Append($"<u:{action} xmlns:u=\"{this._serviceType}\">");
        foreach ((String Name, String Value) argument in arguments)
        {
            body.Append($"<{argument.Name}>{System.Security.SecurityElement.Escape(argument.Value)}</{argument.Name}>");
        }
        body.Append($"</u:{action}></s:Body></s:Envelope>");
        using HttpRequestMessage request = new(HttpMethod.Post, this._controlUrl);
        request.Content = new StringContent(body.ToString(), Encoding.UTF8, "text/xml");
        request.Headers.TryAddWithoutValidation("SOAPAction", $"\"{this._serviceType}#{action}\"");
        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        String text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            AppLog.Info($"The router refused {action}: HTTP {(Int32)response.StatusCode}");
            return null;
        }
        return text;
    }

    /// <summary>
    /// Method that builds the arguments of AddPortMapping. The lifetime is given in seconds.
    /// </summary>
    private static (String Name, String Value)[] AddArguments(Int32 port, String protocol, IPAddress local)
    {
        String portText = port.ToString(CultureInfo.InvariantCulture);
        return
        [
            ("NewRemoteHost", String.Empty),
            ("NewExternalPort", portText),
            ("NewProtocol", protocol),
            ("NewInternalPort", portText),
            ("NewInternalClient", local.ToString()),
            ("NewEnabled", "1"),
            ("NewPortMappingDescription", MappingName),
            ("NewLeaseDuration", LifetimeSeconds.ToString(CultureInfo.InvariantCulture)),
        ];
    }

    /// <summary>
    /// Method that builds the arguments of DeletePortMapping.
    /// </summary>
    private static (String Name, String Value)[] DeleteArguments(Int32 port, String protocol)
    {
        return
        [
            ("NewRemoteHost", String.Empty),
            ("NewExternalPort", port.ToString(CultureInfo.InvariantCulture)),
            ("NewProtocol", protocol),
        ];
    }

    /// <summary>
    /// Whether the router forwards both ports and has a public address.
    /// </summary>
    public bool IsMapped { get; private set; }

    /// <summary>
    /// Public address of the router. Other clients connect to this address.
    /// </summary>
    public String ExternalAddress { get; private set; } = String.Empty;

    /// <summary>
    /// Method that made the mapping: "NAT-PMP" or "UPnP". Empty when nothing is mapped.
    /// </summary>
    public String Method { get; private set; } = String.Empty;

    /// <summary>
    /// Why the last attempt did not make the client reachable, as a sentence for the settings page. Empty after a success.
    /// </summary>
    public String FailureReason { get; private set; } = String.Empty;

    /// <summary>
    /// Mapped TCP port.
    /// </summary>
    public Int32 TcpPort { get; private set; }

    /// <summary>
    /// Mapped UDP port.
    /// </summary>
    public Int32 UdpPort { get; private set; }

    /// <summary>
    /// A further UDP port to forward, the port of the DHT, or 0. It is set before MapAsync. Whether the router forwards it does not change IsMapped.
    /// </summary>
    public Int32 ExtraUdpPort { get; set; }

    /// <summary>
    /// Whether the router forwards ExtraUdpPort.
    /// </summary>
    public bool IsExtraUdpMapped { get; private set; }

    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5), };
    private readonly IPAddress? _gatewayOverride;
    private readonly Int32 _natPmpPort = NatPmpPort;
    private IPAddress? _natPmpGateway;
    private Uri? _controlUrl;
    private String _serviceType = String.Empty;
}
