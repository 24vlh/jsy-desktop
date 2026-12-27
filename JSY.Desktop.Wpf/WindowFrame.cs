using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// What Windows draws around a window. The style JsyWindow gives the title bar the colour of the theme.
/// An <see cref="AppShell"/> has its header in the title bar.
/// </summary>
public static class WindowFrame
{
    /// <summary>The colour of the title bar. Its words become light or dark to fit.</summary>
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.RegisterAttached(
        "Caption", typeof(Brush), typeof(WindowFrame), new PropertyMetadata(null, Changed));
    public static Brush? GetCaption(DependencyObject element) => (Brush?)element.GetValue(CaptionProperty);
    public static void SetCaption(DependencyObject element, Brush? value) => element.SetValue(CaptionProperty, value);

    /// <summary>The colour of the thin line around the window. Without one Windows draws its usual grey, and that is lost on black, so the contrast look has its own.</summary>
    public static readonly DependencyProperty EdgeProperty = DependencyProperty.RegisterAttached(
        "Edge", typeof(Brush), typeof(WindowFrame), new PropertyMetadata(null, Changed));
    public static Brush? GetEdge(DependencyObject element) => (Brush?)element.GetValue(EdgeProperty);
    public static void SetEdge(DependencyObject element, Brush? value) => element.SetValue(EdgeProperty, value);

    /// <summary>The pointer is over a button that Windows handles itself, the one that maximises the window.</summary>
    public static readonly DependencyProperty IsOverProperty = DependencyProperty.RegisterAttached(
        "IsOver", typeof(bool), typeof(WindowFrame), new FrameworkPropertyMetadata(false));
    public static bool GetIsOver(DependencyObject element) => (bool)element.GetValue(IsOverProperty);
    public static void SetIsOver(DependencyObject element, bool value) => element.SetValue(IsOverProperty, value);

    /// <summary>The same button is pressed.</summary>
    public static readonly DependencyProperty IsDownProperty = DependencyProperty.RegisterAttached(
        "IsDown", typeof(bool), typeof(WindowFrame), new FrameworkPropertyMetadata(false));
    public static bool GetIsDown(DependencyObject element) => (bool)element.GetValue(IsDownProperty);
    public static void SetIsDown(DependencyObject element, bool value) => element.SetValue(IsDownProperty, value);

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window) return;
        window.SourceInitialized -= Paint;
        if (new WindowInteropHelper(window).Handle != 0) Paint(window, EventArgs.Empty);
        else window.SourceInitialized += Paint;
    }

    private static void Paint(object? sender, EventArgs e)
    {
        var window = (Window)sender!;
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || GetCaption(window) is not SolidColorBrush { Color: var back }) return;
        bool dark = .299 * back.R + .587 * back.G + .114 * back.B < 128, own = SystemParameters.HighContrast;
        // Windows 10 knows only light and dark. It refuses the exact colours, which does no harm.
        Native.Set(handle, Native.DarkMode, dark && !own ? 1 : 0);
        Native.Set(handle, Native.CaptionColour, own ? Native.UsualColour : back.R | back.G << 8 | back.B << 16);
        Native.Set(handle, Native.TextColour, own ? Native.UsualColour : dark ? 0xFFFFFF : 0);
        // In its own contrast themes Windows draws the edge as they say.
        Native.Set(handle, Native.EdgeColour, !own && GetEdge(window) is SolidColorBrush { Color: { A: > 0 } line } ? line.R | line.G << 8 | line.B << 16 : Native.UsualColour);
    }
}

/// <summary>The few functions of Windows that WPF does not offer.</summary>
internal static class Native
{
    public const int DarkMode = 20, EdgeColour = 34, CaptionColour = 35, TextColour = 36, UsualColour = -1;
    public const int NewTitle = 0x0C, NewIcon = 0x80, NonClientSize = 0x83, NonClientActivate = 0x86, NonClientRightUp = 0xA5;
    public const int NonClientHitTest = 0x84, NonClientMove = 0xA0, NonClientDown = 0xA1, NonClientUp = 0xA2, NonClientDouble = 0xA3, NonClientLeave = 0x2A2;
    public const int MaximiseButton = 9;

