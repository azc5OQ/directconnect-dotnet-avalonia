using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the log lines with a filter, a level selector and the log commands.
/// The log window on the desktop and the log panel on Android both show it.
/// </summary>
public partial class LogView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and hides the controls that only work in a window.
    /// </summary>
    public LogView()
    {
        this.InitializeComponent();
        this.ApplyWindowed();
    }

    /// <summary>
    /// Method that shows the window controls when IsWindowed changes.
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsWindowedProperty)
        {
            return;
        }
        this.ApplyWindowed();
    }

    /// <summary>
    /// Method that follows the line list, so the view scrolls to new lines.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this._viewModel != null)
        {
            this._viewModel.Entries.CollectionChanged -= this.OnEntriesChanged;
        }
        this._viewModel = this.DataContext as LogWindowViewModel;
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.Entries.CollectionChanged += this.OnEntriesChanged;
        ChatScroller.ScrollToEndLater(this.EntriesList, true);
    }

    /// <summary>
    /// Method that shows the opacity slider, the topmost toggle and the resize grip only in a window.
    /// </summary>
    private void ApplyWindowed()
    {
        bool windowed = this.IsWindowed;
        this.OpacitySlider.IsVisible = windowed;
        this.TopmostToggle.IsVisible = windowed;
        this.ResizeGrip.IsVisible = windowed;
    }

    /// <summary>
    /// Method that scrolls to a new line when the list was at the bottom.
    /// </summary>
    private void OnEntriesChanged(Object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }
        ChatScroller.ScrollToEndLater(this.EntriesList, false);
    }

    /// <summary>
    /// Header strip, which moves the log window when it is dragged.
    /// </summary>
    public Control HeaderElement => this.Header;

    /// <summary>
    /// Corner grip, which resizes the log window when it is dragged.
    /// </summary>
    public Control GripElement => this.ResizeGrip;

    /// <summary>
    /// Whether the view fills a window of its own, which shows the opacity slider, the topmost toggle and the resize grip.
    /// </summary>
    public bool IsWindowed
    {
        get => this.GetValue(IsWindowedProperty);
        set => this.SetValue(IsWindowedProperty, value);
    }

    /// <summary>
    /// Property that holds whether the view fills a window of its own.
    /// </summary>
    public static readonly StyledProperty<bool> IsWindowedProperty = AvaloniaProperty.Register<LogView, bool>(nameof(IsWindowed));

    private LogWindowViewModel? _viewModel;
}
