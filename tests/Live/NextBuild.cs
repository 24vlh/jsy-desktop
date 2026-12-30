using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>Where lines may end, what a check hears and presses, and what the frame of a window does.</summary>
internal static partial class LiveChecks
{
    /// <summary>The first words of every line after the first, and the last sign that shows before each.</summary>
    private static List<(char Before, string Begins)> LineStarts(TextBlock text)
    {
        static string Seen(string part) => part.Replace("\ufeff", "").Replace("\u200b", "");
        var all = new List<(char, string)>();
        for (var at = text.ContentStart.GetLineStartPosition(1, out int moved); at is not null && moved == 1; at = at.GetLineStartPosition(1, out moved))
        {
            string before = Seen(new TextRange(text.ContentStart, at).Text), after = Seen(new TextRange(at, text.ContentEnd).Text);
            if (before.Length > 0 && after.Length > 0) all.Add((before[^1], after));
        }
        return all;
    }

    private static void PathsInText()
    {
        const string words = @"Sign in there with the account that you use in D:\Code\studio\Client, or take \\server\share\Drafts for it.";
        var held = Words.Body(words);
        var usual = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, FontSize = 16, FontFamily = Words.Font };
        var goes = new ConfirmPanel("Remove Work for good?", "Remove the key", "No backup has it.").Goes(@"Your way to web-1 and GitHub in D:\Code\Client with this key");
        var host = new StackPanel { Children = { held, usual }, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(new ScrollViewer { Content = host }, 900, 620);
        int wrong = 0, inPath = 0;
        for (int width = 150; width <= 620; width += 10)
        {
            host.Width = width;
            window.Render();
            wrong += LineStarts(usual).Count(line => line.Begins.StartsWith('\\') && line.Before != '\\' && line.Before != ' ');
            foreach (var (before, begins) in LineStarts(held))
            {
                Check(!begins.StartsWith('\\') || before == ' ', $"At {width} a line begins with \"{begins}\" after \"{before}\".");
                if (before == '\\') inPath++;
                else Check(before == ' ' || before == '-', $"At {width} a word is parted before \"{begins}\".");
            }
        }
        Check(wrong > 0, "The text of WPF should part a path before its slash. Without that this check proves nothing.");
        Check(inPath > 0, "A path should be able to go on after its slash.");
        double one = Width(held), other = Width(usual);
        Check(Math.Abs(one - other) < .6, $"The signs for the lines take room: {one:0.00} and {other:0.00}.");
        // The other block says the same, so it would be found in its place.
        host.Children.Remove(usual);
        window.Render();
        Equal("Text", window.Find(words)?.Type, "A screen reader should get the words as they are.");

        host.Children.Clear();
        host.Children.Add(goes);
        for (int width = 260; width <= 460; width += 10)
        {
            host.Width = width;
            window.Render();
            foreach (var line in Parts<TextBlock>(goes).Where(text => text.IsVisible && text.Text.Contains('\\')).SelectMany(LineStarts))
                Check(!line.Begins.StartsWith('\\'), $"At {width} a line of what goes begins with \"{line.Begins}\".");
        }

        static double Width(TextBlock text)
        {
            text.TextWrapping = TextWrapping.NoWrap;
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = text.DesiredSize.Width;
            text.TextWrapping = TextWrapping.Wrap;
            return width;
        }
    }

