using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the running uploads and downloads in the panel at the bottom of the main window.
/// A running upload can be blocked from its context menu, alone or together with its user.
/// </summary>
public sealed class TransfersViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that follows the transfer tracker.
    /// </summary>
    public TransfersViewModel(MainWindowViewModel shell)
    {
        this.Shell = shell;
        this.OnBlockTransferCommand = new(this.OnBlockTransfer);
        this.OnBlockUserCommand = new(this.OnBlockUser);
        shell.Client.Transfers.TransferAdded += (sender, transfer) => UiDispatcher.Post(() => this.AddRow(transfer));
        shell.Client.Transfers.TransferRemoved += (sender, transfer) => UiDispatcher.Post(() => this.RemoveRow(transfer));
    }

    /// <summary>
    /// Method that refreshes progress and speeds, called once per second.
    /// </summary>
    public void Refresh()
    {
        foreach (TransferRowViewModel row in this.Rows)
        {
            row.Refresh();
        }
        Int32 downloads = this.Rows.Count(row => row.IsDownload);
        Int32 uploads = this.Rows.Count - downloads;
        this.SummaryText = this.Rows.Count == 0 ? "No transfers" : $"{downloads} down, {uploads} up";
        this.OnPropertyChanged(nameof(this.HasRows));
    }

    /// <summary>
    /// Method that adds a row for a new transfer.
    /// </summary>
    private void AddRow(Transfer transfer)
    {
        this.Rows.Add(new TransferRowViewModel(transfer));
        this.Refresh();
    }

    /// <summary>
    /// Method that removes the row of a finished transfer.
    /// </summary>
    private void RemoveRow(Transfer transfer)
    {
        TransferRowViewModel? row = this.Rows.FirstOrDefault(candidate => candidate.Transfer == transfer);
        if (row == null)
        {
            return;
        }
        this.Rows.Remove(row);
        this.Refresh();
    }

    /// <summary>
    /// Method that stops the selected upload and refuses its file to the same user until the app closes.
    /// </summary>
    private void OnBlockTransfer()
    {
        TransferRowViewModel? row = this.SelectedRow;
        if (row == null || row.IsDownload)
        {
            this.Shell.ShowNotice("Select an upload first. Blocking applies to files other users download from you.", true);
            return;
        }
        this.Shell.Client.BlockTransfer(row.Transfer);
        this.Shell.ShowNotice($"{row.FileName} is blocked for {row.Nick} until the app closes. Other files stay available to them.", false);
    }

    /// <summary>
    /// Method that asks how the user of the selected upload is blocked.
    /// </summary>
    private void OnBlockUser()
    {
        TransferRowViewModel? row = this.SelectedRow;
        if (row == null || row.IsDownload)
        {
            this.Shell.ShowNotice("Select an upload first. Blocking applies to files other users download from you.", true);
            return;
        }
        this.Shell.OpenBlockDialog(AccessEntries.FromTransfer(row.Transfer));
    }

    /// <summary>
    /// The main view model.
    /// </summary>
    public MainWindowViewModel Shell { get; }

    /// <summary>
    /// Command to stop the selected upload and block its file for the user.
    /// </summary>
    public RelayCommand OnBlockTransferCommand { get; }

    /// <summary>
    /// Command to block the user of the selected upload.
    /// </summary>
    public RelayCommand OnBlockUserCommand { get; }

    /// <summary>
    /// Running transfers.
    /// </summary>
    public ObservableCollection<TransferRowViewModel> Rows { get; } = [];

    /// <summary>
    /// Selected transfer.
    /// </summary>
    public TransferRowViewModel? SelectedRow
    {
        get => this._selectedRow;
        set
        {
            bool changed = this.SetProperty(ref this._selectedRow, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.IsUploadSelected));
            }
        }
    }

    /// <summary>
    /// Whether the selected transfer is an upload, which the block commands need.
    /// </summary>
    public bool IsUploadSelected => this._selectedRow != null && !this._selectedRow.IsDownload;

    /// <summary>
    /// Number of downloads and uploads.
    /// </summary>
    public String SummaryText
    {
        get => this._summaryText;
        set => this.SetProperty(ref this._summaryText, value);
    }

    /// <summary>
    /// Whether any transfer runs.
    /// </summary>
    public bool HasRows => this.Rows.Count > 0;

    private String _summaryText = "No transfers";
    private TransferRowViewModel? _selectedRow;
}
