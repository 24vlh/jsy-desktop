using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>
/// The Gallery says in its manifest that it draws for the scale of each monitor. This program starts through dotnet.exe, which says nothing, and Windows would only stretch a picture of its windows.
/// So it says the same by itself, before the first part of WPF is there.
/// </summary>
internal static class EveryScale
{
    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(nint mode);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(int what, int value, nint data, int how);

    public static bool See()
    {
        const nint eachMonitor = -4;
        return SetProcessDpiAwarenessContext(eachMonitor);
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint which, out uint paths, out uint modes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint which, ref uint paths, byte[] path, ref uint modes, byte[] mode, nint topology);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(int[] request);

    private static readonly int[] Steps = [100, 125, 150, 175, 200, 225, 250, 300, 350];

    /// <summary>The scale in the display settings of Windows. The numbers of Windows count from the scale that it recommends, which is 100 percent on a test computer.</summary>
    public static void Set(int percent)
    {
        const int scale = 0x9F, keep = 1;
        Checks.Check(SystemParametersInfo(scale, Array.IndexOf(Steps, percent), 0, keep), $"Windows refused {percent} percent.");
    }

    /// <summary>The largest scale that Windows offers for this screen. It also takes a larger one without a word and changes nothing.</summary>
    public static int Most()
    {
        const uint inUse = 2;
        const int askScale = -3, pathSize = 72, modeSize = 64;
        Checks.Equal(0, GetDisplayConfigBufferSizes(inUse, out uint paths, out uint modes), "Windows does not say how many screens there are.");
        byte[] path = new byte[paths * pathSize], mode = new byte[modes * modeSize];
        Checks.Equal(0, QueryDisplayConfig(inUse, ref paths, path, ref modes, mode, 0), "Windows does not name its screens.");
        // Which adapter, in two halves, and which of its outputs. The answer has the least step, the present one and the largest.
        int[] request = [askScale, 8 * sizeof(int), BitConverter.ToInt32(path, 0), BitConverter.ToInt32(path, 4), BitConverter.ToInt32(path, 8), 0, 0, 0];
        Checks.Equal(0, DisplayConfigGetDeviceInfo(request), "Windows does not say which scales the screen has.");
        return Steps[Math.Min(request[7], Steps.Length - 1)];
    }
}

/// <summary>
/// A window goes to a monitor with another scale, or somebody changes the scale while it is open. Windows sends the same message for both, and a test computer has one monitor.
/// </summary>
internal static partial class LiveChecks
{
    private const string ChangeScale = "--change-scale=";
    private static string scaleFolder = "";

    private static void AnotherScale()
    {
        Directory.CreateDirectory(scaleFolder);
        int pressed = 0;
        Button press = null!;
        AppShell Made()
        {
            var made = new AppShell("Test") { Width = 900, Height = 480 };
            made.AddPage("Servers", () =>
            {
                press = new Button { Content = "Press" };
                press.Click += (_, _) => pressed++;
                return new ContentPage(new Stack(new TextBlock { Text = "A page with some words" }, press));
            });
            made.AddPage("Other", () => new StackPanel());
            return made;
        }
        double Scale(Visual part) => VisualTreeHelper.GetDpi(part).DpiScaleX;
        bool Draws(Visual part, int percent) => Math.Abs(Scale(part) - percent / 100.0) < 0.01;
        void Change(int percent, Window window, Fixture steps)
        {
            EveryScale.Set(percent);
            steps.Until(() => Draws(window, percent), $"At {percent} percent the window still draws for {Scale(window):P0}.");
            steps.Render();
            steps.Wait(TimeSpan.FromMilliseconds(400));
        }
        string place;
        int most = EveryScale.Most();
        try
        {
            var shell = Made();
            using (var window = Show(shell))
            {
                shell.Open(new SidePanel { Title = "Details", Body = Words.Body("Something about this server") });
                window.Render();
                var size = new Size(shell.ActualWidth, shell.ActualHeight);
                double head = shell.Header.ActualHeight, panel = shell.Panel!.ActualWidth;
                Pictures.Save(shell, Path.Combine(scaleFolder, "100.png"));
                foreach (int percent in (int[])[150, most, 125])
                {
                    Change(percent, shell, window);
                    string now = $"{shell.ActualWidth:0.#} by {shell.ActualHeight:0.#} in place of {size.Width:0.#} by {size.Height:0.#}";
                    Check(Math.Abs(shell.ActualWidth - size.Width) < 3 && Math.Abs(shell.ActualHeight - size.Height) < 3, $"At {percent} percent the window has {now}.");
                    Check(Near(shell.Header.ActualHeight, head) && Math.Abs(shell.Panel.ActualWidth - panel) < 3, $"At {percent} percent the title bar has {shell.Header.ActualHeight:0.#} and the panel {shell.Panel.ActualWidth:0.#}.");
                    Check(shell.PointToScreen(default).Y >= 0, $"At {percent} percent the title bar is above the screen.");
                    int before = pressed;
                    window.Click(press);
                    Equal(before + 1, pressed, $"At {percent} percent a press misses its button.");
                    Pictures.Save(shell, Path.Combine(scaleFolder, $"{percent}.png"));

                    var answer = new Question("Trust this server?", "It has another key than last time.", "Deny", "Trust it").Ask();
                    var question = Asked(window);
                    window.Wait(TimeSpan.FromMilliseconds(700));
                    Check(Draws(question, percent) && question.PointToScreen(default).Y >= 0, $"At {percent} percent the question draws for {Scale(question):P0}.");
                    window.Click(Offered(question, "Deny"));
                    window.Until(() => answer.IsCompleted, "The answer did not arrive.");
                }
                Change(most, shell, window);
                place = shell.Place;

                shell.WindowState = WindowState.Maximized;
                window.Render();
                foreach (int percent in (int[])[100, 150])
                {
                    Change(percent, shell, window);
                    Equal(WindowState.Maximized, shell.WindowState, $"At {percent} percent the window is no longer maximised.");
                    var corner = shell.Header.PointToScreen(default);
                    Check(corner is { X: >= -0.5, Y: >= -0.5 }, $"At {percent} percent the title bar of a maximised window begins at {corner}.");
                    Pictures.Save(shell, Path.Combine(scaleFolder, $"{percent}-maximised.png"));
                }
            }
            // The place counts in pixels. On a screen with another scale it still has to be one that a person can use.
            EveryScale.Set(100);
            foreach (int percent in (int[])[100, 150])
            {
                EveryScale.Set(percent);
                var again = Made();
                again.Place = place;
                using var window = Show(again);
                window.Until(() => Draws(again, percent), $"At {percent} percent a new window draws for {Scale(again):P0}.");
                Check(again.PointToScreen(default).Y >= 0 && again.ActualWidth >= again.MinWidth, $"A window that was left at {most} percent opened at {percent} percent with {again.ActualWidth:0} by {again.ActualHeight:0}.");
            }
        }
        finally { EveryScale.Set(100); }
    }
}
