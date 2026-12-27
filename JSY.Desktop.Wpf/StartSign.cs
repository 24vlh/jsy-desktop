using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>
/// A small window with the icon and the name of the application, for a start that takes long. At the first start on a computer Windows checks every file of .NET, and that can take ten seconds.
/// It is made with Windows alone and on a thread of its own, because WPF is what the person waits for. A usual start never shows it.
/// </summary>
internal static class StartSign
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    private const int Width = 340, Height = 88, Inset = 24, IconSize = 40;
    private static readonly ManualResetEventSlim Over = new();

    /// <summary>Wait, and show the sign when the window is not there by then.</summary>
    public static void Begin(string name)
    {
        var thread = new Thread(() =>
        {
            if (Over.Wait(Patience)) return;
            // Without the sign the start is only as quiet as before.
            try { Show(name); }
            catch (Exception) { }
        }) { IsBackground = true, Name = "Sign of the start" };
        thread.Start();
    }

    /// <summary>The window is there, or there will be none.</summary>
    public static void End() => Over.Set();

    private static void Show(string name)
    {
        bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        double scale = GetDpiForSystem() / 96.0;
        int Of(double size) => (int)Math.Round(size * scale);
        nint program = GetModuleHandleW(null), font = CreateFontW(-Of(18), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        // .NET puts the icon of a program there.
        nint icon = LoadImageW(program, 32512, 1, Of(IconSize), Of(IconSize), 0);
        nint ground = CreateSolidBrush(dark ? 0x1C1B1A : 0xFFFFFF);
        // Windows calls it for as long as the window lives, so it has to live as long.
        Answer paint = (window, message, wide, exact) =>
        {
            if (message != 0x0F) return DefWindowProcW(window, message, wide, exact);
            nint canvas = BeginPaint(window, out var area);
            _ = GetClientRect(window, out var room);
            _ = FillRect(canvas, ref room, ground);
            if (icon != 0) _ = DrawIconEx(canvas, Of(Inset), (room.Bottom - Of(IconSize)) / 2, icon, Of(IconSize), Of(IconSize), 0, 0, 3);
            nint before = SelectObject(canvas, font);
            _ = SetBkMode(canvas, 1);
            _ = SetTextColor(canvas, dark ? 0xFFFFFF : 0x1C1E1D);
            var line = new Box { Left = icon != 0 ? Of(Inset + IconSize + 16) : Of(Inset), Right = room.Right - Of(Inset), Bottom = room.Bottom };
            // One line in the middle, with points at its end when it is too long, and no letter for a key.
            _ = DrawTextW(canvas, name, -1, ref line, 0x04 | 0x20 | 0x8000 | 0x800);
            _ = SelectObject(canvas, before);
            _ = EndPaint(window, ref area);
            return 0;
        };
        const string kind = "JsyStartSign";
        var look = new Kind { Size = Marshal.SizeOf<Kind>(), Answer = Marshal.GetFunctionPointerForDelegate(paint), Program = program, Pointer = LoadCursorW(0, 32650), Name = Marshal.StringToHGlobalUni(kind) };
        _ = RegisterClassExW(ref look);
        _ = SystemParametersInfoW(0x30, 0, out var screen, 0);
        const int popup = unchecked((int)0x80000000), edge = 0x00800000, noKeyboard = 0x08000000, tool = 0x80;
        // It belongs to a window that nobody sees. So it has no button in the taskbar, and nobody takes it for the main window.
        nint owner = CreateWindowExW(tool, kind, "", popup, 0, 0, 0, 0, 0, 0, program, 0);
        nint sign = CreateWindowExW(tool | noKeyboard, kind, "", popup | edge, (screen.Left + screen.Right - Of(Width)) / 2, (screen.Top + screen.Bottom - Of(Height)) / 2, Of(Width), Of(Height), owner, 0, program, 0);
        int round = 2;
        _ = DwmSetWindowAttribute(sign, 33, ref round, sizeof(int));
        // Not with ShowWindow: its first call decides how Windows wants the main window, for example minimised.
        _ = SetWindowPos(sign, 0, 0, 0, 0, 0, 0x01 | 0x02 | 0x04 | 0x10 | 0x40);
        while (!Over.Wait(30))
            while (PeekMessageW(out var message, 0, 0, 0, 1)) _ = DispatchMessageW(ref message);
        _ = DestroyWindow(owner);
        _ = DeleteObject(font);
        _ = DeleteObject(ground);
        GC.KeepAlive(paint);
    }

    private delegate nint Answer(nint window, uint message, nint wide, nint exact);

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area { public nint Canvas; public int Erase; public Box Room; public int Restore, Update; public long Kept1, Kept2, Kept3, Kept4; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Letter { public nint Window; public uint What; public nint Wide, Exact; public uint Time; public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Kind { public int Size, Style; public nint Answer; public int More, MoreOfWindow; public nint Program, Icon, Pointer, Ground, Menu, Name, SmallIcon; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern nint LoadImageW(nint program, nint name, uint kind, int width, int height, uint how);
    [DllImport("user32.dll")] private static extern nint LoadCursorW(nint program, nint name);
    [DllImport("user32.dll")] private static extern ushort RegisterClassExW(ref Kind kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(int more, string kind, string title, int style, int left, int top, int width, int height, nint owner, nint menu, nint program, nint data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint window, uint message, nint wide, nint exact);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int left, int top, int width, int height, uint how);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfoW(uint what, uint value, out Box data, uint how);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Letter message, nint window, uint first, uint last, uint how);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref Letter message);
    [DllImport("user32.dll")] private static extern nint BeginPaint(nint window, out Area area);
    [DllImport("user32.dll")] private static extern bool EndPaint(nint window, ref Area area);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Box room);
    [DllImport("user32.dll")] private static extern int FillRect(nint canvas, ref Box room, nint brush);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(nint canvas, int left, int top, nint icon, int width, int height, uint step, nint brush, uint how);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DrawTextW(nint canvas, string text, int length, ref Box room, uint how);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateFontW(int height, int width, int slope, int turn, int weight, uint italic, uint line, uint strike, uint letters, uint exactness, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(int colour);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint canvas, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(nint canvas, int mode);
    [DllImport("gdi32.dll")] private static extern int SetTextColor(nint canvas, int colour);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
}
