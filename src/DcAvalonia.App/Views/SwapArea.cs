using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using DcAvalonia.App.Services;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that wraps a part of the layout that can trade places with another part of the same group.
/// In rearrange mode it shows a yellow dashed border and a handle. Dragging the handle onto another area raises SwapRequested.
/// </summary>
public class SwapArea : ContentControl
{
    /// <summary>
    /// Method that connects the handle once the template is applied.
    /// </summary>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (this._handle != null)
        {
            this._handle.PointerPressed -= this.OnHandlePointerPressed;
        }
        this._handle = e.NameScope.Find<Control>("PART_Handle");
        if (this._handle != null)
        {
            this._handle.PointerPressed += this.OnHandlePointerPressed;
        }
    }

    /// <summary>
    /// Method that registers the area and follows rearrange mode while it is on screen.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutService.Register(this);
        LayoutService.RearrangingChanged += this.OnRearrangingChanged;
        this.IsRearranging = LayoutService.IsRearranging;
    }

    /// <summary>
    /// Method that unregisters the area when it leaves the screen.
    /// </summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutService.Unregister(this);
        LayoutService.RearrangingChanged -= this.OnRearrangingChanged;
    }

    /// <summary>
    /// Method that highlights the area of the same group under the pointer while dragging.
    /// </summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!this._isDragging)
        {
            return;
        }
        SwapArea? target = this.FindTarget(e);
        this.SetDropTarget(target);
    }

    /// <summary>
    /// Method that finishes a drag and raises SwapRequested when it ended on another area.
    /// </summary>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!this._isDragging)
        {
            return;
        }
        SwapArea? target = this.FindTarget(e);
        this.EndDrag(e.Pointer);
        if (target == null)
        {
            return;
        }
        SwapRequestedEventArgs args = new(SwapRequestedEvent, this.Group, this.AreaName, target.AreaName);
        this.RaiseEvent(args);
    }

    /// <summary>
    /// Method that cancels a drag when the pointer capture is lost.
    /// </summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (!this._isDragging)
        {
            return;
        }
        this._isDragging = false;
        this.PseudoClasses.Set(":dragsource", false);
        this.SetDropTarget(null);
    }

    /// <summary>
    /// Method that starts a drag from the handle.
    /// </summary>
    private void OnHandlePointerPressed(Object? sender, PointerPressedEventArgs e)
    {
        PointerPointProperties properties = e.GetCurrentPoint(this).Properties;
        if (!this.IsRearranging || !properties.IsLeftButtonPressed)
        {
            return;
        }
        this._isDragging = true;
        this.PseudoClasses.Set(":dragsource", true);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <summary>
    /// Method that copies the rearrange mode into the property the template uses.
    /// </summary>
    private void OnRearrangingChanged(Object? sender, EventArgs e)
    {
        this.IsRearranging = LayoutService.IsRearranging;
    }

    /// <summary>
    /// Method that finds the other area of the same group whose bounds contain the pointer.
    /// </summary>
    private SwapArea? FindTarget(PointerEventArgs e)
    {
        foreach (SwapArea area in LayoutService.GetAreas(this.Group))
        {
            if (area == this || !area.IsEffectivelyVisible)
            {
                continue;
            }
            Point position = e.GetPosition(area);
            bool inside = position.X >= 0 && position.Y >= 0 && position.X <= area.Bounds.Width && position.Y <= area.Bounds.Height;
            if (inside)
            {
                return area;
            }
        }
        return null;
    }

    /// <summary>
    /// Method that moves the drop highlight to a new target.
    /// </summary>
    private void SetDropTarget(SwapArea? target)
    {
        if (this._dropTarget == target)
        {
            return;
        }
        this._dropTarget?.PseudoClasses.Set(":droptarget", false);
        this._dropTarget = target;
        this._dropTarget?.PseudoClasses.Set(":droptarget", true);
    }

    /// <summary>
    /// Method that clears the drag state and releases the pointer.
    /// </summary>
    private void EndDrag(IPointer pointer)
    {
        this._isDragging = false;
        this.PseudoClasses.Set(":dragsource", false);
        this.SetDropTarget(null);
        pointer.Capture(null);
    }

    /// <summary>
    /// Event raised when this area is dropped on another area of its group.
    /// </summary>
    public event EventHandler<SwapRequestedEventArgs>? SwapRequested
    {
        add => this.AddHandler(SwapRequestedEvent, value);
        remove => this.RemoveHandler(SwapRequestedEvent, value);
    }

    /// <summary>
    /// Name of the area inside its group.
    /// </summary>
    public String AreaName
    {
        get => this.GetValue(AreaNameProperty);
        set => this.SetValue(AreaNameProperty, value);
    }

    /// <summary>
    /// Title shown on the handle.
    /// </summary>
    public String AreaTitle
    {
        get => this.GetValue(AreaTitleProperty);
        set => this.SetValue(AreaTitleProperty, value);
    }

    /// <summary>
    /// Group of areas that can trade places.
    /// </summary>
    public String Group
    {
        get => this.GetValue(GroupProperty);
        set => this.SetValue(GroupProperty, value);
    }

    /// <summary>
    /// Whether rearrange mode is on.
    /// </summary>
    public bool IsRearranging
    {
        get => this.GetValue(IsRearrangingProperty);
        set => this.SetValue(IsRearrangingProperty, value);
    }

    /// <summary>
    /// Property that names the area inside its group, for example "Chat".
    /// </summary>
    public static readonly StyledProperty<String> AreaNameProperty = AvaloniaProperty.Register<SwapArea, String>(nameof(AreaName), String.Empty);

    /// <summary>
    /// Property that holds the title shown on the handle.
    /// </summary>
    public static readonly StyledProperty<String> AreaTitleProperty = AvaloniaProperty.Register<SwapArea, String>(nameof(AreaTitle), String.Empty);

    /// <summary>
    /// Property that names the group of areas that can trade places, for example "main".
    /// </summary>
    public static readonly StyledProperty<String> GroupProperty = AvaloniaProperty.Register<SwapArea, String>(nameof(Group), String.Empty);

    /// <summary>
    /// Property that says whether rearrange mode is on.
    /// </summary>
    public static readonly StyledProperty<bool> IsRearrangingProperty = AvaloniaProperty.Register<SwapArea, bool>(nameof(IsRearranging));

    /// <summary>
    /// Event raised on the dragged area when it is dropped on another area of its group.
    /// </summary>
    public static readonly RoutedEvent<SwapRequestedEventArgs> SwapRequestedEvent = RoutedEvent.Register<SwapArea, SwapRequestedEventArgs>(nameof(SwapRequested), RoutingStrategies.Bubble);
    private Control? _handle;
    private bool _isDragging;
    private SwapArea? _dropTarget;
}
