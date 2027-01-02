using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The header of a window takes the place of its title bar. Windows still draws the shadow and the round corners, and it still knows where the window is moved,
/// sized and maximised, because the few messages that ask for this get their answer here.
/// WindowChrome of WPF does the same. It costs a tenth of a second at every start, because it searches all properties of a window and lays the first page out twice.
/// </summary>
internal sealed class TitleFrame
{
    /// <summary>So wide is the edge that sizes the window.</summary>
    private const double Edge = 6;
    private const int Client = 1, Title = 2;
    private static readonly int[,] Edges = { { 13, 12, 14 }, { 10, Client, 11 }, { 16, 15, 17 } };
    private readonly Window window;

    /// <param name="fitsContent">The window is as high as its content. WPF would take the change of the frame for a size that somebody gave it, so this waits until the window has its own.</param>
    public TitleFrame(Window window, bool fitsContent = false)
    {
        this.window = window;
        if (fitsContent)
        {
            window.SourceInitialized += (_, _) => Take((HwndSource)PresentationSource.FromVisual(window));
            return;
        }
        // This comes before the first layout, so the page finds the whole window at once.
        PresentationSource.AddSourceChangedHandler(window, (_, e) =>
        {
            if (e.NewSource is HwndSource source) Take(source);
        });
    }

    /// <summary>The upper part of the window, in points. The person moves the window there.</summary>
    public double Height { get; set; }

    /// <summary>This part and everything in it gets the pointer itself, also in the title bar.</summary>
    public static readonly DependencyProperty IsPressableProperty = DependencyProperty.RegisterAttached(
        "IsPressable", typeof(bool), typeof(TitleFrame), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static void SetIsPressable(DependencyObject part, bool value) => part.SetValue(IsPressableProperty, value);

    private void Take(HwndSource source)
    {
        source.AddHook(Listen);
        // The frame of Windows reaches behind the whole window. Without this there is no shadow, and the free part is black while the window grows.
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        Native.FrameBehind(source.Handle);
    }

    private nint Listen(nint handle, int message, nint wide, nint exact, ref bool handled)
    {
        switch (message)
        {
            case Native.NonClientSize:
                // Nothing of the window belongs to a frame. While it grows, all of it is drawn again.
                handled = true;
                const int redraw = 0x300;
                return wide != 0 ? redraw : 0;
            case Native.NonClientActivate:
                // Windows would draw its title bar over the header.
                handled = true;
                return Native.Usual(handle, message, wide, -1);
            case Native.NewTitle or Native.NewIcon:
                handled = true;
                return Native.Unseen(handle, () => Native.Usual(handle, message, wide, exact));
            case Native.NonClientHitTest when PresentationSource.FromVisual(window) is not null:
                handled = true;
                return Part(window.PointFromScreen(new Point((short)(exact & 0xFFFF), (short)(exact >> 16 & 0xFFFF))));
            case Native.NonClientRightUp when wide == Title:
                handled = true;
                Native.SystemMenu(handle, (short)(exact & 0xFFFF), (short)(exact >> 16 & 0xFFFF), window.WindowState == WindowState.Maximized, window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip);
                break;
        }
        return 0;
    }

    /// <summary>What Windows does with the pointer here.</summary>
    private int Part(Point at)
    {
        bool sizes = window.WindowState == WindowState.Normal && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        static int Side(double at, double length) => at < Edge ? 0 : at >= length - Edge ? 2 : 1;
        int part = sizes ? Edges[Side(at.Y, window.ActualHeight), Side(at.X, window.ActualWidth)] : Client;
        if (part == Client && at.Y >= 0 && at.Y < Height) part = Title;
        return part != Client && window.InputHitTest(at) is DependencyObject under && (bool)under.GetValue(IsPressableProperty) ? Client : part;
    }
}
