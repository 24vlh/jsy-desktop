using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>
/// Measures the library against fixed limits. With the path of a built program it measures that program: how long until its window shows,
/// its memory and what it does while nobody uses it.
/// </summary>
internal static class Speed
{
    /// <summary>So much longer than an empty window the library may need, on a computer where that one alone is slow.</summary>
    private const double Share = 500;
    private const int Records = 1000, Turns = 200, Lines = 10000, Runs = 5;
    private static readonly string[] Cases = ["empty", "window", "list", "output", "idle"];

    /// <summary>What is measured, how much is allowed and what it is.</summary>
    private static readonly Dictionary<string, (string Name, double Limit, string Unit)> Limits = new()
    {
        // It has nothing from the library. When it needs longer than usual, the computer is busy, and the other times say little.
        ["empty"] = ("For comparison, an empty window of WPF shows", double.PositiveInfinity, "ms"),
        ["open"] = ("A window with common parts shows", 1000, "ms"),
        // The checks run with the library as it is in the package. A program that is published as in the template has this work behind it.
        ["compiled"] = ("Of this, .NET compiles code", double.PositiveInfinity, "ms"),
        ["list"] = ("A list with 1,000 rows is added", 500, "ms"),
        ["change"] = ("All 1,000 rows change", 100, "ms"),
        ["turn"] = ("A turn of the mouse wheel", 16, "ms"),
        ["slowest"] = ("The slowest turn of 200", 100, "ms"),
        ["part"] = ("The window waits at most while 10,000 lines arrive", 100, "ms"),
        ["lines"] = ("All 10,000 lines are shown", 2000, "ms"),
        ["idle"] = ("Processor time in 3 idle seconds", 50, "ms"),
        ["memory"] = ("Memory of the window with the list", 200, "MB"),
        // Windows looks for viruses in a new file before it starts it. An empty program waits as long, so there is no limit.
        ["first"] = ("First start of the program, with the virus scan of Windows", double.PositiveInfinity, "ms"),
        // From the outside a window is there before anything is drawn in it. The program itself knows when the person sees it, and writes that into its log.
        ["start"] = ("Later starts, with the files in memory, until the window is there", 1000, "ms"),
        ["shown"] = ("The same until its first picture", 1000, "ms"),
        ["program"] = ("Memory of the program", 150, "MB")
    };

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is [var one] && Cases.Contains(one))
        {
            try { return Measure(one); }
            catch (Exception error) { Console.Error.WriteLine($"{one}: {error.GetType().Name}, {error.Message}"); return 1; }
        }
        Console.WriteLine($"JSY Desktop {typeof(Theme).Assembly.GetName().Version!.ToString(3)}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}, drawing level {RenderCapability.Tier >> 16}, middle one of {Runs} runs");
        Console.WriteLine("| | Middle | Best | Slowest | Allowed | |");
        Console.WriteLine("| --- | --- | --- | --- | --- | --- |");
        try
        {
            if (args is [var program]) return Report(Enumerable.Range(0, Runs + 1).SelectMany(run => new[] { Run("empty"), Start(program, run == 0) }));
            // In rounds, so that a short load of the computer does not hit one of them alone.
            return Report(Enumerable.Range(0, Runs).SelectMany(_ => Cases.Select(Run)).ToArray());
        }
        catch (Exception error) { Console.Error.WriteLine($"{error.GetType().Name}, {error.Message}"); return 1; }
    }

    private static int Report(IEnumerable<Dictionary<string, double>> runs)
    {
        int broken = 0;
        var all = runs.SelectMany(run => run).ToLookup(value => value.Key, value => value.Value);
        static double Middle(IEnumerable<double> values) => values.Order().ElementAt(values.Count() / 2);
        double empty = all.Contains("empty") ? Middle(all["empty"]) : 0;
        foreach (var values in all)
        {
            var (name, limit, unit) = Limits[values.Key];
            double middle = Middle(values);
            // One second holds on a quiet computer. On a slow or busy one an empty window takes that long alone, and then only the difference says something about the library.
            if (values.Key is "open" or "start" or "shown") limit = Math.Max(limit, Math.Round(empty + Share));
            if (middle > limit) broken++;
            Console.WriteLine(FormattableString.Invariant($"| {name} | {middle:0.#} {unit} | {values.Min():0.#} {unit} | {values.Max():0.#} {unit} | {(double.IsInfinity(limit) ? "" : $"{limit} {unit}")} | {(middle > limit ? "TOO MUCH" : "")} |"));
        }
        return broken;
    }

    /// <summary>Each measurement has its own process, so none profits from the one before.</summary>
    private static Dictionary<string, double> Run(string what)
    {
        string program = Environment.ProcessPath!;
        // "dotnet Speed.dll" needs the name of the library again.
        string[] words = System.IO.Path.GetFileNameWithoutExtension(program) == "dotnet" ? [Environment.GetCommandLineArgs()[0], what] : [what];
        using var process = Process.Start(new ProcessStartInfo(program, words) { RedirectStandardOutput = true, UseShellExecute = false })!;
        string line = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"The measurement \"{what}\" failed.");
        return line.Split(' ').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => double.Parse(pair[1], CultureInfo.InvariantCulture));
    }

    /// <summary>Start another program, wait until its window answers, leave it alone and close it.</summary>
    private static Dictionary<string, double> Start(string path, bool first)
    {
        double[] before = Shown(path);
        var watch = Stopwatch.StartNew();
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })!;
        try
        {
            while (process.MainWindowHandle == 0)
            {
                if (process.HasExited || watch.Elapsed > TimeSpan.FromSeconds(30)) throw new InvalidOperationException("The program shows no window.");
                Thread.Sleep(5);
                process.Refresh();
            }
            process.WaitForInputIdle();
            double open = watch.Elapsed.TotalMilliseconds;
            Thread.Sleep(3000);
            process.Refresh();
            var used = process.TotalProcessorTime;
            double memory = process.PrivateMemorySize64 / 1048576d;
            Thread.Sleep(3000);
            process.Refresh();
            double idle = (process.TotalProcessorTime - used).TotalMilliseconds;
            double[] all = Shown(path);
            if (all.Length != before.Length + 1) throw new InvalidOperationException("The program did not write into its log when its window showed.");
            return first ? new() { ["first"] = open } : new() { ["start"] = open, ["shown"] = all[^1], ["program"] = memory, ["idle"] = idle };
        }
        finally
        {
            process.CloseMainWindow();
            if (!process.WaitForExit(5000)) process.Kill();
        }
    }

    /// <summary>What the program wrote at each start about its first picture.</summary>
    private static double[] Shown(string path)
    {
        string log = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Data", "log.txt");
        if (!File.Exists(log)) return [];
        using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return [.. Regex.Matches(reader.ReadToEnd(), @"The window shows after (\d+) ms").Select(found => double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture))];
    }

    private static int Measure(string what)
    {
        if (what == "empty") return Empty();
        var app = new Application { Resources = Theme.Resources(), ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Apply(app.Resources, Appearance.Light);
        var window = new Window { Width = 1000, Height = 700, Left = 40, Top = 40, Title = "Speed", Content = Common() };
        window.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
        void Drawn(object? sender, EventArgs e)
        {
            // WPF reports this again for every new content.
            window.ContentRendered -= Drawn;
            using var self = Process.GetCurrentProcess();
            double open = (DateTime.Now - self.StartTime).TotalMilliseconds, compiled = System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds;
            var result = what switch { "list" => List(window, self), "output" => Output(window), "idle" => Idle(window, self), _ => new() { ["open"] = open, ["compiled"] = compiled } };
            Console.WriteLine(string.Join(' ', result.Select(value => value.Key + "=" + value.Value.ToString("0.###", CultureInfo.InvariantCulture))));
            app.Shutdown();
        }
        window.ContentRendered += Drawn;
        window.Show();
        return app.Run();
    }

    private static int Empty()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Width = 1000, Height = 700, Left = 40, Top = 40, Title = "Speed", Content = new TextBlock { Text = "Empty" } };
        window.ContentRendered += (_, _) =>
        {
            using var self = Process.GetCurrentProcess();
            Console.WriteLine(FormattableString.Invariant($"empty={(DateTime.Now - self.StartTime).TotalMilliseconds:0.###}"));
            app.Shutdown();
        };
        window.Show();
        return app.Run();
    }

    /// <summary>Let WPF draw and finish everything that is waiting.</summary>
    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    private static double Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        return watch.Elapsed.TotalMilliseconds;
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }

    private static StackPanel Common()
    {
        var steps = new StepList();
        steps.Add("read", "Read").State = StepState.Complete;
        steps.Add("copy", "Copy").State = StepState.Failed;
        return new StackPanel
        {
            Children =
            {
                new Field("Name", new TextBox { Text = "Words" }, "Help"), new SearchField("Search"), new PasswordBox(), new CheckBox { Content = "Choice" }, new RadioButton { Content = "Choice" },
                new ComboBox { Items = { "One", "Two" }, SelectedIndex = 0 }, new Button { Content = "Button" },
                new Notice { Outcome = Outcome.Warning, Title = "Title", Message = "Words" }, new StateLabel("Ready", State.Active), steps
            }
        };
    }

    private sealed record Row(int Number, int Version);

    private static (RecordList<Row> List, Func<int, Row[]> Rows) Many()
    {
        var list = new RecordList<Row>("Records", row => row.Number.ToString(), row => "Record " + row.Number) { CanTick = true };
        list.AddColumn("Name", _ => new RecordTitle("folder"), (cell, row) => (cell.Title, cell.Detail) = ("Record " + row.Number, "Version " + row.Version)).Width = 2;
        list.AddText("Files", row => (row.Number + row.Version).ToString());
        list.AddColumn("State", _ => new RowState(), (cell, row) => (cell.Label, cell.State) = (row.Version % 2 == 0 ? "Saved" : "Old", row.Version % 2 == 0 ? State.Active : State.Caution));
        list.AddMenu(row => "More for " + row.Number, _ => []);
        return (list, version => [.. Enumerable.Range(0, Records).Select(number => new Row(number, version))]);
    }

    private static Dictionary<string, double> List(Window window, Process self)
    {
        Settle();
        var (list, rows) = Many();
        double open = Time(() =>
        {
            list.SetItems(rows(0));
            window.Content = list;
            window.UpdateLayout();
        });
        Settle();
        var changes = new List<double>();
        for (int version = 1; version <= 9; version++)
        {
            var next = rows(version);
            changes.Add(Time(() =>
            {
                list.SetItems(next);
                window.UpdateLayout();
            }));
            Settle();
        }
        var scroll = Find<ScrollViewer>(list) ?? throw new InvalidOperationException("Nothing scrolls.");
        var turns = new List<double>();
        for (int i = 0; i < Turns; i++)
        {
            double offset = scroll.VerticalOffset;
            turns.Add(Time(() =>
            {
                scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = UIElement.MouseWheelEvent });
                window.UpdateLayout();
            }));
            if (scroll.VerticalOffset <= offset) throw new InvalidOperationException("The end came too early.");
            Settle();
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        self.Refresh();
        return new() { ["list"] = open, ["change"] = changes.Order().ElementAt(changes.Count / 2), ["turn"] = turns.Average(), ["slowest"] = turns.Max(), ["memory"] = self.PrivateMemorySize64 / 1048576d };
    }

    private static Dictionary<string, double> Output(Window window)
    {
        var output = new OutputText();
        window.Content = output;
        Settle();
        for (int i = 0; i < 100; i++) output.AddLine("Before");
        Settle();
        // A timer above the output in rank shows how long the window could not answer.
        double longest = 0;
        var gap = Stopwatch.StartNew();
        var pulse = new DispatcherTimer(TimeSpan.FromMilliseconds(1), DispatcherPriority.Input, (_, _) =>
        {
            longest = Math.Max(longest, gap.Elapsed.TotalMilliseconds);
            gap.Restart();
        }, Dispatcher.CurrentDispatcher);
        double all = Time(() =>
        {
            for (int i = 0; i < Lines; i++) output.AddLine($"{i:00000}  copied  /data/projects/drawing-{i:00000}.svg");
            Settle();
        });
        longest = Math.Max(longest, gap.Elapsed.TotalMilliseconds);
        pulse.Stop();
        if (output.LineCount < Lines) throw new InvalidOperationException("Lines are missing.");
        return new() { ["part"] = longest, ["lines"] = all };
    }

    private static Dictionary<string, double> Idle(Window window, Process self)
    {
        var (list, rows) = Many();
        list.SetItems(rows(0));
        window.Content = list;
        TimeSpan Wait(double seconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromSeconds(seconds), DispatcherPriority.Normal, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            timer.Stop();
            self.Refresh();
            return self.TotalProcessorTime;
        }
        var before = Wait(3);
        return new() { ["idle"] = (Wait(3) - before).TotalMilliseconds };
    }
}
