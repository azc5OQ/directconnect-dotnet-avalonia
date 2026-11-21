using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that lists the favorite hubs and edits the login data of the selected one.
/// </summary>
public sealed class FavoriteHubsViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that loads the favorites and follows changes made elsewhere.
    /// </summary>
    public FavoriteHubsViewModel(MainWindowViewModel shell) : base(shell, "Favorites", "IconStar", false)
    {
        this.OnNewCommand = new(this.OnNew);
        this.OnSaveCommand = new(this.OnSave);
        this.OnDeleteCommand = new(this.OnDelete);
        this.OnConnectCommand = new(this.OnConnect);
        this.OnConnectRecentCommand = new(this.OnConnectRecent);
        this.OnFavoriteRecentCommand = new(this.OnFavoriteRecent);
        this.OnRemoveRecentCommand = new(this.OnRemoveRecent);
        this.Reload();
        this.ReloadRecent();
        shell.Client.Favorites.Changed += (sender, args) => UiDispatcher.Post(this.Reload);
        shell.Client.RecentHubsChanged += (sender, args) => UiDispatcher.Post(this.ReloadRecent);
    }

    /// <summary>
    /// Method that connects to a favorite, used by the double click in the view.
    /// </summary>
    public void Connect(FavoriteHub favorite)
    {
        this.Shell.OpenHub(favorite.Address);
    }

    /// <summary>
    /// Method that reloads the list from the store and keeps the selection by address.
    /// </summary>
    private void Reload()
    {
        String? selectedAddress = this._selectedFavorite?.Address;
        this.Favorites.Clear();
        foreach (FavoriteHub favorite in this.Shell.Client.Favorites.GetAll())
        {
            this.Favorites.Add(favorite);
        }
        this.SelectedFavorite = this.Favorites.FirstOrDefault(favorite => favorite.Address == selectedAddress);
    }

    /// <summary>
    /// Method that reloads the recent hubs from the settings.
    /// </summary>
    private void ReloadRecent()
    {
        this.RecentHubs.Clear();
        List<RecentHub> recent;
        lock (this.Shell.Client.Settings.RecentHubs)
        {
            recent = [.. this.Shell.Client.Settings.RecentHubs];
        }
        foreach (RecentHub hub in recent)
        {
            this.RecentHubs.Add(hub);
        }
        this.OnPropertyChanged(nameof(this.HasRecentHubs));
    }

    /// <summary>
    /// Method that connects to the selected recent hub.
    /// </summary>
    private void OnConnectRecent()
    {
        RecentHub? hub = this.SelectedRecent;
        if (hub == null)
        {
            return;
        }
        this.Shell.OpenHub(hub.Address);
    }

    /// <summary>
    /// Method that adds the selected recent hub to the favorites.
    /// </summary>
    private void OnFavoriteRecent()
    {
        try
        {
            RecentHub? hub = this.SelectedRecent;
            if (hub == null)
            {
                return;
            }
            FavoriteHub favorite = this.Shell.Client.Favorites.Find(hub.Address) ?? new FavoriteHub();
            favorite.Name = hub.Name;
            favorite.Address = hub.Address;
            favorite.Description = hub.Description;
            this.Shell.Client.Favorites.AddOrUpdate(favorite);
            this.Shell.ShowNotice($"{hub.Name} was added to the favorites.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Adding a favorite failed", exception);
            this.Shell.ShowNotice($"Adding the favorite failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that removes the selected recent hub from the list.
    /// </summary>
    private void OnRemoveRecent()
    {
        RecentHub? hub = this.SelectedRecent;
        if (hub == null)
        {
            return;
        }
        this.Shell.Client.RemoveRecentHub(hub.Address);
    }

    /// <summary>
    /// Method that connects to a recent hub, used by the double click in the view.
    /// </summary>
    public void ConnectRecent(RecentHub hub)
    {
        this.Shell.OpenHub(hub.Address);
    }

    /// <summary>
    /// Method that copies the selected favorite into the edit fields.
    /// </summary>
    private void LoadEditor(FavoriteHub? favorite)
    {
        this.EditName = favorite?.Name ?? String.Empty;
        this.EditAddress = favorite?.Address ?? String.Empty;
        this.EditNick = favorite?.Nick ?? String.Empty;
        this.EditPassword = favorite?.Password ?? String.Empty;
        this.SelectedEncoding = EncodingOption.Find(EncodingOption.WithDefault, favorite?.Encoding ?? String.Empty);
        this.EditAutoConnect = favorite?.AutoConnect ?? false;
        this.EditDescription = favorite?.Description ?? String.Empty;
    }

    /// <summary>
    /// Method that clears the edit fields for a new favorite.
    /// </summary>
    private void OnNew()
    {
        this.SelectedFavorite = null;
        this.LoadEditor(null);
    }

    /// <summary>
    /// Method that stores the edit fields as a favorite.
    /// </summary>
    private void OnSave()
    {
        try
        {
            String address = this.EditAddress.Trim();
            if (address.Length == 0)
            {
                this.Shell.ShowNotice("Enter a hub address.", true);
                return;
            }
            String? previousAddress = this._selectedFavorite?.Address;
            if (previousAddress != null && previousAddress != address)
            {
                this.Shell.Client.Favorites.Remove(previousAddress);
            }
            FavoriteHub favorite = new()
            {
                Name = this.EditName.Trim().Length > 0 ? this.EditName.Trim() : address,
                Address = address,
                Description = this.EditDescription,
                Nick = this.EditNick.Trim(),
                Password = this.EditPassword,
                Encoding = this.SelectedEncoding.Name,
                AutoConnect = this.EditAutoConnect,
            };
            this.Shell.Client.Favorites.AddOrUpdate(favorite);
            this.SelectedFavorite = this.Favorites.FirstOrDefault(candidate => candidate.Address == address);
            this.Shell.ShowNotice($"Saved {favorite.Name}.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Saving a favorite failed", exception);
            this.Shell.ShowNotice($"Saving failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that removes the selected favorite.
    /// </summary>
    private void OnDelete()
    {
        try
        {
            FavoriteHub? favorite = this._selectedFavorite;
            if (favorite == null)
            {
                return;
            }
            this.Shell.Client.Favorites.Remove(favorite.Address);
            this.LoadEditor(null);
        }
        catch (Exception exception)
        {
            AppLog.Error("Deleting a favorite failed", exception);
            this.Shell.ShowNotice($"Deleting failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that connects to the selected favorite.
    /// </summary>
    private void OnConnect()
    {
        FavoriteHub? favorite = this._selectedFavorite;
        if (favorite == null)
        {
            return;
        }
        this.Connect(favorite);
    }

    /// <summary>
    /// Command to start a new favorite.
    /// </summary>
    public RelayCommand OnNewCommand { get; }

    /// <summary>
    /// Command to save the edit fields.
    /// </summary>
    public RelayCommand OnSaveCommand { get; }

    /// <summary>
    /// Command to remove the selected favorite.
    /// </summary>
    public RelayCommand OnDeleteCommand { get; }

    /// <summary>
    /// Command to connect to the selected favorite.
    /// </summary>
    public RelayCommand OnConnectCommand { get; }

    /// <summary>
    /// Command to connect to the selected recent hub.
    /// </summary>
    public RelayCommand OnConnectRecentCommand { get; }

    /// <summary>
    /// Command to add the selected recent hub to the favorites.
    /// </summary>
    public RelayCommand OnFavoriteRecentCommand { get; }

    /// <summary>
    /// Command to remove the selected recent hub from the list.
    /// </summary>
    public RelayCommand OnRemoveRecentCommand { get; }

    /// <summary>
    /// Hubs the user logged in to, newest first.
    /// </summary>
    public ObservableCollection<RecentHub> RecentHubs { get; } = [];

    /// <summary>
    /// Whether the recent hubs list has entries.
    /// </summary>
    public bool HasRecentHubs => this.RecentHubs.Count > 0;

    /// <summary>
    /// Selected recent hub.
    /// </summary>
    public RecentHub? SelectedRecent
    {
        get => this._selectedRecent;
        set => this.SetProperty(ref this._selectedRecent, value);
    }

    /// <summary>
    /// Favorite hubs.
    /// </summary>
    public ObservableCollection<FavoriteHub> Favorites { get; } = [];

    /// <summary>
    /// Text encodings offered for NMDC hubs. Empty means the default from the settings.
    /// </summary>
    public IReadOnlyList<EncodingOption> Encodings => EncodingOption.WithDefault;

    /// <summary>
    /// Selected favorite.
    /// </summary>
    public FavoriteHub? SelectedFavorite
    {
        get => this._selectedFavorite;
        set
        {
            bool changed = this.SetProperty(ref this._selectedFavorite, value);
            if (changed && value != null)
            {
                this.LoadEditor(value);
            }
        }
    }

    /// <summary>
    /// Name in the editor.
    /// </summary>
    public String EditName
    {
        get => this._editName;
        set => this.SetProperty(ref this._editName, value ?? String.Empty);
    }

    /// <summary>
    /// Address in the editor.
    /// </summary>
    public String EditAddress
    {
        get => this._editAddress;
        set => this.SetProperty(ref this._editAddress, value ?? String.Empty);
    }

    /// <summary>
    /// Description in the editor.
    /// </summary>
    public String EditDescription
    {
        get => this._editDescription;
        set => this.SetProperty(ref this._editDescription, value ?? String.Empty);
    }

    /// <summary>
    /// Nick in the editor.
    /// </summary>
    public String EditNick
    {
        get => this._editNick;
        set => this.SetProperty(ref this._editNick, value ?? String.Empty);
    }

    /// <summary>
    /// Password in the editor.
    /// </summary>
    public String EditPassword
    {
        get => this._editPassword;
        set => this.SetProperty(ref this._editPassword, value ?? String.Empty);
    }

    /// <summary>
    /// Encoding in the editor.
    /// </summary>
    public EncodingOption SelectedEncoding
    {
        get => this._selectedEncoding;
        set => this.SetProperty(ref this._selectedEncoding, value ?? EncodingOption.WithDefault[0]);
    }

    /// <summary>
    /// Auto-connect flag in the editor.
    /// </summary>
    public bool EditAutoConnect
    {
        get => this._editAutoConnect;
        set => this.SetProperty(ref this._editAutoConnect, value);
    }

    private FavoriteHub? _selectedFavorite;
    private RecentHub? _selectedRecent;
    private String _editName = String.Empty;
    private String _editAddress = String.Empty;
    private String _editDescription = String.Empty;
    private String _editNick = String.Empty;
    private String _editPassword = String.Empty;
    private EncodingOption _selectedEncoding = EncodingOption.WithDefault[0];
    private bool _editAutoConnect;
}
