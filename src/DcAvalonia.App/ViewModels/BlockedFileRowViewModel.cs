using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one file blocked for one user until the app closes.
/// </summary>
public sealed class BlockedFileRowViewModel
{
    /// <summary>
    /// Constructor that stores the file and the action that allows it again.
    /// </summary>
    public BlockedFileRowViewModel(BlockedFile file, Action<BlockedFile> allow)
    {
        this.File = file;
        this._allow = allow;
        this.OnAllowCommand = new(this.OnAllow);
    }

    /// <summary>
    /// Method that allows the file again.
    /// </summary>
    private void OnAllow()
    {
        this._allow(this.File);
    }

    /// <summary>
    /// The blocked file.
    /// </summary>
    public BlockedFile File { get; }

    /// <summary>
    /// Command to allow the file again.
    /// </summary>
    public RelayCommand OnAllowCommand { get; }

    /// <summary>
    /// File name.
    /// </summary>
    public String FileName => this.File.FileName;

    /// <summary>
    /// User, hub and time of blocking.
    /// </summary>
    public String DetailText => $"For {this.File.Nick} on {this.File.HubName}, blocked at {this.File.BlockedAt.ToString("HH:mm", CultureInfo.InvariantCulture)}";

    private readonly Action<BlockedFile> _allow;
}
