using System.Globalization;
using System.Xml;
using ICSharpCode.SharpZipLib.BZip2;

namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that reads a DC++ file list, compressed with bzip2 or plain XML, into a folder tree.
/// </summary>
public static class FileListParser
{
    /// <summary>
    /// Method that parses a file list file from disk.
    /// </summary>
    public static FileListing ParseFile(String path)
    {
        Byte[] data = File.ReadAllBytes(path);
        return Parse(data);
    }

    /// <summary>
    /// Method that parses file list bytes.
    /// </summary>
    public static FileListing Parse(Byte[] data)
    {
        bool isBzip2 = data.Length > 3 && data[0] == (Byte)'B' && data[1] == (Byte)'Z' && data[2] == (Byte)'h';
        using MemoryStream input = new(data);
        using Stream source = isBzip2 ? new BZip2InputStream(input) : input;
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Ignore,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            CheckCharacters = false,
        };
        using XmlReader reader = XmlReader.Create(source, settings);
        FileListDirectory root = new()
        {
            Name = String.Empty,
        };
        FileListing listing = new()
        {
            Root = root,
        };
        FileListDirectory current = root;
        try
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "Directory")
                {
                    current = current.Parent ?? root;
                    continue;
                }
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }
                switch (reader.LocalName)
                {
                    case "FileListing":
                        listing.Cid = reader.GetAttribute("CID") ?? String.Empty;
                        listing.Generator = reader.GetAttribute("Generator") ?? String.Empty;
                        break;
                    case "Directory":
                        current = ReadDirectory(reader, current);
                        break;
                    case "File":
                        ReadFile(reader, current);
                        break;
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or EndOfStreamException or IOException or ICSharpCode.SharpZipLib.SharpZipBaseException)
        {
            // Some clients write lists that are not valid XML, and a transfer can end early. What was read up to that point is kept.
            bool isEmpty = root.Directories.Count == 0 && root.Files.Count == 0;
            if (isEmpty)
            {
                throw;
            }
            listing.ReadError = exception.Message;
        }
        root.ComputeTotals();
        return listing;
    }

    /// <summary>
    /// Method that adds a Directory element to the parent and returns it as the new current folder.
    /// An empty element has no end tag, so the parent stays current in that case.
    /// </summary>
    private static FileListDirectory ReadDirectory(XmlReader reader, FileListDirectory parent)
    {
        FileListDirectory directory = new()
        {
            Name = reader.GetAttribute("Name") ?? String.Empty,
            Parent = parent,
        };
        parent.Directories.Add(directory);
        return reader.IsEmptyElement ? parent : directory;
    }

    /// <summary>
    /// Method that adds a File element to the folder.
    /// </summary>
    private static void ReadFile(XmlReader reader, FileListDirectory directory)
    {
        String name = reader.GetAttribute("Name") ?? String.Empty;
        String tth = reader.GetAttribute("TTH") ?? String.Empty;
        Int64 size = 0;
        Int64.TryParse(reader.GetAttribute("Size"), NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
        FileListFile file = new()
        {
            Name = name,
            Size = size,
            Tth = tth,
            Directory = directory,
        };
        directory.Files.Add(file);
    }
}
