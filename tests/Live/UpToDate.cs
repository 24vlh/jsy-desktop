using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>What shows follows what is there, for as long as somebody can see it.</summary>
internal static partial class LiveChecks
{
    private const string OpenedBy = "--opened", LooksBeside = "--looks";

    /// <summary>An engine as an application has it. It says from its own thread that something changed, and answers when it is told to.</summary>
    private sealed class Engine
    {
        private readonly List<TaskCompletionSource> open = [];
        public int Asked, Ended;
        public event Action? Changed;
        public bool IsHeard => Changed is not null;
        public Exception? Fault;
        public void Tell() => Task.Run(() => Changed?.Invoke()).Wait();

        public async Task Read(CancellationToken stop)
        {
            Asked++;
            var answer = new TaskCompletionSource();
            open.Add(answer);
            using var end = stop.Register(() => { Ended++; answer.TrySetCanceled(stop); });
            await answer.Task;
            if (Fault is { } fault) throw fault;
        }

        public void Answer() => open[^1].TrySetResult();
    }

    private static void LooksOnceMore()
    {
        var engine = new Engine();
        var (shell, _) = TestShell();
        var looks = new Refresher(shell, engine.Read).When(changed => engine.Changed += changed, changed => engine.Changed -= changed);
        Equal(0, engine.Asked, "Before there is a window nobody needs the first look.");
        using var window = Show(shell);
        Equal(1, engine.Asked, "The first look should begin with the window, once.");
        for (int i = 0; i < 40; i++) engine.Tell();
        window.Render();
        Equal(1, engine.Asked, "Two looks ran at the same time.");
        engine.Answer();
        window.Until(() => engine.Asked == 2, "What came during a look was not looked at.");
        engine.Answer();
        window.Render();
        Equal(2, engine.Asked, "Forty changes during one look need one more look, not forty.");
        bool done = false;
        looks.Look().ContinueWith(_ => done = true, TaskScheduler.Default);
        window.Render();
        Check(engine.Asked == 3 && !done, "Whoever asks for a look should be able to wait for its end.");
        shell.Close();
        window.Render();
        Check(engine.Ended == 1 && !engine.IsHeard, "The window closed, and its look goes on or still hears the engine.");
        looks.Again();
        window.Render();
        Equal(3, engine.Asked, "A closed window looked again.");
    }

    private static void LooksWhileOpen()
    {
        var engine = new Engine();
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var panel = new SidePanel { Title = "Disk", Body = new Stack(Words.Body("Some words")) };
        _ = new Refresher(panel, engine.Read).When(changed => engine.Changed += changed, changed => engine.Changed -= changed);
        Equal(0, engine.Asked, "A panel that never opened looked.");
        shell.Open(panel);
        window.Until(() => engine.Asked == 1, "The panel opened and did not look.");
        engine.Fault = new InvalidOperationException("The engine does not answer.");
        engine.Answer();
        string Said() => string.Join('|', Parts<Notice>(panel).Where(notice => notice.IsVisible).Select(notice => notice.Message));
        window.Until(() => Said() == "The engine does not answer.", "A look failed, and the panel says nothing.");
        Parts<Notice>(panel).First(notice => notice.IsVisible).Visibility = Visibility.Collapsed;
        engine.Tell();
        window.Until(() => engine.Asked == 2, "After a failure the panel should look again.");
        engine.Answer();
        window.Render();
        Equal("", Said(), "The same failure came back after the person had dismissed it.");
        engine.Fault = null;
        engine.Tell();
        window.Until(() => engine.Asked == 3, "The panel stopped looking.");
        engine.Answer();
        window.Render();
        engine.Fault = new InvalidOperationException("Again no answer.");
        engine.Tell();
        window.Until(() => engine.Asked == 4, "The panel stopped looking.");
        engine.Answer();
        window.Until(() => Said() == "Again no answer.", "A new failure after a good look is news.");
        engine.Fault = null;
        engine.Tell();
        window.Until(() => engine.Asked == 5, "The panel stopped looking.");
        engine.Answer();
        window.Until(() => Said() == "", "The message stayed although the panel could look again.");
        shell.ClosePanel();
        window.Render();
        Check(!engine.IsHeard, "A closed panel still hears the engine.");
        shell.Open(panel);
        window.Until(() => engine.Asked == 6 && engine.IsHeard, "A panel that opens again should look again.");
    }

    private static void LooksByTheClock()
    {
        int looks = 0;
        var (shell, _) = TestShell();
        _ = new Refresher(shell, () => looks++).Every(TimeSpan.FromMilliseconds(200)).WhenActivated();
        using var window = Show(shell);
        window.Until(() => looks >= 3, "The time passed and nobody looked.");
        shell.WindowState = WindowState.Minimized;
        window.Wait(TimeSpan.FromMilliseconds(400));
        int before = looks;
        window.Wait(TimeSpan.FromSeconds(1));
        Equal(before, looks, "It looks although nobody sees the window.");
        shell.WindowState = WindowState.Normal;
        window.Until(() => looks > before, "The person is back and sees old things.");

        // The window shows, and this part of it does not.
        int inside = 0;
        var part = new TextBlock { Text = "Free space" };
        _ = new Refresher(part, () => inside++).Every(TimeSpan.FromMilliseconds(200));
        shell.Open(new SidePanel { Title = "Disk", Body = new Stack(part) });
        window.Until(() => inside >= 3, "The time passed and nobody looked for the panel.");
        shell.Front = new TextBox { Text = "The vault is locked." };
        window.Wait(TimeSpan.FromMilliseconds(400));
        before = inside;
        window.Wait(TimeSpan.FromSeconds(1));
        Equal(before, inside, "It looks although another page covers the panel.");
        shell.Front = null;
        window.Until(() => inside > before, "The panel shows again, with old things.");
    }

