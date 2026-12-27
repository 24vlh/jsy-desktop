using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// While somebody can read a secret in a window, Windows gives its content to the screen only. A screen picture, a shared screen and a program for remote control get black in its place.
/// The window stays where it is for them, because one that vanishes looks like a crash.
/// </summary>
internal static class ScreenShield
{
    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint how);

    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetWindowDisplayAffinity(nint window, out uint how);

    private const uint OnlyTheScreen = 1;

    private sealed class Held(nint handle, uint before)
    {
        public readonly nint Handle = handle;
        /// <summary>What the application itself asked for.</summary>
        public readonly uint Before = before;
        public readonly HashSet<object> Parts = [];
        public DispatcherTimer? Clock;
    }

    private static readonly ConditionalWeakTable<Window, Held> Windows = [];
    private static readonly ConditionalWeakTable<object, Window> Places = [];

    /// <summary>Call it before the secret is drawn. False when Windows does not keep the window out of pictures.</summary>
    public static bool Raise(FrameworkElement part)
    {
        if (Window.GetWindow(part) is not { } window || new WindowInteropHelper(window).Handle is not (not 0 and var handle)) return false;
        if (Windows.TryGetValue(window, out var held)) held.Clock?.Stop();
        else
        {
            GetWindowDisplayAffinity(handle, out uint before);
            Windows.Add(window, held = new Held(handle, before));
        }
        held.Parts.Add(part);
        Places.AddOrUpdate(part, window);
        return held.Before != 0 || SetWindowDisplayAffinity(handle, OnlyTheScreen);
    }

    /// <summary>Call it after the secret is gone. The picture without it has to be on the screen first, so the window waits a moment.</summary>
    public static void Lower(FrameworkElement part)
    {
        if (!Places.TryGetValue(part, out var window) || !Windows.TryGetValue(window, out var held)) return;
        Places.Remove(part);
        held.Parts.Remove(part);
        if (held.Parts.Count > 0) return;
        if (held.Clock is null)
        {
            held.Clock = Clocks.New(TimeSpan.FromMilliseconds(250));
            held.Clock.Tick += (_, _) =>
            {
                held.Clock.Stop();
                Windows.Remove(window);
                SetWindowDisplayAffinity(held.Handle, held.Before);
            };
        }
        held.Clock.Start();
    }
}
