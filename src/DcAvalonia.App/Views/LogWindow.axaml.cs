using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the log in a borderless, see-through window. The header moves the window and the corner grip resizes it.
/// </summary>
public partial class LogWindow : Window
{
    /// <summary>
    /// Constructor that loads the XAML and attaches the move and resize handlers.
    /// </summary>
    public LogWindow()
    {
        this.InitializeComponent();
        this.Log.HeaderElement.Cursor = new Cursor(StandardCursorType.SizeAll);
        this.Log.HeaderElement.PointerPressed += this.OnHeaderPointerPressed;
        this.Log.GripElement.PointerPressed += this.OnGripPointerPressed;
    }

    /// <summary>
    /// Method that hides the window instead of closing it, so it opens again at the same place.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.CloseReason == WindowCloseReason.ApplicationShutdown || e.CloseReason == WindowCloseReason.OwnerWindowClosing)
        {
            return;
        }
        e.Cancel = true;
        if (this.DataContext is LogWindowViewModel viewModel)
        {
            viewModel.OnCloseCommand.Execute(null);
        }
    }

    /// <summary>
    /// Method that starts moving the window when the header background is dragged. Presses on the header controls keep their own behavior.
    /// </summary>
    private void OnHeaderPointerPressed(Object? sender, PointerPressedEventArgs args)
    {
        PointerPointProperties properties = args.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed)
        {
            return;
        }
        bool onControl = args.Source is Avalonia.Visual visual && (visual.FindAncestorOfType<TextBox>(true) != null || visual.FindAncestorOfType<ComboBox>(true) != null
            || visual.FindAncestorOfType<Slider>(true) != null || visual.FindAncestorOfType<Button>(true) != null || visual.FindAncestorOfType<ToggleButton>(true) != null);
        if (onControl)
        {
            return;
        }
        this.BeginMoveDrag(args);
    }

    /// <summary>
    /// Method that starts resizing the window from the bottom right corner.
    /// </summary>
    private void OnGripPointerPressed(Object? sender, PointerPressedEventArgs args)
    {
        PointerPointProperties properties = args.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed)
        {
            return;
        }
        this.BeginResizeDrag(WindowEdge.SouthEast, args);
    }
}
