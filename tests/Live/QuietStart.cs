using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>An application that starts together with Windows, as a program of its own. A window that never shows can't be proven from the inside.</summary>
internal static partial class LiveChecks
{
    private const string BesideIn = "--beside=", QuietName = "Quiet test";

    /// <summary>The program. What it does after a second stands in its arguments.</summary>
    internal static int Beside(string folder, string[] arguments)
    {
        if (arguments.Contains(First)) TellWhoReadsLooks(folder);
        if (arguments.Contains(IntoTheGap)) return LoadIntoTheGap(folder);
        if (arguments.Contains(InOrder)) TellWhatIsLoadedBeside(folder);
        if (arguments.Contains(OwnApplication)) return BeginsInItsOwn(folder, arguments);
        return Begins(folder, arguments);
    }

    private static int Begins(string folder, string[] arguments) => AppStart.Run(new AppOptions(QuietName) { DataFolder = arguments.Contains(UsesItsOwnData) ? null : folder, LanguageCode = "en", Words = WordsFor(arguments) }, arguments, started =>
    {
        if (arguments.Contains(AsksFirst)) new System.Windows.Window { Title = "Which folder?", Width = 300, Height = 200 }.ShowDialog();
        var shell = new AppShell(QuietName) { Width = 700, Height = 400 };
        shell.AddPage("Page", () => new ListPage(new Stack(arguments.Contains(Placed) ? SettingsPage.Place(started) : Words.Section("Page"))));
        if (!arguments.Contains("--no-sign"))
            shell.Sign = new TraySign(QuietName, new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32), () => [new Command("Quit", shell.Quit)]);
        started.Opened += files => { if (files.Any(file => file.EndsWith("quit", StringComparison.Ordinal))) shell.Quit(); };
        void Lead(string words) => File.AppendAllText(Path.Combine(folder, "led"), words + ";");
        started.DestinationAsked += Lead;
        if (started.Destination.Length > 0) Lead($"{started.Destination}, {started.Arguments.Count} argument");
        var soon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        soon.Tick += async (_, _) =>
        {
            soon.Stop();
            if (arguments.Contains("--take-sign")) shell.Sign = null;
            if (arguments.Contains("--quit")) shell.Quit();
            if (!arguments.Contains("--ask")) return;
            using var gone = new CancellationTokenSource();
            var answer = new Question("Git wants to use the key GitHub", "", "Deny", "Allow once").Ask(gone.Token);
            await Task.Delay(1200, CancellationToken.None);
            File.WriteAllText(Path.Combine(folder, "asked"), $"window {shell.IsVisible}, all {System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().Count(window => window.IsVisible)}");
            gone.Cancel();
            await answer;
            shell.Quit();
        };
        soon.Start();
        if (arguments.Contains(Slips)) Slip(shell);
        if (arguments.Contains(TakesWords) || arguments.Contains(Two)) File.WriteAllText(Path.Combine(folder, "gaveway"), Lang.Replaced is { Count: > 0 } words ? string.Join(", ", words) : "none");
        if (arguments.Contains(First)) FirstPage(started, shell, folder);
        if (arguments.Contains(LibrariesFrom)) SayLibraries(shell, folder);
        if (arguments.Contains(OpenedBy)) ReadsFiles(started, shell, folder);
        if (arguments.Contains(Placed)) SayPlace(started, shell, folder, arguments);
        if (arguments.Contains(LooksBeside)) _ = new Refresher(shell, () => File.AppendAllText(Path.Combine(folder, "looked"), shell.IsVisible ? "w" : "b")).WhenDevicesChange();
        return shell;
    });

    /// <summary>This program once more. "dotnet Live.dll" has to be told the file. Live.exe is the program itself and would take that name for a file to open.</summary>
    private static Process Again(params string[] arguments)
    {
        string program = Environment.ProcessPath!;
        bool isHost = Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        return Process.Start(new ProcessStartInfo(program, isHost ? [typeof(LiveChecks).Assembly.Location, .. arguments] : arguments) { UseShellExecute = false })!;
    }

    private static Process Begin(DirectoryInfo folder, params string[] more) => Again([BesideIn + folder.FullName, .. more]);

    /// <summary>The top windows of a program: all of them, or those that a person sees.</summary>
    private static nint[] WindowsOf(Process program, bool visible = true)
    {
        var found = new List<nint>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out int process);
            if (process == program.Id && (!visible || IsWindowVisible(window))) found.Add(window);
            return true;
        }, 0);
        return [.. found];
    }

    /// <summary>Windows knows the place of a sign only while the taskbar has it.</summary>
    private static bool HasSign(Process program) => WindowsOf(program, visible: false).Any(window =>
    {
        var sign = new SignOfWindow { Size = Marshal.SizeOf<SignOfWindow>(), Window = window, Id = 1 };
        return Shell_NotifyIconGetRect(ref sign, out _) == 0;
    });

    private static void Wait(Func<bool> done, string message, int seconds = 25)
    {
        for (var watch = Stopwatch.StartNew(); !done(); Thread.Sleep(50)) Check(watch.Elapsed.TotalSeconds < seconds, message);
    }

    /// <summary>Its window is there when it has written that it started.</summary>
    private static void HasStarted(DirectoryInfo folder) => Wait(() => Logged(folder, "Started"), "The program did not start.");

    private static bool Logged(DirectoryInfo folder, string words) => Written(folder, "log.txt").Contains(words, StringComparison.Ordinal);

    /// <summary>What a program has written until now. It can write while this reads, so neither of them keeps the other from the file.</summary>
    private static string Written(DirectoryInfo folder, string name)
    {
        try
        {
            using var file = new FileStream(Path.Combine(folder.FullName, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var text = new StreamReader(file);
            return text.ReadToEnd();
        }
        catch (FileNotFoundException) { return ""; }
    }

    private static void InAFolder(Action<DirectoryInfo, Func<string[], Process>> work)
    {
        var folder = Directory.CreateTempSubdirectory("jsy-quiet");
        var programs = new List<Process>();
        try
        {
            work(folder, more =>
            {
                programs.Add(Begin(folder, more));
                return programs[^1];
            });
        }
        finally
        {
            foreach (var program in programs)
            {
                if (!program.HasExited) program.Kill();
                program.WaitForExit();
                program.Dispose();
            }
            folder.Delete(true);
        }
    }

    private static void StartsQuietly()
    {
        InAFolder((folder, begin) =>
        {
            var first = begin([AppStart.Quietly]);
            HasStarted(folder);
            Thread.Sleep(500);
            Equal(0, WindowsOf(first).Length, "A quiet start should show no window.");
            Check(HasSign(first), "A quiet start should show its sign.");
            var again = begin([AppStart.Quietly]);
            Check(again.WaitForExit(20_000) && again.ExitCode == 0, "A second quiet start should end.");
            Thread.Sleep(500);
            Equal(0, WindowsOf(first).Length, "A second quiet start should leave the window where it is.");
            var byHand = begin([]);
            Check(byHand.WaitForExit(20_000) && byHand.ExitCode == 0, "A second start should end.");
            Wait(() => WindowsOf(first).Length == 1, "A start by hand should bring the window.");
            PostMessage(WindowsOf(first)[0], 0x10, 0, 0);
            Wait(() => WindowsOf(first).Length == 0, "Closing should hide the window again.");
            Check(!first.HasExited && HasSign(first), "Closing ended the program.");
            begin([Path.Combine(folder.FullName, "quit")]);
            Check(first.WaitForExit(20_000) && first.ExitCode == 0, "Quit did not end the program.");
        });
        InAFolder((folder, begin) =>
        {
            var alone = begin([AppStart.Quietly, "--no-sign"]);
            Wait(() => WindowsOf(alone).Length == 1, "Without a sign the window has to show, because nothing else leads to it.");
        });
        InAFolder((folder, begin) =>
        {
            var opens = begin([AppStart.Quietly, Path.Combine(folder.FullName, "letter.txt")]);
            Wait(() => WindowsOf(opens).Length == 1, "Who opens a file wants to see it, also when the entry of Windows says quietly.");
        });
        InAFolder((folder, begin) =>
        {
            var left = begin([AppStart.Quietly, "--take-sign"]);
            Wait(() => WindowsOf(left).Length == 1, "When the sign goes away the window has to come.");
        });
        InAFolder((folder, begin) =>
        {
            var ends = begin([AppStart.Quietly, "--quit"]);
            int seen = 0;
            Wait(() =>
            {
                if (!ends.HasExited) seen = Math.Max(seen, WindowsOf(ends).Length);
                return ends.HasExited;
            }, "Quit did not end a program that nobody saw.");
            Check(seen == 0 && ends.ExitCode == 0, "The window lit up just to go away.");
        });
        InAFolder((folder, begin) =>
        {
            var asks = begin([AppStart.Quietly, "--ask"]);
            Check(asks.WaitForExit(30_000) && asks.ExitCode == 0, "The program with a question did not end.");
            Equal("window False, all 1", File.ReadAllText(Path.Combine(folder.FullName, "asked")), "Only the question should show.");
        });
    }

    /// <summary>When a person signs in, programs can be faster than the taskbar.</summary>
    private static void SignBeforeTheTaskbar() => InAFolder((folder, begin) =>
    {
        int session = Process.GetCurrentProcess().SessionId;
        Process[] Taskbars() => [.. Process.GetProcessesByName("explorer").Where(one => one.SessionId == session)];
        void Without(Action meanwhile)
        {
            foreach (var one in Taskbars())
            {
                one.Kill();
                one.WaitForExit();
            }
            try { meanwhile(); }
            finally
            {
                // Windows usually starts it again by itself.
                Thread.Sleep(3000);
                if (Taskbars().Length == 0) Process.Start("explorer.exe")?.Dispose();
            }
        }
        Process program = null!;
        Without(() =>
        {
            program = begin([AppStart.Quietly]);
            HasStarted(folder);
        });
        Wait(() => HasSign(program), "The sign is missing after the taskbar came.", 40);
        Equal(0, WindowsOf(program).Length, "The window should still wait.");
        // It can also end while the sign is there. The program no longer looks for a taskbar then, and only the new one says that it is here.
        Without(() => Wait(() => !HasSign(program), "The sign should go with its taskbar."));
        Wait(() => HasSign(program), "The sign is missing after the taskbar came again.", 40);
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct SignOfWindow
    {
        public int Size;
        public nint Window;
        public int Id;
        public Guid Guid;
    }

    [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref SignOfWindow sign, out System.Windows.Int32Rect place);
}
