namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Enum that says how an upload request ended.
/// </summary>
public enum UploadResult
{
    /// <summary>
    /// All requested bytes were sent.
    /// </summary>
    Completed,

    /// <summary>
    /// The connection closed or failed before all bytes were sent.
    /// </summary>
    Interrupted,

    /// <summary>
    /// The request was refused because all upload slots were in use.
    /// </summary>
    NoFreeSlot,

    /// <summary>
    /// The requested file is not in the share.
    /// </summary>
    NotShared,

    /// <summary>
    /// The user is blocked, or the upload was stopped when the user was blocked.
    /// </summary>
    Blocked,

    /// <summary>
    /// The file is blocked for this user until the app closes, or the upload was stopped when the file was blocked.
    /// </summary>
    FileBlocked,

    /// <summary>
    /// Only allowed users may browse and download, and the user is not on the allowed list.
    /// </summary>
    NotAllowed,
}