    private static void TypedLines()
    {
        const string line = @"printf '[boot]\nsystemd=true\n' | sudo tee -a /etc/wsl.conf";
        var steps = new Instructions().Add("Open Debian and type this line", copy: line, what: "Line");
        var host = new Border { Child = steps, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(host, 900, 500);
        string[] words = line.Split(' ');
        var typed = Parts<TextBlock>(steps).Single(text => text.FontFamily.Source.StartsWith("Consolas", StringComparison.Ordinal));
        int several = 0;
        for (int width = 340; width <= 760; width += 12)
        {
            host.Width = width;
            window.Render();
            string[] lines = typed.Text.Split('\n');
            if (lines.Length > 1) several++;
            Equal(line, string.Join(' ', lines), $"At {width} a word is parted or lost.");
            Check(lines.All(part => part.Split(' ').All(words.Contains)), $"At {width} the lines are {string.Join(" | ", lines)}.");
        }
        Check(several > 3, "The line should need several lines in a narrow place.");
        Check(window.Find(line) is not null, "A screen reader should get the line as it is.");
    }

    private static void DaysAndMonths()
    {
        var day = new DateTime(DateTime.Today.Year - 2, 11, 14, 9, 5, 0);
        foreach (string language in (string[])["en", "ro"])
        {
            Lang.Use(language);
            try
            {
                foreach (string said in (string[])[Lang.Date(day), Lang.When(day), Lang.When(new DateTime(DateTime.Today.Year, DateTime.Today.Month > 6 ? 2 : 11, 14, 9, 5, 0))])
                    Check(said.StartsWith("14\u00a0", StringComparison.Ordinal), $"The day and its month can part in \"{said}\".");
            }
            finally { Lang.Use("en"); }
        }
        var text = Words.Body($"You need the paper with code number 2, from {Lang.Date(day)}.");
        var host = new Border { Child = text, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(host);
        for (int width = 120; width <= 420; width += 6)
        {
            host.Width = width;
            window.Render();
            Check(!LineStarts(text).Any(line => line.Begins.StartsWith("Nov", StringComparison.Ordinal)), $"At {width} a line begins with the month.");
        }
        Check(window.Find($"You need the paper with code number 2, from 14 Nov {day.Year}.") is not null, "A check should find a date that it writes with ordinary spaces.");
    }

    /// <summary>An announcement says what the element said in that moment. What it says later is another one.</summary>
    private static void HeardInItsMoment()
    {
        var label = new Button { Content = "Copying" };
        using var window = new Fixture(label);
        var peer = UIElementAutomationPeer.CreatePeerForElement(label);
        foreach (int time in Enumerable.Range(1, 5))
        {
            AutomationProperties.SetName(label, $"Copying {time}");
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            AutomationProperties.SetName(label, $"Done {time}");
            Equal($"Copying {time}", string.Join('|', window.Heard()), "The announcement has the words that came after it.");
        }
    }

    /// <summary>Every announcement arrives several times, and on a busy PC one of them late. The count decides whether a check trusts what was read, so it is checked with arrivals that a busy PC would give.</summary>
    private static void LateCopies()
    {
        var count = typeof(Fixture).GetMethod("Said", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Func<string[], int, string[]>>();
        foreach (var (what, copies, arrived, expected) in ((string, int, string, string)[])
        [
            ("One announcement", 2, "A A", "A"), ("One that arrives once", 1, "A B A", "A B A"), ("The same twice", 2, "A A A A", "A A"), ("Two at the same time", 2, "A B A B", "A B"),
            ("A copy that was read late", 2, "A B", "A"), ("A late copy before the next one", 2, "A B C C", "A C"), ("A late copy with the words of the next one", 2, "A B B B", "A B"), ("Three copies, two of them late", 3, "A B C", "A")
        ])
            Equal(expected, string.Join(' ', count(arrived.Split(' '), copies)), $"{what} is counted wrong.");
        Throws<InvalidOperationException>(() => count(["A", "A", "B"], 2), "An announcement of which a copy is missing should stop the check.");

        // A window speaks while the test asks what has arrived. The two copies of that belong into one answer, and what comes after the answer into the next one.
        var take = typeof(Fixture).GetMethod("Taken", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Func<ConcurrentQueue<string>, Action, string[]>>();
        string mark = (string)typeof(Fixture).GetField("Mark", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()! + 1;
        foreach (var (what, arrives, expected) in ((string, string[], string)[])
        [
            ("Silence", ["M M"], ""), ("What was said before", ["A A M M"], "A A"), ("What was said before, in turns", ["A M A M", "M M"], "A A"),
            ("A word whose second copy comes later", ["A A M M B", "B M M"], "A A B B"), ("A word between the two of the test", ["M B M", "B M M"], "B B"), ("One word after the other", ["M M A", "A M M B", "B M M"], "A A B B")
        ])
        {
            var heard = new ConcurrentQueue<string>();
            int asked = 0;
            string said = string.Join(' ', take(heard, () => { foreach (string word in arrives[asked++].Split(' ')) heard.Enqueue(word == "M" ? mark : word); }));
            Equal((expected, arrives.Length, 0), (said, asked, heard.Count), $"{what} is taken wrong.");
        }
    }

    /// <summary>An application can announce something while the test is still finding out how to listen. That belongs to its start, and the test counts only its own.</summary>
    private static void WindowSpeaksAtItsStart()
    {
        var label = new Button { Content = "Loading" };
        var peer = UIElementAutomationPeer.CreatePeerForElement(label);
        int said = 0;
        var often = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(170) };
        often.Tick += (_, _) =>
        {
            AutomationProperties.SetName(label, $"Loading {++said}");
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        };
        often.Start();
        try
        {
            using var window = new Fixture(label);
            often.Stop();
            Check(said > 3, "The window was silent, so this check proves nothing.");
            window.Heard();
            Check(AutomationProperties.GetName(window.Window).Length == 0 && AutomationProperties.GetName(window.Before).Length == 0, "The test left its own words behind.");
            AutomationProperties.SetName(label, "Loaded");
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            Equal("Loaded", string.Join('|', window.Heard()), "After the start only the new announcement should count, and once.");
        }
        finally { often.Stop(); }
    }

    /// <summary>A window can close while something in it speaks. UI Automation then calls the test on a thread of its own and without the part, and an error there ends the whole program. A window can miss that moment, so several try.</summary>
    private static void WindowClosesAsItSpeaks()
    {
        int SpeakAndClose()
        {
            var label = new Button { Content = "Copying" };
            using var window = new Fixture(label);
            var peer = UIElementAutomationPeer.CreatePeerForElement(label);
            for (int time = 0; time < 5; time++) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            window.Window.Close();
            window.Wait(TimeSpan.FromMilliseconds(500));
            return 0;
        }
        for (int windows = 1; windows <= 20; windows++)
            if (Heard(SpeakAndClose).Said.Contains("a part that was gone", StringComparison.Ordinal)) return;
        Check(false, "No window closed in the moment in which it spoke, so this check proves nothing.");
    }

    /// <summary>The signs for the lines stay out of what a screen reader says, and a cleared search leaves no mark behind.</summary>
    private static void PathsInTheLog()
    {
        const string line = @"Read D:\Code\studio\Client";
        var log = new LogView { Height = 200 };
        using var window = new Fixture(new StackPanel { Children = { log } });
        log.AddLine(line);
        (bool Marked, string Name) After(string sought)
        {
            log.Sought = sought;
            window.Wait(TimeSpan.FromMilliseconds(300));
            window.Render();
            var row = Parts<TextBlock>(Parts<ListBox>(log).Single()).Single(text => text.IsVisible && new TextRange(text.ContentStart, text.ContentEnd).Text.Contains("studio"));
            return (row.Inlines.Any(part => part.TextDecorations is { Count: > 0 }), UIElementAutomationPeer.CreatePeerForElement(row).GetName());
        }
        foreach (var (sought, marked) in ((string, bool)[])[("", false), ("Client", true), ("", false), ("Read", true), ("", false)])
            Equal((marked, line), After(sought), $"After a search for \"{sought}\" the line is wrong.");
    }

    /// <summary>After Tab the arrow keys and a tour with the keyboard open no panel. A press on a row does, whatever was used before.</summary>
    private static void RowsArePressed()
    {
        var shell = new AppShell("Test") { Width = 1000, Height = 640 };
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(6));
        var details = new SidePanel { Title = "Details", Body = new TextBox() };
        var form = new SidePanel { Title = "New folder", Body = new TextBox() };
        int shown = 0;
        list.Chosen += _ => { if (shell.Show(details)) shown++; };
        shell.AddPage("Folders", () => new ListPage(list));
        using var window = Show(shell);
        // On the way to a picture the pointer waits outside the window, where a press by message alone would be lost.
        Fixture.Elsewhere();
        window.Wait(TimeSpan.FromMilliseconds(100));
        window.Press(Key.Tab);
        window.Press(Key.Tab);
        window.Steps.Row(2);
        Check(shell.Panel == details && list.ChosenId == "f2" && list.Ticked.Count == 0, $"After Tab the row {list.ChosenId} is chosen and {shell.Panel?.Title ?? "nothing"} is open.");
        // The real press of a person who comes from another program.
        Fixture.Elsewhere();
        window.Wait(TimeSpan.FromMilliseconds(100));
        window.Click(Parts<ListBoxItem>(shell).ElementAt(4));
        Equal("f4", list.ChosenId, "The first press with the pointer from outside the window should choose its row.");
        Fixture.Elsewhere();
        shell.ClosePanel();
        window.Press(Key.Tab);
        window.Steps.Row(4);
        Check(shell.Panel == details && shown >= 3, "A press on the chosen row should open its panel again.");
        Check(Mouse.Captured is null && !Parts<ListBoxItem>(shell).Any(row => row.IsMouseOver), "The step leaves the pointer in the list.");
        bool stays = true;
        form.Closing += (_, e) => e.Cancel = stays;
        shell.Open(form);
        Throws<InvalidOperationException>(() => window.Steps.Row(1), "A step whose panel stays closed should fail.");
        stays = false;
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);

    /// <summary>The header takes the place of the title bar. At the edges Windows still sizes the window, and a new title brings no second bar.</summary>
    private static void EdgesOfTheWindow()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        nint handle = new WindowInteropHelper(shell).Handle;
        int At(double x, double y)
        {
            var spot = shell.PointToScreen(new Point(x, y));
            return (int)SendMessageW(handle, 0x84, 0, (int)spot.Y << 16 | (int)spot.X & 0xFFFF);
        }
        double right = shell.ActualWidth - 2, end = shell.ActualHeight - 2, middle = shell.ActualHeight / 2;
        Equal("13 12 | 10 1 11 | 16 15 17", $"{At(2, 2)} {At(400, 2)} | {At(2, middle)} {At(400, middle)} {At(right, middle)} | {At(2, end)} {At(400, end)} {At(right, end)}", "The edges do not size the window.");
        var before = shell.PointToScreen(default);
        var content = ((FrameworkElement)shell.Content).PointToScreen(default);
        shell.Title = "Another title";
        window.Wait(TimeSpan.FromMilliseconds(200));
        Check(IsWindowVisible(handle) && shell.PointToScreen(default) == before && ((FrameworkElement)shell.Content).PointToScreen(default) == content, "A new title moves the content.");
        shell.ResizeMode = ResizeMode.CanMinimize;
        Equal(1, At(2, middle), "A window with a fixed size can be sized.");
        shell.ResizeMode = ResizeMode.CanResize;
        shell.WindowState = WindowState.Maximized;
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal(1, At(12, middle), "A window over the whole screen can be sized.");
        shell.WindowState = WindowState.Normal;
        window.Wait(TimeSpan.FromMilliseconds(400));
        Check(shell.PointToScreen(default) == before && Math.Abs(shell.ActualWidth - 2 - right) < 1, "The window does not come back to its place and size.");
    }

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmFrame(nint window, int attribute, out Int32Rect frame, int size);

    /// <summary>In contrast colours the edge of a question has the colour of the words. In every other look Windows draws its usual one.</summary>
    private static void EdgeInContrast()
    {
        using var window = new Fixture(new TextBox());
        Theme.Apply(app.Resources, Appearance.Contrast);
        using var gone = new CancellationTokenSource();
        var answer = new Question("A program wants to use the key Home", "Allow it only if you are connecting right now.", "Allow once", "Deny").Ask(gone.Token);
        var question = Asked(window);
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsy-edge.png");
        try
        {
            Equal(((SolidColorBrush)Colour("text")).Color, ((SolidColorBrush)WindowFrame.GetEdge(question)!).Color, "The edge has another colour than the words.");
            byte light = Edge(), dark;
            Theme.Apply(app.Resources, Appearance.Light);
            window.Render();
            Equal((byte)0, ((SolidColorBrush)WindowFrame.GetEdge(question)!).Color.A, "In the light look the edge is not the one of Windows.");
            dark = Edge();
            // Windows 10 has no colour for the edge and refuses it, which does no harm.
            if (Environment.OSVersion.Version.Build >= 22000) Check(light > 200 && dark < 200, $"The brightness of the edge is {light} in contrast and {dark} in light.");
        }
        finally
        {
            gone.Cancel();
            window.Until(() => answer.IsCompleted && !question.IsVisible, "The question stays although nobody needs its answer.");
            System.IO.File.Delete(file);
            Theme.Apply(app.Resources, Appearance.Light);
        }

        // The brightest sign on the thin line at the left, at half the height. Inside it is black or white, outside there is the ground of the picture.
        byte Edge()
        {
            window.Wait(TimeSpan.FromMilliseconds(300));
            Jsy.Desktop.Testing.Pictures.Save(question, file);
            using var picture = System.IO.File.OpenRead(file);
            var frame = new FormatConvertedBitmap(BitmapFrame.Create(picture, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
            Check(DwmFrame(new WindowInteropHelper(question).Handle, 9, out var place, 16) == 0, "Windows does not say where its frame is.");
            // The picture begins 20 pixels beside the frame that shows, or beside the content when that is further out.
            int left = place.X - Math.Min(place.X, (int)question.PointToScreen(default).X) + 20;
            var row = new byte[left + 4];
            frame.CopyPixels(new Int32Rect(0, frame.PixelHeight / 2, row.Length, 1), row, row.Length, 0);
            Console.WriteLine($"        Beside the edge: {string.Join(' ', row[(left - 4)..])}");
            return row[left];
        }
    }
}
