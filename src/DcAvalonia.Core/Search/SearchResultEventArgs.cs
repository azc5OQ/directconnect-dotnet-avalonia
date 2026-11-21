namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that carries a search result together with the search it belongs to.
/// </summary>
public class SearchResultEventArgs : EventArgs
{
    /// <summary>
    /// Constructor that stores the query and the result.
    /// </summary>
    public SearchResultEventArgs(SearchQuery query, SearchResult result)
    {
        this.Query = query;
        this.Result = result;
    }

    /// <summary>
    /// The search the result belongs to.
    /// </summary>
    public SearchQuery Query { get; }

    /// <summary>
    /// The result.
    /// </summary>
    public SearchResult Result { get; }
}
