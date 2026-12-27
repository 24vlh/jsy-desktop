using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>What keeps an <see cref="IdleLock"/> open.</summary>
public enum IdleUse
{
    /// <summary>Keys and the pointer in a window of the application.</summary>
    Application,
    /// <summary>Keys and the pointer anywhere on the PC, for an application that works beside the clock while the person is in other programs.</summary>
    Computer
}

/// <summary>
/// Locks the application when nobody has used it for a time, when Windows locks, when another person signs in, and before the computer sleeps.
/// It goes on while the window is hidden, and ends when the window closes for good or when it is disposed.
/// </summary>
/// <example><code>
/// var idle = IdleLock.Watch(shell, TimeSpan.FromMinutes(15), vault.Lock);
/// idle.Use = IdleUse.Computer;
/// (idle.WindowsLocks, idle.WindowsUnlocks) = (agent.Pause, agent.GoOn);
/// </code></example>
public sealed class IdleLock : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Size, Time;
    }

    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetLastInputInfo(ref Input input);

    private readonly Window window;
    private readonly Action run;
    private readonly DispatcherTimer clock;
    private TimeSpan time;
    private IdleUse use;
    private long last, locked;

    private IdleLock(Window window, TimeSpan time, Action run)
    {
        (this.window, this.run) = (window, run);
        clock = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher);
        clock.Tick += (_, _) => Look();
        SystemEvents.SessionSwitch += Switched;
        SystemEvents.PowerModeChanged += Sleeps;
        InputManager.Current.PreProcessInput += Used;
        window.Closed += Closed;
        last = Environment.TickCount64;
        Time = time;
    }

    /// <summary>Begin to watch.</summary>
    /// <param name="time">How long nobody uses the application, for example 5 minutes. Zero locks only together with Windows.</param>
    /// <param name="run">Locks. It can come again while everything is locked already.</param>
    public static IdleLock Watch(Window window, TimeSpan time, Action run) =>
        new(window ?? throw new ArgumentNullException(nameof(window)), time, run ?? throw new ArgumentNullException(nameof(run)));

    /// <summary>How long nobody uses the application before it locks. The person can choose it. Zero locks only together with Windows.</summary>
    public TimeSpan Time
    {
        get => time;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            time = value;
            Look();
        }
    }

    /// <summary>What counts as use. At first only the application itself.</summary>
    public IdleUse Use
    {
        get => use;
        set
        {
            use = value;
            Look();
        }
    }

    /// <summary>
    /// What to do in place of locking when only Windows locks, for example a pause: the person comes back with the password of Windows.
    /// Sleep, signing out, another person and the end of the time still lock. Without it Windows locks the application too.
    /// </summary>
    public Action? WindowsLocks { get; set; }

    /// <summary>The person is back at the open Windows, so a pause can end. What was locked stays locked.</summary>
    public Action? WindowsUnlocks { get; set; }

    /// <summary>One look at the end of the time, and none before it.</summary>
    private void Look()
    {
        clock.Stop();
        if (time == TimeSpan.Zero) return;
        // Nobody tells this program about keys in another one, so it asks Windows when it matters.
        if (use == IdleUse.Computer) last = Math.Max(last, Touched());
        var left = time - TimeSpan.FromMilliseconds(Environment.TickCount64 - last);
        if (left > TimeSpan.Zero) Start(left);
        else
        {
            // Locked once is enough until somebody was here again.
            if (last >= locked)
            {
                locked = Environment.TickCount64;
                run();
            }
            // The person can open it again without a key in this program, so the next look comes by itself.
            if (use == IdleUse.Computer) Start(time);
        }
    }

    private void Start(TimeSpan left)
    {
        // A clock cannot wait longer than 24 days.
        clock.Interval = left < TimeSpan.FromDays(1) ? left : TimeSpan.FromDays(1);
        clock.Start();
    }

    /// <summary>When a person last used a key or the pointer, in any program of this Windows session.</summary>
    private static long Touched()
    {
        var input = new Input { Size = (uint)Marshal.SizeOf<Input>() };
        long now = Environment.TickCount64;
        return GetLastInputInfo(ref input) ? now - unchecked((uint)now - input.Time) : now;
    }

    private void Used(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input.Device is not (KeyboardDevice or MouseDevice or TouchDevice or StylusDevice)) return;
        // WPF also sends the pointer again when something moves below it. Windows knows when a person really did something.
        last = Math.Max(last, Touched());
        // Locked before, and now somebody is here again.
        if (!clock.IsEnabled && time > TimeSpan.Zero && Environment.TickCount64 - last < time.TotalMilliseconds) Look();
    }

    private void Switched(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) Now(WindowsLocks ?? run);
        else if (e.Reason is SessionSwitchReason.SessionLogoff or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) Now(run);
        else if (e.Reason == SessionSwitchReason.SessionUnlock && WindowsUnlocks is { } back) Now(back);
    }

    private void Sleeps(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Now(run);
    }

    /// <summary>Windows waits for this answer before it sleeps, so it happens at once when this is the thread of the window.</summary>
    private void Now(Action act)
    {
        if (window.Dispatcher.CheckAccess()) act();
        else window.Dispatcher.BeginInvoke(act, DispatcherPriority.Send);
    }

    private void Closed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        clock.Stop();
        SystemEvents.SessionSwitch -= Switched;
        SystemEvents.PowerModeChanged -= Sleeps;
        InputManager.Current.PreProcessInput -= Used;
        window.Closed -= Closed;
    }
}

