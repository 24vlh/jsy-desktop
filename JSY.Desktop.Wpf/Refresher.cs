using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// Keeps a window, a panel or another part up to date for as long as it is open. One function looks at how things are and shows it.
/// It runs for the first time as soon as the part is there, and again whenever something calls for it: an event of the engine, a time, a device or the person who comes back.
/// Two looks never run at once. What arrives during one brings one more after it, however often it arrived.
/// When the part closes, everything ends by itself and the token of a running look says so. A part that opens again looks again.
/// </summary>
/// <remarks>
/// For the progress of work use a <see cref="Job"/>. For a value that arrives with its event use <see cref="Progress{T}"/> of .NET, made on the thread of the window.
/// The look only reads. If it changed what it looks at, its own event would call for the next one without an end.
/// </remarks>
public sealed class Refresher
{
    private static int made;
    private readonly FrameworkElement owner;
    private readonly Func<CancellationToken, Task> look;
    private readonly string subject = "refresh " + Interlocked.Increment(ref made);
    private readonly List<Func<Action>> sources = [];
    private readonly List<Action> ends = [];
    private Window? window;
    private CancellationTokenSource? life;
    private Task running = Task.CompletedTask;
    private DispatcherTimer? clock;
    private Notice? told;
    private bool busy, more, failed, unseen, late;
    private int asked;

    /// <param name="owner">Whose life counts. A window lives until it is closed, also while it is hidden beside the clock. Every other part lives while it is in an open window, for example a panel until it closes and a page until another one shows.</param>
    /// <param name="look">Read how things are and show it. It begins on the thread of the window, so wait for slow work with await. An exception shows once as a message on the page or in the panel, and goes when a later look succeeds.</param>
    public Refresher(FrameworkElement owner, Func<CancellationToken, Task> look)
    {
        this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        this.look = look ?? throw new ArgumentNullException(nameof(look));
        if (owner is Window whole)
        {
            whole.SourceInitialized += (_, _) => Begin();
            whole.Closed += (_, _) => End();
            if (whole is AppShell shell) shell.Waits += Begin;
            if (PresentationSource.FromVisual(whole) is not null) owner.Dispatcher.BeginInvoke(Begin, Clocks.Late);
            return;
        }
        owner.Loaded += (_, _) => Begin();
        owner.Unloaded += (_, _) => End();
        if (owner.IsLoaded) owner.Dispatcher.BeginInvoke(() => { if (owner.IsLoaded) Begin(); }, Clocks.Late);
    }

    /// <summary>The same for a look that is done at once.</summary>
    public Refresher(FrameworkElement owner, Action look) : this(owner, AtOnce(look)) { }

    private static Func<CancellationToken, Task> AtOnce(Action look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return _ =>
        {
            look();
            return Task.CompletedTask;
        };
    }

    /// <summary>Look again when this event comes, on whatever thread: <c>.When(h => engine.Changed += h, h => engine.Changed -= h)</c>. It is heard only while the part lives.</summary>
    public Refresher When(Action<Action> add, Action<Action> remove)
    {
        ArgumentNullException.ThrowIfNull(add);
        ArgumentNullException.ThrowIfNull(remove);
        return When(again =>
        {
            add(again);
            return () => remove(again);
        });
    }

    /// <summary>The same for anything that can be heard, for example an event with arguments. Begin to hear, call what you were given when something happened, and return what ends it.</summary>
    public Refresher When(Func<Action, Action> connect)
    {
        ArgumentNullException.ThrowIfNull(connect);
        sources.Add(() => connect(Again));
        if (life is not null) ends.Add(connect(Again));
        return this;
    }

    /// <summary>Look again when this time has passed since the last look, for something that sends no event.</summary>
    /// <param name="unseen">Also while nobody sees the window or this part of it. Without it the look waits until the person is back, and then comes at once when it is due.</param>
    public Refresher Every(TimeSpan time, bool unseen = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(time, TimeSpan.FromMilliseconds(100));
        if (clock is not null) throw new InvalidOperationException("There is a time already.");
        this.unseen = unseen;
        clock = Clocks.New(time);
        clock.Tick += (_, _) =>
        {
            clock.Stop();
            if (unseen || IsSeen) Again();
            else late = true;
        };
        if (life is not null) clock.Start();
        return this;
    }

    /// <summary>
    /// Look again when a device comes or goes, for example a disk or a card. Windows says so before it knows everything about it, so two more looks follow after one second and after three.
    /// </summary>
    public Refresher WhenDevicesChange() => When(DeviceWatch.Hear);

    /// <summary>Look again when the person comes back from another program, where they may have changed something.</summary>
    public Refresher WhenActivated() => When(again =>
    {
        if (window is not { } here) return () => { };
        // The window also becomes active when it opens, and then the first look runs already.
        bool left = false;
        void Left(object? sender, EventArgs e) => left = true;
        void Back(object? sender, EventArgs e)
        {
            if (left) again();
            left = false;
        }
        here.Deactivated += Left;
        here.Activated += Back;
        return () =>
        {
            here.Deactivated -= Left;
            here.Activated -= Back;
        };
    });

