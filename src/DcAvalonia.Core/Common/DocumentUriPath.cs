namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that turns a folder address from the Android document picker into a file path.
/// </summary>
public static class DocumentUriPath
{
    /// <summary>
    /// Authority of the Android document provider for the device storage and memory cards.
    /// </summary>
    public const String ExternalStorageAuthority = "com.android.externalstorage.documents";

    /// <summary>
    /// Method that returns the file path of a folder picked on the device storage or a memory card.
    /// It returns null for folders without a file path, for example folders of a cloud drive.
    /// </summary>
    public static String? TryGetPath(String uri, String primaryRoot)
    {
        const String scheme = "content://";
        bool isContent = uri.StartsWith(scheme, StringComparison.OrdinalIgnoreCase);
        if (!isContent)
        {
            return null;
        }
        String address = uri.Substring(scheme.Length);
        Int32 slash = address.IndexOf('/');
        if (slash <= 0)
        {
            return null;
        }
        String authority = address.Substring(0, slash);
        String path = address.Substring(slash);
        // A tree address can name a document inside the tree. The document part then names the picked folder.
        String? encodedId = DocumentUriPath.GetSegmentAfter(path, "/document/") ?? DocumentUriPath.GetSegmentAfter(path, "/tree/");
        if (encodedId == null)
        {
            return null;
        }
        String documentId = Uri.UnescapeDataString(encodedId);
        // The Downloads provider names folders on the device with their full path.
        bool isRaw = documentId.StartsWith("raw:/", StringComparison.Ordinal);
        if (isRaw)
        {
            return documentId.Substring("raw:".Length);
        }
        if (authority != DocumentUriPath.ExternalStorageAuthority)
        {
            return null;
        }
        Int32 colon = documentId.IndexOf(':');
        if (colon <= 0)
        {
            return null;
        }
        String volume = documentId.Substring(0, colon);
        String relative = documentId.Substring(colon + 1).Trim('/');
        String root = volume == "primary" ? primaryRoot.TrimEnd('/') : $"/storage/{volume}";
        return relative.Length == 0 ? root : $"{root}/{relative}";
    }

    /// <summary>
    /// Method that returns the path segment after a marker, or null when the marker is missing.
    /// </summary>
    private static String? GetSegmentAfter(String path, String marker)
    {
        Int32 index = path.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }
        String rest = path.Substring(index + marker.Length);
        Int32 end = rest.IndexOf('/');
        String segment = end < 0 ? rest : rest.Substring(0, end);
        return segment.Length == 0 ? null : segment;
    }
}
