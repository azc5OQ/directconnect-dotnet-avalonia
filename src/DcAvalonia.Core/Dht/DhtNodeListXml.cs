using System.Globalization;
using System.Security;
using System.Text;
using System.Xml;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that writes and reads the XML lists DHT clients exchange: in search answers (field NX of RES), in answers to "GET nodes dht.xml"
/// and in the list of a bootstrap address. The list is "&lt;Nodes&gt;" with "&lt;Node CID= I4= U4=/&gt;" entries for nodes and
/// "&lt;Source CID= I4= U4= SI= PF=/&gt;" entries for users who have a file, without line breaks, as StrongDC++ writes it.
/// </summary>
public static class DhtNodeListXml
{
    /// <summary>
    /// Method that writes a list of nodes and sources.
    /// </summary>
    public static String Build(IEnumerable<DhtListEntry> nodes, IEnumerable<DhtListEntry> sources)
    {
        StringBuilder text = new("<Nodes>");
        foreach (DhtListEntry node in nodes)
        {
            text.Append($"<Node CID=\"{Escape(node.Cid)}\" I4=\"{Escape(node.Ip)}\" U4=\"{node.UdpPort.ToString(CultureInfo.InvariantCulture)}\"/>");
        }
        foreach (DhtListEntry source in sources)
        {
            String partial = source.IsPartial ? "1" : "0";
            text.Append($"<Source CID=\"{Escape(source.Cid)}\" I4=\"{Escape(source.Ip)}\" U4=\"{source.UdpPort.ToString(CultureInfo.InvariantCulture)}\" SI=\"{source.Size.ToString(CultureInfo.InvariantCulture)}\" PF=\"{partial}\"/>");
        }
        text.Append("</Nodes>");
        return text.ToString();
    }

    /// <summary>
    /// Method that reads a list. Entries with a missing or invalid client ID, address or port are skipped. It returns null when
    /// the text is not XML. Document type declarations are refused, so the text cannot make the reader load other files.
    /// </summary>
    public static (List<DhtListEntry> Nodes, List<DhtListEntry> Sources)? Parse(String xml)
    {
        List<DhtListEntry> nodes = [];
        List<DhtListEntry> sources = [];
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 1024 * 1024,
            IgnoreWhitespace = true,
        };
        try
        {
            using StringReader input = new(xml);
            using XmlReader reader = XmlReader.Create(input, settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || (reader.Name != "Node" && reader.Name != "Source"))
                {
                    continue;
                }
                DhtListEntry? entry = ReadEntry(reader);
                if (entry == null)
                {
                    continue;
                }
                if (reader.Name == "Node")
                {
                    nodes.Add(entry);
                }
                else
                {
                    sources.Add(entry);
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }
        return (nodes, sources);
    }

    /// <summary>
    /// Method that reads the attributes of one entry, or returns null when the client ID, address or port is not valid.
    /// </summary>
    private static DhtListEntry? ReadEntry(XmlReader reader)
    {
        String cid = reader.GetAttribute("CID") ?? String.Empty;
        String ip = reader.GetAttribute("I4") ?? String.Empty;
        Int32 port = 0;
        Int64 size = 0;
        bool hasPort = Int32.TryParse(reader.GetAttribute("U4"), NumberStyles.None, CultureInfo.InvariantCulture, out port);
        Int64.TryParse(reader.GetAttribute("SI"), NumberStyles.None, CultureInfo.InvariantCulture, out size);
        bool isValid = Common.Base32.IsValid(cid, Common.TigerHash.HashSize) && System.Net.IPAddress.TryParse(ip, out _) && hasPort && port > 0 && port <= 65535;
        if (!isValid)
        {
            return null;
        }
        return new DhtListEntry
        {
            Cid = cid,
            Ip = ip,
            UdpPort = port,
            Size = size,
            IsPartial = reader.GetAttribute("PF") == "1",
        };
    }

    /// <summary>
    /// Method that escapes a value for an XML attribute.
    /// </summary>
    private static String Escape(String value)
    {
        return SecurityElement.Escape(value) ?? String.Empty;
    }
}
