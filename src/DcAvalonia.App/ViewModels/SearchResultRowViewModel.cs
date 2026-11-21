using DcAvalonia.Core.Common;
using DcAvalonia.Core.Search;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one file found by a search. Results with the same TTH from several users share one row.
/// </summary>
public sealed class SearchResultRowViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the row from the first result.
    /// </summary>
    public SearchResultRowViewModel(SearchResult result)
    {
        this.FileName = result.FileName;
        Int32 lastSlash = result.Path.TrimEnd('/').LastIndexOf('/');
        this.Folder = lastSlash > 0 ? result.Path.Substring(0, lastSlash) : String.Empty;
        this.Size = result.Size;
        this.Tth = result.Tth;
        this.IsDirectory = result.IsDirectory;
        this.Extension = result.IsDirectory ? "Folder" : Path.GetExtension(result.FileName).TrimStart('.').ToLowerInvariant();
        this.AddSource(result);
    }

    /// <summary>
    /// Method that adds another user who has the same file.
    /// </summary>
    public void AddSource(SearchResult result)
    {
        bool known = this.Sources.Any(source => source.Nick == result.Nick && source.Hub == result.Hub);
        if (known)
        {
            return;
        }
        this.Sources.Add(result);
        this._freeSlots = Math.Max(this._freeSlots, result.FreeSlots);
        this.OnPropertyChanged(nameof(this.SourceCount));
        this.OnPropertyChanged(nameof(this.UsersText));
        this.OnPropertyChanged(nameof(this.FreeSlots));
        this.OnPropertyChanged(nameof(this.SlotsText));
    }

    /// <summary>
    /// File or folder name.
    /// </summary>
    public String FileName { get; }

    /// <summary>
    /// Folder path at the first user.
    /// </summary>
    public String Folder { get; }

    /// <summary>
    /// Size in bytes, used for sorting.
    /// </summary>
    public Int64 Size { get; }

    /// <summary>
    /// Size for display.
    /// </summary>
    public String SizeText => this.IsDirectory && this.Size == 0 ? String.Empty : ByteSize.Format(this.Size);

    /// <summary>
    /// TTH in base32.
    /// </summary>
    public String Tth { get; }

    /// <summary>
    /// Whether the row is a folder.
    /// </summary>
    public bool IsDirectory { get; }

    /// <summary>
    /// File extension, or "Folder".
    /// </summary>
    public String Extension { get; }

    /// <summary>
    /// Users who sent this file.
    /// </summary>
    public List<SearchResult> Sources { get; } = [];

    /// <summary>
    /// Number of users, used for sorting.
    /// </summary>
    public Int32 SourceCount => this.Sources.Count;

    /// <summary>
    /// The first nick, or the number of users.
    /// </summary>
    public String UsersText => this.Sources.Count == 1 ? this.Sources[0].Nick : $"{this.Sources.Count} users";

    /// <summary>
    /// Highest number of free slots among the users, used for sorting.
    /// </summary>
    public Int32 FreeSlots => this._freeSlots;

    /// <summary>
    /// Free slots for display.
    /// </summary>
    public String SlotsText
    {
        get
        {
            SearchResult first = this.Sources[0];
            return this.Sources.Count == 1 && first.TotalSlots > 0 ? $"{first.FreeSlots}/{first.TotalSlots}" : $"{this._freeSlots} free";
        }
    }

    /// <summary>
    /// Hub of the first user.
    /// </summary>
    public String HubName => this.Sources[0].Hub?.Name ?? String.Empty;

    private Int32 _freeSlots;
}
