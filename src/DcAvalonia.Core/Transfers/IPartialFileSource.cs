namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Interface that gives the upload code access to files that are still downloading (partial file sharing).
/// </summary>
internal interface IPartialFileSource
{
    /// <summary>
    /// Method that returns the range of the partial file with the TTH when every block it covers is downloaded and checked,
    /// or null when the file is not offered or the range is not complete. A negative length means up to the end of the file.
    /// </summary>
    PartialFileRange? FindPartialRange(String tth, Int64 start, Int64 length);

    /// <summary>
    /// Method that returns the Tiger tree leaves of an offered partial file, or null.
    /// </summary>
    Byte[]? GetPartialLeaves(String tth);
}
