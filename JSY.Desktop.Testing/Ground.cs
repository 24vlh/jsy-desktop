using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Jsy.Desktop.Testing;

/// <summary>
/// A plain window in one quiet colour, right behind a window that is photographed. So its picture shows neither the symbols of the desktop nor another program,
/// and pictures of all applications have the same ground. It stays for one picture and takes neither the keyboard nor a place in the taskbar.
/// Menus, hints and questions of the photographed window stand above it, also where they reach over its edge.
/// </summary>
internal sealed class Ground : IDisposable
{
    /// <summary>Red, green and blue, as Windows counts them. Halfway between a light and a dark window, so both stand out with their shadow.</summary>
    private const int Colour = 0x9A | 0x9D << 8 | 0xA3 << 16;
    private const int Popup = unchecked((int)0x80000000), NoTaskbar = 0x80, NoFocus = 0x08000000, StaysInactive = 0x10, Shows = 0x40;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(int more, string kind, string name, int style, int x, int y, int width, int height, nint owner, nint menu, nint program, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint window, nint behind, int x, int y, int width, int height, int how);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern int FillRect(nint dc, in Area area, nint brush);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(int colour);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Area(int Left, int Top, int Right, int Bottom);

    private readonly nint window;

    /// <param name="front">The window that is photographed.</param>
    public Ground(nint front, int left, int top, int width, int height)
    {
        window = CreateWindowEx(NoTaskbar | NoFocus, "Static", "", Popup, left, top, width, height, 0, 0, 0, 0);
        if (window == 0) throw new Win32Exception();
        if (!SetWindowPos(window, front, left, top, width, height, StaysInactive | Shows))
        {
            var error = new Win32Exception();
            Dispose();
            throw error;
        }
        nint dc = GetDC(window), brush = CreateSolidBrush(Colour);
        _ = FillRect(dc, new Area(0, 0, width, height), brush);
        GdiFlush();
        DeleteObject(brush);
        _ = ReleaseDC(window, dc);
    }

    public void Dispose() => DestroyWindow(window);
}
