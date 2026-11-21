namespace DcAvalonia.Core.Search;

/// <summary>
/// Enum that tells where the terms of a search must match, as the ADC extension ASCH defines it.
/// </summary>
public enum SearchMatchType
{
    /// <summary>
    /// Every term is a part of the path, folders included.
    /// </summary>
    Path,

    /// <summary>
    /// Every term is a part of the file or folder name.
    /// </summary>
    Name,

    /// <summary>
    /// The file or folder name equals the terms joined with spaces.
    /// </summary>
    ExactName,
}
