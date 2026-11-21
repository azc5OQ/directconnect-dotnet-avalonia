using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that keeps the download queue and stores it in queue.json.
/// </summary>
public sealed class DownloadQueue
{
    /// <summary>
    /// Constructor that loads the queue. Items that were running when the client stopped go back to waiting.
    /// </summary>
    public DownloadQueue(String dataDirectory)
    {
        this._path = Path.Combine(dataDirectory, "queue.json");
        this._items = JsonFile.Load<List<QueueItem>>(this._path);
        foreach (QueueItem item in this._items)
        {
            if (item.Status == QueueItemStatus.Running || item.Status == QueueItemStatus.Verifying)
            {
                item.Status = QueueItemStatus.Waiting;
            }
        }
    }

    /// <summary>
    /// Method that returns a snapshot of the queue.
    /// </summary>
    public IReadOnlyList<QueueItem> GetItems()
    {
        lock (this._items)
        {
            return [.. this._items];
        }
    }

    /// <summary>
    /// Method that adds an item. When a waiting item with the same TTH exists, the new sources are merged into it.
    /// </summary>
    public QueueItem Add(QueueItem item)
    {
        QueueItem? existing;
        lock (this._items)
        {
            existing = item.Tth.Length == 0 ? null : this._items.FirstOrDefault(other => other.Tth == item.Tth && other.Status != QueueItemStatus.Completed);
            if (existing == null)
            {
                this._items.Add(item);
            }
            else
            {
                MergeSources(existing, item.Sources);
            }
        }
        this.Save();
        if (existing != null)
        {
            this.ItemChanged?.Invoke(this, existing);
            return existing;
        }
        AppLog.Info($"Queued {item.FileName} ({item.Size} bytes) from {item.Sources.Count} sources");
        this.ItemAdded?.Invoke(this, item);
        return item;
    }

    /// <summary>
    /// Method that removes an item and marks it removed, so a running transfer of it stops.
    /// The partial file stays, the caller wipes it with SecureDelete.
    /// </summary>
    public void Remove(QueueItem item)
    {
        this.RemoveRange([item]);
    }

    /// <summary>
    /// Method that removes several items, saves the queue once and raises ItemRemoved for each removed item.
    /// The items are marked removed first, so running transfers of them stop. The partial files stay, the caller wipes them.
    /// </summary>
    public void RemoveRange(IReadOnlyCollection<QueueItem> items)
    {
        foreach (QueueItem item in items)
        {
            item.IsRemoved = true;
        }
        List<QueueItem> removed;
        lock (this._items)
        {
            removed = items
                .Where(item => this._items.Remove(item))
                .ToList();
        }
        if (removed.Count == 0)
        {
            return;
        }
        this.Save();
        foreach (QueueItem item in removed)
        {
            this.ItemRemoved?.Invoke(this, item);
        }
    }

    /// <summary>
    /// Method that removes all completed items.
    /// </summary>
    public void RemoveCompleted()
    {
        List<QueueItem> completed;
        lock (this._items)
        {
            completed = this._items
                .Where(item => item.Status == QueueItemStatus.Completed)
                .ToList();
            this._items.RemoveAll(item => item.Status == QueueItemStatus.Completed);
        }
        this.Save();
        foreach (QueueItem item in completed)
        {
            this.ItemRemoved?.Invoke(this, item);
        }
    }

    /// <summary>
    /// Method that finds the oldest waiting item the user has, file lists first.
    /// </summary>
    public QueueItem? FindWaitingFor(IHub hub, HubUser user)
    {
        lock (this._items)
        {
            return this._items
                .Where(item => item.Status == QueueItemStatus.Waiting)
                .Where(item => item.Sources.Any(source => source.Matches(hub, user)))
                .OrderByDescending(item => item.IsFileList)
                .ThenBy(item => item.AddedAt)
                .FirstOrDefault();
        }
    }

    /// <summary>
    /// Method that changes the state of an item, saves the queue and raises ItemChanged.
    /// </summary>
    public void SetStatus(QueueItem item, QueueItemStatus status, String errorMessage)
    {
        lock (this._items)
        {
            item.Status = status;
            item.ErrorMessage = errorMessage;
        }
        this.Save();
        this.ItemChanged?.Invoke(this, item);
    }

    /// <summary>
    /// Method that raises ItemChanged without saving, used for progress updates.
    /// </summary>
    public void NotifyChanged(QueueItem item)
    {
        this.ItemChanged?.Invoke(this, item);
    }

    /// <summary>
    /// Method that writes the queue to disk. Finished file lists are left out.
    /// </summary>
    public void Save()
    {
        // The snapshot is taken inside the save lock, so a save that started earlier can never write an older state after a later one.
        lock (this._saveLock)
        {
            List<QueueItem> snapshot;
            lock (this._items)
            {
                snapshot = this._items
                    .Where(item => !(item.IsFileList && item.Status == QueueItemStatus.Completed))
                    .ToList();
            }
            try
            {
                JsonFile.Save(this._path, snapshot);
            }
            catch (IOException exception)
            {
                AppLog.Warn($"Saving the queue failed: {exception.Message}");
            }
        }
    }

    /// <summary>
    /// Method that adds the sources the item does not have yet.
    /// </summary>
    private static void MergeSources(QueueItem item, List<QueueSource> sources)
    {
        foreach (QueueSource source in sources)
        {
            bool known = item.Sources.Any(existing => existing.HubAddress == source.HubAddress && existing.Nick == source.Nick && existing.Cid == source.Cid);
            if (known)
            {
                continue;
            }
            item.Sources.Add(source);
        }
        if (item.Status == QueueItemStatus.Failed)
        {
            item.Status = QueueItemStatus.Waiting;
        }
    }

    /// <summary>
    /// Event raised when an item was added.
    /// </summary>
    public event EventHandler<QueueItem>? ItemAdded;

    /// <summary>
    /// Event raised when an item changed.
    /// </summary>
    public event EventHandler<QueueItem>? ItemChanged;

    /// <summary>
    /// Event raised when an item was removed.
    /// </summary>
    public event EventHandler<QueueItem>? ItemRemoved;

    private readonly String _path;
    private readonly Lock _saveLock = new();
    private readonly List<QueueItem> _items;
}
