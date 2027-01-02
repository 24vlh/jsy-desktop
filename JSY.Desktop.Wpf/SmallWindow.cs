using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Jsy.Desktop;

/// <summary>
/// A window of its own with some words and the answers to them. It is as high as the words need.
/// On a screen that is too low for them the words scroll, and the answers stay in view.
/// </summary>
internal abstract class SmallWindow : Window
{
    protected SmallWindow()
    {
        SetResourceReference(StyleProperty, "JsyWindow");
        (ResizeMode, SizeToContent, WindowStartupLocation) = (ResizeMode.NoResize, SizeToContent.Height, WindowStartupLocation.CenterScreen);
    }

    /// <param name="edge">The free room around both parts.</param>
    protected void Fill(Thickness edge, UIElement[] words, UIElement[] answers)
    {
        // The part that scrolls would cut off the ring around a field at its lower edge, so the answers lend it a little of their distance.
        const double ring = 4;
        // The empty part stands for the words, so a stack decides about the distance to them too.
        var below = new Slot(edge.Left, -ring, edge.Right, edge.Bottom) { Child = new Stack([new Border(), .. answers]) };
        DockPanel.SetDock(below, Dock.Bottom);
        var all = new DockPanel();
        if (Theme.TextZoom > 1) all.Children.Add(Bar());
        all.Children.Add(below);
        all.Children.Add(ListPage.Scrolling(new Slot(edge.Left, edge.Top, edge.Right, ring) { Child = new Stack(words) }));
        Content = all;
    }

    /// <summary>
    /// The title bar with large text. Windows never lets the one that it draws grow, so the window has its own then, with the same parts in the same places.
    /// In the usual text size Windows draws it.
    /// </summary>
    private DockPanel Bar()
    {
        const double height = 32;
        var icon = new AppIcon(16, Icon) { IsOfProgram = Icon is null, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = Title, FontSize = 14, LineHeight = 20, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var close = new Button { Content = new Symbol("close", 16), Height = height, Tag = "close", ToolTip = Lang.Say("window.close") };
        close.SetResourceReference(StyleProperty, "JsyCaption");
        AutomationProperties.SetName(close, Lang.Say("window.close"));
        TitleFrame.SetIsPressable(close, true);
        close.Click += (_, _) => SystemCommands.CloseWindow(this);
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(close, Dock.Right);
        var bar = new DockPanel { Height = height, Margin = new Thickness(10, 0, 0, 0), Children = { icon, close, name } };
        DockPanel.SetDock(bar, Dock.Top);
        _ = new TitleFrame(this, fitsContent: true) { Height = height * Theme.TextZoom };
        return bar;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Limit();
        // WPF put it into the middle with the height of all its words. Where that is more than the screen has, it would begin above the edge.
        UpdateLayout();
        nint handle = new WindowInteropHelper(this).Handle;
        Native.Move(handle, Native.Where(handle).Normal);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Limit();
    }

    private void Limit()
    {
        var room = Native.Room(this);
        (MaxWidth, MaxHeight) = (room.Width, room.Height);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Accessibility.Turn(e, (UIElement)Content);
    }
}