    [StructLayout(LayoutKind.Sequential)]
    public struct Box
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Placement
    {
        public int Length, Flags, Show, MinX, MinY, MaxX, MaxY;
        public Box Normal;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Screen
    {
        public int Length;
        public Box Whole, Work;
        public int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public int Length;
        public nint Window;
        public int Flags, Times, Pause;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(nint window, ref Margins margins);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int left, int top, int width, int height, uint how);
    [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint window, int message, nint wide, nint exact);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern nint GetSystemMenu(nint window, bool reset);
    [DllImport("user32.dll")] private static extern int EnableMenuItem(nint menu, int item, int how);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(nint menu, int how, int left, int top, nint window, nint area);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, int message, nint wide, nint exact);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint window, ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(nint window, ref Placement placement);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(ref Box place, int otherwise);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, int otherwise);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint screen, ref Screen info);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FlashInfo info);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint state);

    /// <summary>The person works in a window of this program now, and not in another one.</summary>
    public static bool HasKeyboard => GetForegroundWindow() is not 0 and var window && GetWindowThreadProcessId(window, out int process) != 0 && process == Environment.ProcessId;

    public static void Set(nint window, int attribute, int value) => _ = DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    /// <summary>What Windows does with a message by itself.</summary>
    public static nint Usual(nint window, int message, nint wide, nint exact) => DefWindowProcW(window, message, wide, exact);

    /// <summary>The frame of Windows lies behind the whole window, and Windows asks again how large the inside is.</summary>
    public static void FrameBehind(nint window)
    {
        var all = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        _ = DwmExtendFrameIntoClientArea(window, ref all);
        const uint sameSize = 1, samePlace = 2, sameOrder = 4, quiet = 0x10, newFrame = 0x20;
        SetWindowPos(window, 0, 0, 0, 0, 0, sameSize | samePlace | sameOrder | quiet | newFrame);
    }

    /// <summary>Windows draws a title bar when the title or the icon changes, but only in a window that it takes for visible.</summary>
    public static nint Unseen(nint window, Func<nint> change)
    {
        const int style = -16, visible = 0x10000000;
        nint before = GetWindowLongPtrW(window, style);
        if ((before & visible) == 0) return change();
        SetWindowLongPtrW(window, style, before & ~(nint)visible);
        try { return change(); }
        finally { SetWindowLongPtrW(window, style, before); }
    }

    /// <summary>The menu to move, size and close the window, as a press with the right button on a title bar opens it.</summary>
    public static void SystemMenu(nint window, int left, int top, bool isWhole, bool sizes)
    {
        const int size = 0xF000, move = 0xF010, minimise = 0xF020, maximise = 0xF030, restore = 0xF120, off = 1, answers = 0x100, command = 0x112;
        nint menu = GetSystemMenu(window, false);
        foreach (var (item, on) in ((int, bool)[])[(restore, isWhole), (move, !isWhole), (size, sizes && !isWhole), (minimise, true), (maximise, sizes && !isWhole)]) EnableMenuItem(menu, item, on ? 0 : off);
        if (TrackPopupMenuEx(menu, answers, left, top, window, 0) is not 0 and var chosen) PostMessageW(window, command, chosen, 0);
    }

    /// <summary>How far a maximised window reaches beyond the screen, in pixels.</summary>
    public static int Overlap(nint window)
    {
        uint dpi = GetDpiForWindow(window);
        const int frame = 32, padding = 92;
        return GetSystemMetricsForDpi(frame, dpi) + GetSystemMetricsForDpi(padding, dpi);
    }

    public static Placement Where(nint window)
    {
        var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
        GetWindowPlacement(window, ref placement);
        return placement;
    }

    /// <summary>How large a window can be on its own screen, beside the taskbar.</summary>
    public static Size Room(Window window)
    {
        const int nearest = 2;
        nint handle = new WindowInteropHelper(window).Handle;
        var info = new Screen { Length = Marshal.SizeOf<Screen>() };
        if (handle == 0 || !GetMonitorInfoW(MonitorFromWindow(handle, nearest), ref info)) return SystemParameters.WorkArea.Size;
        var scale = VisualTreeHelper.GetDpi(window);
        return new Size(info.Work.Width / scale.DpiScaleX, info.Work.Height / scale.DpiScaleY);
    }

    /// <summary>Put a window that is not shown yet on a screen that exists, all of it. False when that place is gone.</summary>
    public static bool Move(nint window, Box place)
    {
        var info = new Screen { Length = Marshal.SizeOf<Screen>() };
        nint screen = MonitorFromRect(ref place, 0);
        if (screen == 0 || place.Width < 100 || place.Height < 100 || !GetMonitorInfoW(screen, ref info)) return false;
        int width = Math.Min(place.Width, info.Work.Width), height = Math.Min(place.Height, info.Work.Height);
        // Windows counts such a place from the corner beside the taskbar, so a taskbar at the top or at the left is already in it.
        int left = Math.Clamp(place.Left, info.Whole.Left, info.Whole.Left + info.Work.Width - width), top = Math.Clamp(place.Top, info.Whole.Top, info.Whole.Top + info.Work.Height - height);
        var placement = Where(window);
        placement.Flags = placement.Show = 0;
        placement.Normal = new Box { Left = left, Top = top, Right = left + width, Bottom = top + height };
        // On a screen with another scale Windows changes the size once. The second time it is already there.
        return SetWindowPlacement(window, ref placement) && SetWindowPlacement(window, ref placement);
    }

    /// <summary>Let the button in the taskbar flash until the window comes forward.</summary>
    public static void Flash(nint window)
    {
        const int taskbar = 2, untilForward = 12;
        var info = new FlashInfo { Length = Marshal.SizeOf<FlashInfo>(), Window = window, Flags = taskbar | untilForward, Times = 3 };
        FlashWindowEx(ref info);
    }

    /// <summary>The PC does not go to sleep by itself while this is on. The screen may. Call it always from the same thread.</summary>
    public static void StayAwake(bool on)
    {
        const uint lasting = 0x80000000, system = 1;
        SetThreadExecutionState(on ? lasting | system : lasting);
    }
}
