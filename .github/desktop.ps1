# Says how large the screen of a test computer is and which windows stand on it, and puts them down.
# The live checks press with the real pointer, so a window of somebody else in front of theirs makes each of them fail.
# Only for a computer that is there for tests.
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class Desktop
{
    private delegate bool Each(IntPtr window, IntPtr nothing);
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr nothing);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int what);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int what);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int what, out int value, int size);

    public static string Screen() { return GetSystemMetrics(0) + " by " + GetSystemMetrics(1); }

    /// <summary>The windows that somebody would see, the first one in front, without the desktop and the taskbar.</summary>
    public static string[] Windows(bool putDown)
    {
        var found = new List<string>();
        EnumWindows((window, nothing) =>
        {
            var name = new StringBuilder(256); GetClassName(window, name, 256);
            int hidden; Box box; uint process;
            if (!IsWindowVisible(window) || IsIconic(window) || Array.IndexOf(new[] { "Progman", "WorkerW", "Shell_TrayWnd" }, name.ToString()) >= 0) return true;
            if (DwmGetWindowAttribute(window, 14, out hidden, 4) == 0 && hidden != 0) return true;
            GetWindowRect(window, out box); GetWindowThreadProcessId(window, out process);
            if (box.Right - box.Left < 2 || box.Bottom - box.Top < 2) return true;
            var title = new StringBuilder(256); GetWindowText(window, title, 256);
            string program; try { program = System.Diagnostics.Process.GetProcessById((int)process).ProcessName; } catch (ArgumentException) { program = "?"; }
            found.Add(program + ", \"" + title + "\", " + name + ", " + (box.Right - box.Left) + " by " + (box.Bottom - box.Top) + " at " + box.Left + ", " + box.Top + ((GetWindowLong(window, -20) & 8) != 0 ? ", always in front" : ""));
            if (putDown) ShowWindow(window, 6);
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
}
'@
"The screen has $([Desktop]::Screen()) pixels."
$before = [Desktop]::Windows($true)
"Windows on it: $($before.Count)"; $before
Start-Sleep -Seconds 2
$after = [Desktop]::Windows($false)
"Still there after they were put down: $($after.Count)"; $after