/// <summary>
/// Keys, a vault or a connection that stay open for a while after the person entered the secret. A second task in that time asks nothing:
/// give it to <see cref="SecretField.Keys"/> and the field is there only while the keys are locked. <see cref="IdleLock"/> can end it with <see cref="Lock"/>.
/// Use it from the thread of the window.
/// </summary>
public sealed class KeyTime
{
    private DispatcherTimer? clock;
    private long end;

    public bool IsOpen => end > Environment.TickCount64;

    /// <summary>When they lock by themselves. Null while they are locked.</summary>
    public DateTime? Until { get; private set; }

    /// <summary>They were opened or locked, or stay open for another time.</summary>
    public event Action? Changed;

    /// <summary>Wrong answers, also those in a panel that was closed meanwhile.</summary>
    internal Tries Tries { get; } = new();

    /// <summary>The secret was right. The keys stay open for this time from now.</summary>
    public void Open(TimeSpan time)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
        Tries.Clear();
        // The clock of the person can be set back, this one cannot. It also counts while the computer sleeps.
        end = Environment.TickCount64 + (long)time.TotalMilliseconds;
        Until = DateTime.Now + time;
        if (clock is null)
        {
            clock = Clocks.New();
            clock.Tick += (_, _) => Look();
        }
        Look();
        Changed?.Invoke();
    }

    /// <summary>Lock them now.</summary>
    public void Lock()
    {
        if (Until is null) return;
        clock?.Stop();
        (end, Until) = (0, null);
        Changed?.Invoke();
    }

    private void Look()
    {
        clock!.Stop();
        long left = end - Environment.TickCount64;
        if (left <= 0) Lock();
        else
        {
            clock.Interval = TimeSpan.FromMilliseconds(Math.Min(left, 86_400_000));
            clock.Start();
        }
    }
}

/// <summary>Wrong answers one after another, and the pause that follows the third one.</summary>
internal sealed class Tries
{
    private const int Free = 2;
    private int count;
    private long until;

    public int Seconds => (int)Math.Max(0, (until - Environment.TickCount64 + 999) / 1000);

    public void Add()
    {
        count++;
        if (count > Free) until = Environment.TickCount64 + 1000 * Math.Min(60, 5 << Math.Min(4, count - Free - 1));
    }

    public void Clear() => (count, until) = (0, 0);
}
