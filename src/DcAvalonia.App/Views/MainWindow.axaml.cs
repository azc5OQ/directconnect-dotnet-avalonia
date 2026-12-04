using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform;
using DcAvalonia.App.Services;
using DcAvalonia.App.ViewModels;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that hosts the main view in a desktop window. The code restores the window size and position and opens the log window.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Constructor that loads the XAML.
    /// </summary>
    public MainWindow()
    {
        this.InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, this.OnDragOver);
        DragDrop.AddDropHandler(this, this.OnDrop);
        this.AddHandler(KeyDownEvent, this.OnKeyDownForPaste, RoutingStrategies.Bubble);
    }

    /// <summary>
    /// Method that opens a link from the clipboard on the paste key (Ctrl+V, Cmd+V on macOS) when no text box has the focus.
    /// Text that is not a link is left alone, so the paste key keeps its usual meaning elsewhere.
    /// </summary>
    private async void OnKeyDownForPaste(Object? sender, KeyEventArgs args)
    {
        KeyModifiers commandKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        bool isPaste = args.Key == Key.V && args.KeyModifiers == commandKey;
        if (!isPaste || args.Handled || args.Source is TextBox || this.Clipboard == null || this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        String? text = await this.Clipboard.TryGetTextAsync();
        if (DcLink.Parse(text) != null)
        {
            viewModel.OpenLink(text!);
        }
    }

    /// <summary>
    /// Method that shows the copy cursor while a link is dragged over the window. Folders, which the Share page takes, are left alone.
    /// </summary>
    private void OnDragOver(Object? sender, DragEventArgs args)
    {
        if (DcLink.Parse(args.DataTransfer.TryGetText()) != null)
        {
            args.DragEffects = DragDropEffects.Copy;
        }
    }

    /// <summary>
    /// Method that opens a link dropped on the window.
    /// </summary>
    private void OnDrop(Object? sender, DragEventArgs args)
    {
        String? text = args.DataTransfer.TryGetText();
        if (DcLink.Parse(text) == null || this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        viewModel.OpenLink(text!);
        args.Handled = true;
    }

    /// <summary>
    /// Method that follows the view model and applies the stored window bounds.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        viewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        this.RestoreBounds(viewModel);
    }

    /// <summary>
    /// Method that starts the exit deadline and stores the window bounds before the window closes.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && ReferenceEquals(desktop.MainWindow, this))
        {
            DesktopShutdown.Begin();
        }
        base.OnClosing(e);
        e.Cancel = false;
        if (this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        try
        {
            this.View.RememberSlotSizes();
            bool isMaximized = this.WindowState == WindowState.Maximized;
            viewModel.SaveWindowState(this.Position.X, this.Position.Y, this.Width, this.Height, isMaximized, this.View.LeftWidth, this.View.BottomHeight);
        }
        catch (Exception exception)
        {
            AppLog.Error("Saving the window state failed", exception);
        }
    }

    /// <summary>
    /// Method that stops following the view model once the window is closed.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        viewModel.PropertyChanged -= this.OnViewModelPropertyChanged;
    }

    /// <summary>
    /// Method that opens or hides the log window when the view model asks for it.
    /// </summary>
    private void OnViewModelPropertyChanged(Object? sender, PropertyChangedEventArgs args)
    {
        if (sender is not MainWindowViewModel viewModel || args.PropertyName != nameof(MainWindowViewModel.IsLogOpen))
        {
            return;
        }
        this.UpdateLogWindow(viewModel);
    }

    /// <summary>
    /// Method that restores the stored window size and position. The window is moved and shrunk so it fits the working area
    /// of the screen it was on, because screens and their scaling can change between sessions.
    /// </summary>
    private void RestoreBounds(MainWindowViewModel viewModel)
    {
        bool hasStored = viewModel.WindowWidth >= 600 && viewModel.WindowHeight >= 400;
        PixelPoint stored = new((Int32)viewModel.WindowX, (Int32)viewModel.WindowY);
        Screen? storedScreen = hasStored ? this.Screens.ScreenFromPoint(stored) : null;
        Screen? screen = storedScreen ?? this.Screens.Primary;
        if (screen == null)
        {
            return;
        }
        PixelRect area = screen.WorkingArea;
        Double scaling = screen.Scaling;

        // On the first start the default size is shrunk to the screen and the window stays centered.
        if (!hasStored)
        {
            this.Width = Math.Min(this.Width, area.Width / scaling * 0.92);
            this.Height = Math.Min(this.Height, area.Height / scaling * 0.92);
            return;
        }
        Double width = Math.Min(viewModel.WindowWidth, area.Width / scaling);
        Double height = Math.Min(viewModel.WindowHeight, area.Height / scaling);
        Int32 pixelWidth = (Int32)(width * scaling);
        Int32 pixelHeight = (Int32)(height * scaling);
        Int32 x = Math.Clamp(stored.X, area.X, area.Right - pixelWidth);
        Int32 y = Math.Clamp(stored.Y, area.Y, area.Bottom - pixelHeight);
        this.Width = width;
        this.Height = height;
        this.WindowStartupLocation = WindowStartupLocation.Manual;
        this.Position = new PixelPoint(x, y);
        if (viewModel.WindowMaximized)
        {
            this.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>
    /// Method that shows or hides the log window. The window is created once and kept, so its position stays.
    /// </summary>
    private void UpdateLogWindow(MainWindowViewModel viewModel)
    {
        if (!viewModel.IsLogOpen)
        {
            this._logWindow?.Hide();
            viewModel.Log.SaveOptions();
            return;
        }
        if (this._logWindow == null)
        {
            this._logWindow = new LogWindow
            {
                DataContext = viewModel.Log,
            };
        }
        this._logWindow.Show(this);
    }

    private LogWindow? _logWindow;
}
