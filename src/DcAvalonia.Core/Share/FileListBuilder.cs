using System.Globalization;
using System.Text;
using System.Xml;
using ICSharpCode.SharpZipLib.BZip2;

namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that writes the share as a DC++ file list (files.xml.bz2). Only hashed files are listed.
/// </summary>
public static class FileListBuilder
{
    /// <summary>
    /// Method that builds the bzip2 compressed XML file list.
    /// </summary>
    public static Byte[] Build(IReadOnlyList<ShareDirectory> roots, String cid, String generator)
    {
        using MemoryStream xmlStream = new();
        XmlWriterSettings settings = new()
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            IndentChars = "\t",
        };
        using (XmlWriter writer = XmlWriter.Create(xmlStream, settings))
        {
            writer.WriteStartDocument(true);
            writer.WriteStartElement("FileListing");
            writer.WriteAttributeString("Version", "1");
            writer.WriteAttributeString("CID", cid);
            writer.WriteAttributeString("Base", "/");
            writer.WriteAttributeString("Generator", generator);
            foreach (ShareDirectory root in roots)
            {
                WriteDirectory(writer, root);
            }
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }
        xmlStream.Position = 0;
        using MemoryStream output = new();
        using (BZip2OutputStream bzip = new(output))
        {
            bzip.IsStreamOwner = false;
            xmlStream.CopyTo(bzip);
        }
        return output.ToArray();
    }

    /// <summary>
    /// Method that builds a partial file list, as the ADC request type "list" asks for it: the XML of one folder, not compressed,
    /// with the folder path in the Base attribute. The folder "/" lists the shared root folders. Subfolders are listed without their
    /// content and with Incomplete="1" when they have any, unless recursive is true; DC++ writes the list the same way. AirDC++ asks
    /// for such lists when a user browses another user's files. It returns null when the folder is not shared.
    /// </summary>
    public static Byte[]? BuildPartial(IReadOnlyList<ShareDirectory> roots, String cid, String generator, String path, bool recursive)
    {
        String[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        IReadOnlyList<ShareDirectory> folders = roots;
        IReadOnlyList<ShareFile> files = [];
        if (names.Length > 0)
        {
            ShareDirectory? current = roots.FirstOrDefault(root => String.Equals(root.Name, names[0], StringComparison.OrdinalIgnoreCase));
            for (Int32 index = 1; index < names.Length && current != null; index++)
            {
                current = current.Directories.FirstOrDefault(child => String.Equals(child.Name, names[index], StringComparison.OrdinalIgnoreCase));
            }
            if (current == null)
            {
                return null;
            }
            folders = current.Directories;
            files = current.Files;
        }
        String basePath = names.Length == 0 ? "/" : $"/{String.Join('/', names)}/";
        using MemoryStream xmlStream = new();
        XmlWriterSettings settings = new()
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            IndentChars = "\t",
        };
        using (XmlWriter writer = XmlWriter.Create(xmlStream, settings))
        {
            writer.WriteStartDocument(true);
            writer.WriteStartElement("FileListing");
            writer.WriteAttributeString("Version", "1");
            writer.WriteAttributeString("CID", cid);
            writer.WriteAttributeString("Base", basePath);
            writer.WriteAttributeString("Generator", generator);
            foreach (ShareDirectory folder in folders)
            {
                WriteDirectory(writer, folder, recursive);
            }
            WriteFiles(writer, files);
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }
        return xmlStream.ToArray();
    }

    /// <summary>
    /// Method that writes one Directory element. With content it holds the subfolders and files; without content it is empty and has
    /// Incomplete="1" when the folder has any subfolder or hashed file.
    /// </summary>
    private static void WriteDirectory(XmlWriter writer, ShareDirectory directory, bool withContent = true)
    {
        writer.WriteStartElement("Directory");
        writer.WriteAttributeString("Name", directory.Name);
        if (!withContent)
        {
            bool hasContent = directory.Directories.Count > 0 || directory.Files.Any(file => file.Tth != null);
            if (hasContent)
            {
                writer.WriteAttributeString("Incomplete", "1");
            }
            writer.WriteEndElement();
            return;
        }
        foreach (ShareDirectory child in directory.Directories)
        {
            WriteDirectory(writer, child);
        }
        WriteFiles(writer, directory.Files);
        writer.WriteEndElement();
    }

    /// <summary>
    /// Method that writes a File element for each hashed file.
    /// </summary>
    private static void WriteFiles(XmlWriter writer, IEnumerable<ShareFile> files)
    {
        foreach (ShareFile file in files)
        {
            if (file.Tth == null)
            {
                continue;
            }
            writer.WriteStartElement("File");
            writer.WriteAttributeString("Name", file.Name);
            writer.WriteAttributeString("Size", file.Size.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("TTH", file.Tth);
            writer.WriteEndElement();
        }
    }
}
