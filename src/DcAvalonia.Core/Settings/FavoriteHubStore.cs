namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that keeps the favorite hubs and stores them in favorites.json.
/// </summary>
public class FavoriteHubStore
{
    /// <summary>
    /// Constructor that loads the favorites from the data directory.
    /// </summary>
    public FavoriteHubStore(String dataDirectory)
    {
        this._path = Path.Combine(dataDirectory, "favorites.json");
        this._hubs = JsonFile.Load<List<FavoriteHub>>(this._path);
    }

    /// <summary>
    /// Method that returns a copy of the favorites list.
    /// </summary>
    public List<FavoriteHub> GetAll()
    {
        lock (this._hubs)
        {
            return [.. this._hubs];
        }
    }

    /// <summary>
    /// Method that finds a favorite by address, ignoring case.
    /// </summary>
    public FavoriteHub? Find(String address)
    {
        lock (this._hubs)
        {
            return this._hubs.FirstOrDefault(hub => String.Equals(hub.Address, address, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Method that adds a favorite or replaces the one with the same address, then saves the list.
    /// </summary>
    public void AddOrUpdate(FavoriteHub favorite)
    {
        lock (this._hubs)
        {
            this._hubs.RemoveAll(hub => String.Equals(hub.Address, favorite.Address, StringComparison.OrdinalIgnoreCase));
            this._hubs.Add(favorite);
        }
        this.Save();
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that removes a favorite by address and saves the list.
    /// </summary>
    public void Remove(String address)
    {
        lock (this._hubs)
        {
            this._hubs.RemoveAll(hub => String.Equals(hub.Address, address, StringComparison.OrdinalIgnoreCase));
        }
        this.Save();
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that writes the favorites to disk.
    /// </summary>
    private void Save()
    {
        List<FavoriteHub> snapshot = this.GetAll();
        JsonFile.Save(this._path, snapshot);
    }

    /// <summary>
    /// Event raised after a favorite was added, changed or removed.
    /// </summary>
    public event EventHandler? Changed;

    private readonly String _path;
    private readonly List<FavoriteHub> _hubs;
}
