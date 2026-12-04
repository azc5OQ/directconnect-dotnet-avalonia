using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using DcAvalonia.App.Services;
using DcAvalonia.App.ViewModels;
using DcAvalonia.App.Views;
using DcAvalonia.Core;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App;

/// <summary>
/// Class that creates the client, applies the theme and shows the interface: in a window on the desktop, as one view on Android.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Method that loads App.axaml.
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Method that starts the client and shows the main window or the main view.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            String dataDirectory = AppPaths.GetDefaultDataDirectory();
            bool canWrite = AppPaths.CanWrite(dataDirectory);
            if (!canWrite)
            {
                // The client keeps all files in its own folder and has no second place to store them, so it explains the problem and stops.
                desktop.MainWindow = CreateStorageErrorWindow(dataDirectory);
                base.OnFrameworkInitializationCompleted();
                return;
            }
            MainWindowViewModel viewModel = this.CreateShell();
            MainWindow window = new()
            {
                DataContext = viewModel,
            };
            StorageService.Owner = window;
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (sender, args) => viewModel.Shutdown();
            viewModel.Start();
            this.StartLinkHandOver(dataDirectory, window, viewModel);
        }
        if (this.ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            MainWindowViewModel viewModel = this.CreateShell();
            viewModel.IsSingleView = true;
            MainView view = new()
            {
                DataContext = viewModel,
            };
            // Pickers and the clipboard need the top level, which exists once the view is on screen.
            view.AttachedToVisualTree += (sender, args) => StorageService.Owner = TopLevel.GetTopLevel(view);
            singleView.MainView = view;
            viewModel.Start();
            this.OpenPendingLinks();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Method that opens a link once the interface exists: a link from the command line, from Android or from macOS.
    /// Links that arrive before that wait in a list. An empty text is ignored.
    /// </summary>
    public static void OpenLink(String link)
    {
        if (link.Length == 0)
        {
            return;
        }
        App? app = Current as App;
        MainWindowViewModel? shell = app?._shell;
        if (shell == null)
        {
            lock (_pendingLinks)
            {
                _pendingLinks.Add(link);
            }
            return;
        }
        Dispatcher.UIThread.Post(() => shell.OpenLink(link));
    }

    /// <summary>
    /// Method that stores settings and the queue. Android calls it when the app goes to the background.
    /// </summary>
    public void SaveState()
    {
        this._shell?.SaveState();
    }

    /// <summary>
    /// Method that opens the links that arrived before the interface existed.
    /// </summary>
    private void OpenPendingLinks()
    {
        List<String> links;
        lock (_pendingLinks)
        {
            links = [.. _pendingLinks];
            _pendingLinks.Clear();
        }
        foreach (String link in links)
        {
            OpenLink(link);
        }
    }

    /// <summary>
    /// Method that opens the pipe through which a second start hands over its link, brings the window to the front for each one,
    /// and opens the startup link once the window is shown. On macOS the system hands links over through the activation of the app.
    /// </summary>
    private void StartLinkHandOver(String dataDirectory, Window window, MainWindowViewModel viewModel)
    {
        LinkPipeServer server = new(dataDirectory);
        server.LinkReceived += (sender, line) => Dispatcher.UIThread.Post(() =>
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }
            window.Activate();
            OpenLink(line);
        });
        server.Start();
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownRequested += (sender, args) => server.Dispose();
        }
        if (OperatingSystem.IsMacOS() && this.TryGetFeature<IActivatableLifetime>() is IActivatableLifetime activatable)
        {
            activatable.Activated += (sender, args) =>
            {
                if (args is ProtocolActivatedEventArgs protocol && protocol.Kind == ActivationKind.OpenUri)
                {
                    OpenLink(protocol.Uri.ToString());
                }
            };
        }
        window.Opened += (sender, args) => this.OpenPendingLinks();
    }

    /// <summary>
    /// Method that creates the client in the data folder, applies the theme and creates the view model of the interface.
    /// </summary>
    private MainWindowViewModel CreateShell()
    {
        String dataDirectory = AppPaths.GetDefaultDataDirectory();
        AppLog.Initialize(dataDirectory);
        DcClient client = new(dataDirectory);
        GeoService.Configure(client.DataDirectory, client.Settings.ShowCountryFlags);
        ControlStyleService.Apply(client.Settings.ControlStyle);
        ThemeService.Apply(client.Settings);
        this._shell = new MainWindowViewModel(client);
        return this._shell;
    }

    /// <summary>
    /// Method that creates the window shown when the data folder cannot be written to.
    /// </summary>
    private static Window CreateStorageErrorWindow(String dataDirectory)
    {
        TextBlock message = new()
        {
            Text = $"DC++ Avalonia keeps its settings, lists and downloads in its own folder and writes nothing to your user profile.\n\nThis folder cannot be written to:\n{dataDirectory}\n\nMove the program to a folder you may write to, for example on another drive, and start it again. The environment variable DCAVALONIA_DATA_DIR names another data folder.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24),
        };
        return new Window
        {
            Title = "DC++ Avalonia cannot store its files",
            Width = 560,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = message,
        };
    }

    private MainWindowViewModel? _shell;
    private static readonly List<String> _pendingLinks = [];
}
