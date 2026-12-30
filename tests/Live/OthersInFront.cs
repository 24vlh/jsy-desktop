using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

/// <summary>
/// Which other programs came to the front since it was made. They take the keyboard along, so a check that asks where the keyboard is fails without a fault of the library.
/// It excuses nothing. A failure only says it.
/// </summary>
internal sealed class OthersInFront : IDisposable
{
    private delegate void Told(nint hook, uint what, nint window, int part, int child, uint thread, uint time);

    private static readonly SortedDictionary<string, int> all = [];
    private readonly List<string> names = [];
    // Windows calls it for as long as the hook lives, so it must not be collected before.
    private readonly Told told;
    private readonly nint hook;

    public OthersInFront()
    {
        told = (_, _, window, _, _, _, _) => Add(window);
        // 3 is a new window in front. 2 leaves out our own process, and the call comes with the messages of this thread.
        hook = SetWinEventHook(3, 3, 0, told, 0, 0, 2);
    }

    /// <summary>Their names in order, or nothing.</summary>
    public string Names()
    {
        // The call for the last one can still wait among the messages.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Add(GetForegroundWindow());
        return string.Join(", ", names);
    }

    /// <summary>Every program that came to the front during a check, with the number of times. Some checks start one themselves.</summary>
    public static string All => string.Join(", ", all.Select(one => $"{one.Key} {one.Value}"));

    public void Dispose() => UnhookWinEvent(hook);

    private void Add(nint window)
    {
        if (window == 0 || GetWindowThreadProcessId(window, out int id) == 0 || id == Environment.ProcessId) return;
        string name;
        try { name = Process.GetProcessById(id).ProcessName; }
        catch (ArgumentException) { name = "a program that ended"; }
        if (names.LastOrDefault() == name) return;
        names.Add(name);
        all[name] = all.GetValueOrDefault(name) + 1;
    }

    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, Told told, int process, int thread, uint how);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(nint window, out int process);
}
