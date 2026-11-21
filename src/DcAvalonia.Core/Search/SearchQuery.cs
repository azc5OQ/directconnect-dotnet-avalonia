using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that describes a search: the terms, the limits and the token that ties results to it.
/// </summary>
public class SearchQuery
{
    /// <summary>
    /// Method that builds a query from the text the user typed. Words that start with '-' are excluded, a TTH value searches by hash.
    /// </summary>
    public static SearchQuery FromText(String text, SearchFileType fileType)
    {
        SearchQuery query = new()
        {
            FileType = fileType,
            Token = Guid.NewGuid().ToString("N").Substring(0, 8),
        };
        String trimmed = text.Trim();
        bool isTth = Base32.IsValid(trimmed, TigerHash.HashSize);
        if (isTth || fileType == SearchFileType.Tth)
        {
            query.FileType = SearchFileType.Tth;
            query.Tth = trimmed.ToUpperInvariant();
            return query;
        }
        foreach (String word in trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool isExcluded = word.StartsWith('-') && word.Length > 1;
            if (isExcluded)
            {
                query.ExcludedTerms.Add(word.Substring(1));
                continue;
            }
            query.Terms.Add(word);
        }
        query.Extensions.AddRange(SearchFileTypes.GetExtensions(fileType));
        return query;
    }

    /// <summary>
    /// Method that checks whether a lower case path matches the terms and the extension list.
    /// </summary>
    public bool MatchesPath(String lowerCasePath, bool isDirectory)
    {
        // The terms are looked for in the whole path, or in the name after the last separator when the search asks for that.
        String subject = this.MatchType == SearchMatchType.Path ? lowerCasePath : lowerCasePath.Substring(lowerCasePath.LastIndexOfAny(['/', '\\']) + 1);
        if (this.MatchType == SearchMatchType.ExactName)
        {
            bool isSame = String.Equals(subject, String.Join(' ', this.Terms), StringComparison.OrdinalIgnoreCase);
            if (!isSame)
            {
                return false;
            }
        }
        foreach (String term in this.Terms)
        {
            bool contains = subject.Contains(term, StringComparison.OrdinalIgnoreCase);
            if (!contains)
            {
                return false;
            }
        }
        foreach (String term in this.ExcludedTerms)
        {
            bool contains = lowerCasePath.Contains(term, StringComparison.OrdinalIgnoreCase);
            if (contains)
            {
                return false;
            }
        }
        if (this.FileType == SearchFileType.Directory)
        {
            return isDirectory;
        }
        bool hasExtensionRule = this.Extensions.Count > 0 || this.ExcludedExtensions.Count > 0;
        if (!hasExtensionRule)
        {
            return true;
        }
        if (isDirectory)
        {
            return this.Extensions.Count == 0;
        }
        String extension = Path.GetExtension(lowerCasePath).TrimStart('.');
        bool isExcluded = this.ExcludedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
        if (isExcluded)
        {
            return false;
        }
        return this.Extensions.Count == 0 || this.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Method that checks whether a size is inside the size limits.
    /// </summary>
    public bool MatchesSize(Int64 size)
    {
        if (this.MinSize != null && size < this.MinSize.Value)
        {
            return false;
        }
        if (this.MaxSize != null && size > this.MaxSize.Value)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Method that checks whether a modification time, in ticks of UTC time, is inside the time limits.
    /// </summary>
    public bool MatchesModified(Int64 modifiedTicks)
    {
        if (this.ModifiedBefore != null && modifiedTicks >= this.ModifiedBefore.Value.Ticks)
        {
            return false;
        }
        if (this.ModifiedAfter != null && modifiedTicks <= this.ModifiedAfter.Value.Ticks)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Text of the query as typed, for display.
    /// </summary>
    public String DisplayText => this.Tth ?? String.Join(' ', this.Terms.Concat(this.ExcludedTerms.Select(term => $"-{term}")));

    /// <summary>
    /// Words that must all appear in the path.
    /// </summary>
    public List<String> Terms { get; set; } = [];

    /// <summary>
    /// Words that must not appear in the path.
    /// </summary>
    public List<String> ExcludedTerms { get; set; } = [];

    /// <summary>
    /// Allowed extensions without the dot. Empty means any extension.
    /// </summary>
    public List<String> Extensions { get; set; } = [];

    /// <summary>
    /// Extensions a result must not have.
    /// </summary>
    public List<String> ExcludedExtensions { get; set; } = [];

    /// <summary>
    /// Where the terms must match: in the path, in the name, or the name as a whole.
    /// </summary>
    public SearchMatchType MatchType { get; set; } = SearchMatchType.Path;

    /// <summary>
    /// When set, a file must have been modified before this UTC time.
    /// </summary>
    public DateTime? ModifiedBefore { get; set; }

    /// <summary>
    /// When set, a file must have been modified after this UTC time.
    /// </summary>
    public DateTime? ModifiedAfter { get; set; }

    /// <summary>
    /// File type the search is limited to.
    /// </summary>
    public SearchFileType FileType { get; set; } = SearchFileType.Any;

    /// <summary>
    /// Smallest allowed size, or null.
    /// </summary>
    public Int64? MinSize { get; set; }

    /// <summary>
    /// Largest allowed size, or null.
    /// </summary>
    public Int64? MaxSize { get; set; }

    /// <summary>
    /// TTH to search for, or null for a name search.
    /// </summary>
    public String? Tth { get; set; }

    /// <summary>
    /// Token that ADC results carry back.
    /// </summary>
    public String Token { get; set; } = String.Empty;
}
