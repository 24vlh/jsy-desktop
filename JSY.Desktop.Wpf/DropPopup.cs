using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// What drops down from a field. A press beside it closes it, and the same press also reaches what lies there.
/// When that is the button that opens it, the button asks <see cref="EndsWith"/> in OnMouseLeftButtonDown and takes no part in that press.
/// So it never becomes a click that opens it again. WPF announces the press to the popup alone, so the button can't ask any earlier.
/// </summary>
internal sealed class DropPopup : Popup
{
    private int? closed;
    private bool here;

    public DropPopup()
    {
        (Placement, HorizontalOffset, VerticalOffset, StaysOpen, AllowsTransparency) = (PlacementMode.Bottom, -12, -2, false, true);
        FeelTheRestingPointer(this);
    }

    /// <summary>
    /// WPF looks what lies under the pointer when the pointer moves. Windows lets the pointer through until it has drawn the popup.
    /// So a pointer that already rests where the popup opens counts as beside it, and a press there would close it and choose nothing.
    /// WPF announces a press beside a popup before it hands the press on. That is the moment to look again.
    /// </summary>
    public static void FeelTheRestingPointer(Popup popup) => Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(popup, (_, _) => Mouse.Synchronize());

    /// <summary>Close it for another reason than a press beside it.</summary>
    public void Close()
    {
        here = true;
        try { IsOpen = false; }
        finally { here = false; }
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        // The event Closed comes later, on a slow computer after the press has reached the field.
        if (e.Property == IsOpenProperty && e.NewValue is false) closed = here ? null : Environment.TickCount;
        base.OnPropertyChanged(e);
    }

    /// <summary>This press on the field closes it, or did so a moment ago. Windows gives a press the time at which it was made, and that is before it closed anything.</summary>
    public bool EndsWith(MouseButtonEventArgs press) => IsOpen || closed is { } at && press.Timestamp - at <= 0;
}
