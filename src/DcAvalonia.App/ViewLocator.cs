using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DcAvalonia.App.ViewModels;
using DcAvalonia.App.Views;

namespace DcAvalonia.App;

/// <summary>
/// Class that picks the view for a page view model. The mapping is written out, so no reflection is needed.
/// </summary>
public class ViewLocator : IDataTemplate
{
    /// <summary>
    /// Method that creates the view for a view model.
    /// </summary>
    public Control? Build(Object? param)
    {
        return param switch
        {
            PublicHubsViewModel => new PublicHubsView(),
            FavoriteHubsViewModel => new FavoriteHubsView(),
            HubViewModel => new HubView(),
            PrivateChatViewModel => new PrivateChatView(),
            SearchViewModel => new SearchView(),
            FileListViewModel => new FileListView(),
            QueueViewModel => new QueueView(),
            UploadHistoryViewModel => new UploadHistoryView(),
            ShareViewModel => new ShareView(),
            SettingsViewModel => new SettingsView(),
            LocalSettingsViewModel => new LocalSettingsView(),
            HelpViewModel => new HelpView(),
            _ => new TextBlock { Text = $"No view for {param?.GetType().Name}", },
        };
    }

    /// <summary>
    /// Method that checks whether the data is a page view model.
    /// </summary>
    public bool Match(Object? data)
    {
        return data is PageViewModel;
    }
}