    /// <summary>An error that nobody shows leaves the window. <see cref="AppStart"/> would tell the person, and here it comes out of the wait.</summary>
    private static void Escapes(Fixture window, Action act, string words, string message)
    {
        try
        {
            act();
            for (int i = 0; i < 50; i++) window.Wait(TimeSpan.FromMilliseconds(100));
        }
        catch (Exception error) when (error.Message == words) { return; }
        throw new InvalidOperationException(message);
    }

    /// <summary>An error that is lost makes everything after it a riddle.</summary>
    private static void ErrorsAreNotLost()
    {
        // Somebody who only listens to errors fails. The first error still shows, the second one is heard, and the looks go on.
        int looks = 0;
        bool ill = false;
        var (shell, _) = TestShell();
        using (var window = Show(shell))
        {
            var part = new TextBlock { Text = "Free space" };
            _ = new Refresher(part, () =>
            {
                looks++;
                if (ill) throw new InvalidOperationException("The disk does not answer.");
            }).Every(TimeSpan.FromMilliseconds(200));
            var panel = new SidePanel { Title = "Disk", Body = new Stack(part) };
            shell.Open(panel);
            window.Until(() => looks > 0, "Nobody looked.");
            static void Listen(Exception error) => throw new InvalidOperationException("The listener failed.");
            Command.Failed += Listen;
            try { Escapes(window, () => ill = true, "The listener failed.", "The error of the listener was lost."); }
            finally { Command.Failed -= Listen; }
            Check(Parts<Notice>(panel).Any(notice => notice.IsVisible && notice.Message == "The disk does not answer."), "The person does not read what went wrong.");
            (int before, ill) = (looks, false);
            window.Until(() => looks > before, "After an error of a listener nobody looks any more.");
        }

        // Without an AppShell nobody can show it. The one above is closed, because it would.
        var alone = new TextBlock { Text = "Alone" };
        using (var small = new Fixture(new Stack(alone)))
            Escapes(small, () => _ = new Refresher(alone, () => throw new InvalidOperationException("Nobody can show this.")), "Nobody can show this.", "The error of a look was lost.");

        // What a part does later has no caller who could hear of it.
        bool breaks = false;
        var tick = new CheckBox { Content = "Remote" };
        var shown = new Shown();
        var address = shown.When(new Border(), () => breaks ? throw new InvalidOperationException("The condition failed.") : true);
        shown.Follows(tick);
        using (var small = new Fixture(new Stack(tick, address)))
        {
            breaks = true;
            Escapes(small, () => tick.IsChecked = true, "The condition failed.", "The error of a condition was lost.");
            breaks = false;
        }
    }

    /// <summary>What it gives back, and what it writes meanwhile.</summary>
    private static (int Result, string Said) Heard(Func<int> run)
    {
        var (said, before) = (new StringWriter(), Console.Out);
        Console.SetOut(said);
        try { return (run(), said.ToString()); }
        finally { Console.SetOut(before); }
    }

    /// <summary>A check that loses an error says that something works which does not.</summary>
    private static void ChecksHearLostErrors()
    {
        var (failed, said) = Heard(() => Jsy.Desktop.Testing.Checks.Run([], null, ("A task fails and nobody waits for it", Lose)));
        Check(failed == 1 && said.Contains("Nobody waited for this.", StringComparison.Ordinal), "The check passed although its task failed.");
        (failed, said) = Heard(() => Jsy.Desktop.Testing.Checks.Run(["never"], null, ("A check with another name", () => { })));
        Check(failed == 1 && said.Contains("No check has \"never\"", StringComparison.Ordinal), "A name without a check should fail.");

        // In a method of its own, so nothing here still holds the task.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Lose() => _ = Task.FromException(new InvalidOperationException("Nobody waited for this."));
    }

    private static void FilesOfTheStart() => InAFolder((folder, begin) =>
    {
        string letter = Path.Combine(folder.FullName, "letter.txt");
        File.WriteAllText(letter, "");
        var program = begin([OpenedBy, Two, letter]);
        Check(program.WaitForExit(30_000), "The program did not end.");
        Equal("letter.txt;;", File.ReadAllText(Path.Combine(folder.FullName, "opened")), "The loaded window should find the file of the start, and the one that is made again after a change of language none.");
    });

    private static void ReadsFiles(AppStarted started, AppShell shell, string folder) => shell.Loaded += (_, _) =>
    {
        File.AppendAllText(Path.Combine(folder, "opened"), string.Join(',', started.Files.Select(Path.GetFileName)) + ";");
        shell.Dispatcher.BeginInvoke(() =>
        {
            if (started.LanguageCode == "en") started.LanguageCode = "ro";
            else shell.Quit();
        }, DispatcherPriority.ApplicationIdle);
    };

    private static void LooksForDevices() => InAFolder((folder, begin) =>
    {
        string file = Path.Combine(folder.FullName, "looked");
        string Looked() => File.Exists(file) ? File.ReadAllText(file) : "";
        var program = begin([AppStart.Quietly, LooksBeside]);
        HasStarted(folder);
        Wait(() => Looked() == "b", "An application beside the clock should look once without its window.");
        void Say(nint what) { foreach (nint window in WindowsOf(program, visible: false)) SendMessageW(window, 0x0219, what, 0); }
        Say(0x18);
        Thread.Sleep(1500);
        Equal("b", Looked(), "Windows asked something else, and no device came or went.");
        Say(7);
        Wait(() => Looked().Length >= 2, "A device came and nobody looked.");
        Wait(() => Looked().Length == 4, "Windows knows a new disk only after a moment, so two more looks should follow.");
        Thread.Sleep(2500);
        Equal("bbbb", Looked(), "It goes on looking although nothing happened.");
    });
}