    /// <summary>Something changed. This can come from any thread and as often as it likes: all calls until the look begins count as one, and the person's keys and clicks are not held up.</summary>
    public void Again()
    {
        if (Interlocked.Exchange(ref asked, 1) == 1) return;
        owner.Dispatcher.BeginInvoke(() =>
        {
            Volatile.Write(ref asked, 0);
            _ = Look();
        }, Clocks.Late);
    }

    /// <summary>Look now and wait for the end, for example after a command that changed something. When a look runs already, one more follows it, and this waits for both. After the end of the part it does nothing.</summary>
    public Task Look()
    {
        owner.VerifyAccess();
        if (life is null) return Task.CompletedTask;
        if (busy) more = true;
        else running = Work(life.Token);
        return running;
    }

    private async Task Work(CancellationToken token)
    {
        busy = true;
        clock?.Stop();
        late = false;
        do
        {
            more = false;
            try
            {
                await look(token);
                if (!token.IsCancellationRequested) Good();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                // What ends in the middle can fail in any way, and nobody waits for it any more.
                if (!token.IsCancellationRequested) Wrong(error);
            }
        }
        while (more && !token.IsCancellationRequested);
        busy = false;
        if (life is null) return;
        // The part closed and opened again while the old look still ran.
        if (life.Token != token) _ = Look();
        else clock?.Start();
    }

    private void Good()
    {
        failed = false;
        if (told is null) return;
        told.Visibility = Visibility.Collapsed;
        told = null;
    }

    /// <summary>It is said once. Whoever dismissed it does not meet it again with every look.</summary>
    private void Wrong(Exception error)
    {
        if (failed) return;
        failed = true;
        Command.Note(error);
        told = AppShell.Report(owner, Lang.Say("refresh.failed"), error, subject);
        // Without an AppShell nobody could show it.
        if (told is null) Command.Raise(error);
    }

    private void Begin()
    {
        if (life is not null) return;
        life = new CancellationTokenSource();
        window = owner as Window ?? Window.GetWindow(owner);
        if (window is not null)
        {
            window.StateChanged += Seen;
            // A window that closes does not always say to its parts that they are gone.
            if (window != owner) window.Closed += Gone;
        }
        // A part can be out of sight in a window that shows, for example behind the page of a locked application.
        owner.IsVisibleChanged += SeenAgain;
        foreach (var source in sources) ends.Add(source());
        _ = Look();
    }

    private void End()
    {
        if (life is null) return;
        clock?.Stop();
        foreach (var end in ends) end();
        ends.Clear();
        owner.IsVisibleChanged -= SeenAgain;
        if (window is not null)
        {
            window.StateChanged -= Seen;
            window.Closed -= Gone;
        }
        (window, failed) = (null, false);
        var over = life;
        life = null;
        over.Cancel();
    }

    private void Gone(object? sender, EventArgs e) => End();
    private bool IsSeen => owner.IsVisible && window is { WindowState: not WindowState.Minimized };
    private void SeenAgain(object sender, DependencyPropertyChangedEventArgs e) => Seen(sender, EventArgs.Empty);

    private void Seen(object? sender, EventArgs e)
    {
        if (late && IsSeen) Again();
    }
}

/// <summary>
/// Hears from Windows that a device came or went. A window that waits beside the clock has no handle yet and one inside another hears nothing, so this has a window of its own that nobody sees.
/// It is there only while somebody listens.
/// </summary>
internal static class DeviceWatch
{
    private const int DeviceChange = 0x0219, NodesChanged = 7, Arrived = 0x8000, Removed = 0x8004, Popup = unchecked((int)0x80000000), Tool = 0x80;
    private static readonly TimeSpan[] After = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];
    [ThreadStatic] private static Ear? ear;

    public static Action Hear(Action changed)
    {
        var mine = ear ??= new Ear();
        mine.Changed += changed;
        return () =>
        {
            mine.Changed -= changed;
            if (!mine.IsUsed) mine.Dispose();
        };
    }

    private sealed class Ear : IDisposable
    {
        private readonly HwndSource window;
        private readonly DispatcherTimer later = Clocks.New();
        private int step;

        public Ear()
        {
            window = new HwndSource(new HwndSourceParameters("Devices") { WindowStyle = Popup, ExtendedWindowStyle = Tool, Width = 0, Height = 0 });
            window.AddHook(Heard);
            later.Tick += (_, _) =>
            {
                later.Stop();
                Changed?.Invoke();
                if (++step < After.Length) Wait();
            };
        }

        public event Action? Changed;
        public bool IsUsed => Changed is not null;

        public void Dispose()
        {
            if (ear == this) ear = null;
            later.Stop();
            window.Dispose();
        }

        private void Wait() => (later.Interval, later.IsEnabled) = (After[step], true);

        private nint Heard(nint handle, int message, nint what, nint about, ref bool isDone)
        {
            if (message == DeviceChange && what is NodesChanged or Arrived or Removed)
            {
                later.Stop();
                step = 0;
                Changed?.Invoke();
                Wait();
            }
            return 0;
        }
    }
}
