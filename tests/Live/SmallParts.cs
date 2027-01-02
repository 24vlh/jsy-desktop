using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;
using Jsy.Desktop.Testing;
using Microsoft.Win32;

/// <summary>What applications did by hand before: open something outside, start with Windows, keys in fields, copying in a command.</summary>
internal static partial class LiveChecks
{
    private static string Refusal(Func<Task> work)
    {
        try { work().GetAwaiter().GetResult(); }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return error.GetType().Name; }
        return "none";
    }

    private static void OpensOutside()
    {
        var folder = Directory.CreateTempSubdirectory("jsy, outside & more");
        using var opened = new OpenedOutside();
        try
        {
            string letter = Path.Combine(folder.FullName, "letter, second.txt"), program = Path.Combine(folder.FullName, "tool.exe"), script = Path.Combine(folder.FullName, "invoice.pdf.js");
            foreach (string file in (string[])[letter, program, script]) File.WriteAllText(file, "");
            Jsy.Desktop.Outside.Folder(folder.FullName).Wait();
            Jsy.Desktop.Outside.Mark(letter).Wait();
            Jsy.Desktop.Outside.Document(letter).Wait();
            Jsy.Desktop.Outside.Web("https://example.com/a?b=1").Wait();
            Jsy.Desktop.Outside.Mail("help@example.com", "Key & lock", "First line\r\nSecond").Wait();
            Jsy.Desktop.Outside.WindowsPage("ms-settings:powersleep").Wait();
            Jsy.Desktop.Outside.Program(program, "a b", "c").Wait();
            Jsy.Desktop.Outside.Terminal(program, "-i", @"C:\My keys\", "me@host").Wait();
            string[] wanted =
            [
                folder.FullName + @"\", $"""{Environment.GetFolderPath(Environment.SpecialFolder.Windows)}\explorer.exe /select,"{letter}" """.Trim(), letter, "https://example.com/a?b=1",
                "mailto:help@example.com?subject=Key%20%26%20lock&body=First%20line%0D%0ASecond", "ms-settings:powersleep", program + " a b c",
                $"""{Environment.SystemDirectory}\cmd.exe /d /k ""{program}" "-i" "C:\My keys\\" "me@host"" """.Trim()
            ];
            Equal(string.Join('\n', wanted), string.Join('\n', opened.All), "Windows would get something else.");

            string[] refused =
            [
                Refusal(() => Jsy.Desktop.Outside.Folder(folder.FullName + "x")), Refusal(() => Jsy.Desktop.Outside.Mark(letter + "x")), Refusal(() => Jsy.Desktop.Outside.Document(program)), Refusal(() => Jsy.Desktop.Outside.Document(script)),
                Refusal(() => Jsy.Desktop.Outside.Web("http://example.com")), Refusal(() => Jsy.Desktop.Outside.Web("file:///C:/Windows/notepad.exe")), Refusal(() => Jsy.Desktop.Outside.Mail("a@b.c,d@e.f")), Refusal(() => Jsy.Desktop.Outside.Mail(text: new string('x', 3000))),
                Refusal(() => Jsy.Desktop.Outside.WindowsPage("https://example.com")), Refusal(() => Jsy.Desktop.Outside.Program("notepad.exe")), Refusal(() => Jsy.Desktop.Outside.Terminal(program, "a\" & calc & \"")), Refusal(() => Jsy.Desktop.Outside.Terminal(program, "%PATH%"))
            ];
            Check(!refused.Contains("none") && opened.Starts.Count == wanted.Length, "Something should have been refused: " + string.Join(", ", refused));

            // In a window the person reads why.
            var open = new Command("Open folder", () => Jsy.Desktop.Outside.Folder(@"D:\not there"));
            var (shell, _) = TestShell();
            using var window = Show(shell);
            _ = open.Run(shell);
            window.Until(() => Parts<Notice>(shell).Any(notice => notice.IsVisible && notice.Message == @"The folder D:\not there isn't there."), "The person does not learn why the folder did not open.");
        }
        finally { folder.Delete(true); }
    }

    /// <summary>A line of a panel or page that is pressed for its work, as a button is.</summary>
    private static void LinesThatDoSomething()
    {
        var (shell, _) = TestShell();
        TaskCompletionSource? wait = null;
        int runs = 0;
        var command = new Command("Look for it", () =>
        {
            runs++;
            return (wait = new()).Task;
        }, "search");
        var line = new LineButton(command, "On every disk");
        shell.Page!.Notices.Clear();
        shell.Open(new SidePanel { Title = "Ways", Body = new Stack(line) });
        using var window = Show(shell);
        window.Render();
        Check(line is { Title: "Look for it", Glyph: "search", Detail: "On every disk" } && AutomationProperties.GetHelpText(line) == "On every disk", "The line does not say what its command does.");
        var arrow = Parts<Symbol>(line).Last();
        var place = (Left(arrow, line), Top(arrow, line), line.ActualHeight);
        window.Click(line);
        window.Render();
        Equal(1, runs, "The press did not reach the command.");
        Check(command.IsBusy && !arrow.IsVisible && AutomationProperties.GetItemStatus(line).Length > 0, $"While it works, a ring should turn in place of the arrow: busy {command.IsBusy}, arrow {arrow.IsVisible}, a screen reader hears \"{AutomationProperties.GetItemStatus(line)}\".");
        window.Click(line);
        Equal(1, runs, "A second press should do nothing while it works.");
        wait!.SetException(new InvalidOperationException("The disk is gone."));
        window.Until(() => Parts<Notice>(shell.Panel!).Any(notice => notice.IsVisible && notice.Message == "The disk is gone."), "The panel does not say what went wrong.");
        window.Render();
        Check(!command.IsBusy && AutomationProperties.GetItemStatus(line) == "" && (Left(arrow, line), Top(arrow, line), line.ActualHeight) == place, "The arrow did not come back to its place.");

        line.Focus();
        command.Off = "No disk is connected.";
        window.Render();
        Check(shell.Panel is { IsKeyboardFocusWithin: true }, "The line turned off, and the keyboard fell out of the panel.");
        Check(!line.IsEnabled && line.Detail == "On every disk" && Parts<TextBlock>(line).Any(text => text.IsVisible && text.Text == "No disk is connected.") && AutomationProperties.GetHelpText(line) == "No disk is connected.", "The line does not say why it is off.");
        line.Detail = "On two disks";
        Check(AutomationProperties.GetHelpText(line) == "No disk is connected.", "Other words should wait until the command is on again.");
        (command.Off, command.Words) = (null, "Look again");
        window.Render();
        Check(line is { IsEnabled: true, Title: "Look again" } && AutomationProperties.GetHelpText(line) == "On two disks", "The line does not follow its command.");
        command.IsHidden = true;
        Check(!line.IsVisible, "A hidden command should take its line away.");
    }

    /// <summary>The real terminal, started without its window: does the line arrive as it was meant?</summary>
    private static void TerminalReadsItsLine()
    {
        var folder = Directory.CreateTempSubdirectory("jsy terminal & (x86)");
        using var opened = new OpenedOutside();
        try
        {
            string tool = Path.Combine(folder.FullName, "print it.cmd");
            // It says each word with its quotation marks. Without them its own "echo" would read the & as the end of a command.
            File.WriteAllText(tool, "@echo off\r\n:next\r\nif \"%~1\"==\"\" exit /b\r\necho %1\r\nshift\r\ngoto next\r\n");
            Jsy.Desktop.Outside.Terminal(tool, "-p", "two words", "a&b", "x^y").Wait();
            var asked = opened.Starts.Single();
            using var program = Process.Start(new ProcessStartInfo(asked.FileName, asked.Arguments.Replace("/k", "/c")) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!;
            string said = program.StandardOutput.ReadToEnd();
            Check(program.WaitForExit(10_000), "The terminal did not end.");
            Equal("\"-p\"|\"two words\"|\"a&b\"|\"x^y\"", string.Join('|', said.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)), "The program got other words.");
        }
        finally { folder.Delete(true); }
    }

    private static void StartsTogetherWithWindows()
    {
        const string name = "JSY test of the start", run = @"Software\Microsoft\Windows\CurrentVersion\Run", approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        static object? Value(string place)
        {
            using var key = Registry.CurrentUser.OpenSubKey(place);
            return key?.GetValue(name);
        }
        const string program = @"C:\Windows\explorer.exe";
        var entry = new StartWithWindows(name) { Program = program };
        try
        {
            Equal(StartWithWindowsState.Off, entry.State, "Nothing should be there before somebody asks for it.");
            var line = SettingsPage.StartsWithWindows(entry, "It waits beside the clock.");
            using var window = new Fixture(line);
            window.Toggle("Start with Windows");
            window.Render();
            Check(entry.State == StartWithWindowsState.On && Equals(Value(run), $"\"{program}\" --quietly"), $"The entry is wrong: {Value(run)}");
            var moved = new StartWithWindows(name) { Program = @"C:\Windows\notepad.exe" };
            Check(moved.State == StartWithWindowsState.Elsewhere && moved.Leads == program, "After a move the entry leads elsewhere.");
            // The Task Manager turns it off like this.
            using (var key = Registry.CurrentUser.CreateSubKey(approved)) key.SetValue(name, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            Equal(StartWithWindowsState.Refused, entry.State, "Windows would not start it.");
            // The line is still open and shows On, so the person means Off.
            window.Toggle("Start with Windows");
            window.Render();
            Check(entry.State == StartWithWindowsState.Refused && Parts<CheckBox>(line).Single().IsChecked == false, $"The person wanted it off, and now it is {entry.State}.");
            var again = SettingsPage.StartsWithWindows(entry, "It waits beside the clock.");
            using var second = new Fixture(again);
            Check(Parts<CheckBox>(again).Single().IsChecked == false && again.Detail.StartsWith("It was turned off in Windows.", StringComparison.Ordinal), "The setting should show what counts in Windows.");
            second.Toggle("Start with Windows");
            second.Render();
            Check(entry.State == StartWithWindowsState.On && Value(approved) is null, "Turned on here, it should start again.");
            second.Toggle("Start with Windows");
            second.Render();
            Check(entry.State == StartWithWindowsState.Off && Value(run) is null && Value(approved) is null, "Something of it stayed behind.");
            // Whoever comes back to the first window reads what counts now.
            entry.TurnOn();
            window.Window.Activate();
            window.Until(() => Parts<CheckBox>(line).Single().IsChecked == true, "The line shows what counted before the person went away.");
        }
        finally { entry.TurnOff(); }
    }

    private static void KeysInFields()
    {
        List<string> done = [];
        var search = new SearchField("Find");
        var several = new TextBox { AcceptsReturn = true };
        var note = new Field("_Note", several);
        bool only = true;
        Jsy.Desktop.Fields.OnEnter(search, () => { if (only) done.Add("open"); return only; });
        Jsy.Desktop.Fields.OnEnter(several, () => { done.Add("never"); return true; });
        var panel = new SidePanel { Title = "Find", Body = new Stack(search, note) };
        panel.SetCommands(new Command("Go on", () => done.Add("main")));
        var (shell, _) = TestShell();
        shell.Open(panel);
        using var window = Show(shell);
        Jsy.Desktop.Fields.Focus(search, "photos");
        window.Render();
        Check(search.IsKeyboardFocused && search is { Text: "photos", SelectedText: "photos" }, "The text should be there, ready to be replaced.");
        window.Press(Key.Enter);
        Equal("open", string.Join(',', done), "Enter in the field comes before the button.");
        only = false;
        window.Press(Key.Enter);
        window.Render();
        Equal("open,main", string.Join(',', done), "When the field has nothing to do, the panel has Enter.");
        double low = several.ActualHeight;
        several.Focus();
        for (int i = 0; i < 4; i++) window.Press(Key.Enter);
        window.Render();
        Check(done.Count == 2 && several.LineCount == 5 && several.ActualHeight > low && Top(several, shell) >= Top(note, shell), "A field with several lines should keep Enter and grow.");
        for (int i = 0; i < 20; i++) window.Press(Key.Enter);
        window.Render();
        Check(several.ActualHeight < 400 && Parts<ScrollViewer>(several).First().ScrollableHeight > 0, "It should stop growing and scroll.");

        // Before it is on the screen.
        var late = new TextBox();
        Jsy.Desktop.Fields.Focus(late);
        using var second = new Fixture(new Stack(new TextBox(), late));
        second.Render();
        Check(late.IsKeyboardFocused, "A field that comes later should get the keyboard then.");

        // The page is there, and the field on it shows only later.
        var hidden = new TextBox();
        var around = new Border { Child = hidden, Visibility = Visibility.Collapsed };
        using (var small = new Fixture(new Stack(new TextBox(), around)))
        {
            Jsy.Desktop.Fields.Focus(hidden, "photos");
            small.Render();
            around.Visibility = Visibility.Visible;
            small.Render();
            Check(hidden.IsKeyboardFocused && hidden.SelectedText == "photos", "A field that was hidden should get the keyboard when it shows.");
        }

        // An application can want fewer lines than the usual three.
        TextBox[] few = [.. new[] { 1, 2 }.Select(lines => new TextBox { AcceptsReturn = true, MaxLines = lines, Text = "One\r\nTwo\r\nThree\r\nFour" })];
        using (var small = new Fixture(new Stack(few)))
            Check(few[0].ActualHeight > 0 && few[1].ActualHeight > few[0].ActualHeight + 8, $"A field for one line is {few[0].ActualHeight:0} high and one for two lines {few[1].ActualHeight:0}.");

        var answer = new TextBlock { Text = "The answer", Height = 300 };
        var above = new Border { Height = 900 };
        var page = new ScrollViewer { Content = new Stack(above, answer, new Border { Height = 900 }) };
        using var third = new Fixture(page);
        third.Before.Focus();
        Jsy.Desktop.Fields.BringIntoView(answer);
        third.Until(() => page.VerticalOffset > 0, "The answer stays out of view.");
        third.Wait(TimeSpan.FromMilliseconds(400));
        Check(Top(answer, page) >= 0 && Bottom(answer, page) <= page.ViewportHeight + 1 && third.Before.IsKeyboardFocused, "The whole answer should show, and the keyboard should stay.");

        // A second warning comes above it.
        above.Height += 96;
        third.Wait(TimeSpan.FromMilliseconds(400));
        Check(Top(answer, page) >= 0 && Bottom(answer, page) <= page.ViewportHeight + 1, $"Something above the answer grew, and it stands from {Top(answer, page):0} to {Bottom(answer, page):0} of {page.ViewportHeight:0}.");

        // The person went elsewhere. Nothing brings them back.
        page.ScrollToTop();
        third.Render();
        above.Height += 96;
        third.Wait(TimeSpan.FromMilliseconds(400));
        Equal(0d, page.VerticalOffset, "The person scrolled away, so what grows should not move the page.");
    }

    private static void CommandsSayWhatHappened()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var copy = new Command("Copy the address", () => Command.Copy("ssh me@host", "The address is copied."));
        var tell = new Command("Check it", async () =>
        {
            await Task.Delay(50);
            Command.Tell(Outcome.Warning, "It is older than a year.", title: "Look again");
        });
        Notice[] Shown(DependencyObject where) => [.. Parts<Notice>(where).Where(notice => notice.IsVisible)];
        _ = copy.Run(shell);
        window.Render();
        Check(Clipboard.GetText() == "ssh me@host" && Shown(shell) is [{ Message: "The address is copied.", Outcome: Outcome.Verified }], "The person does not learn that it was copied.");
        _ = copy.Run(shell);
        window.Render();
        Equal(1, Shown(shell).Length, "The same news twice should show once.");
        shell.ClosePanel();
        var panel = new SidePanel { Title = "Server", Body = new Stack(tell.Button()) };
        shell.Open(panel);
        window.Render();
        window.Invoke("Check it");
        window.Until(() => Shown(panel).Any(notice => notice is { Message: "It is older than a year.", Title: "Look again" }), "News of a panel should be in the panel.");

        // Another program keeps the clipboard.
        using var busy = new CancellationTokenSource();
        var holder = new Thread(() =>
        {
            for (int i = 0; i < 100 && !OpenClipboard(0); i++) Thread.Sleep(20);
            busy.Token.WaitHandle.WaitOne();
            CloseClipboard();
        });
        holder.Start();
        try
        {
            Thread.Sleep(300);
            _ = copy.Run(shell);
            window.Until(() => Shown(shell).Any(notice => notice.Outcome == Outcome.Failure), "A copy that did not work should say so.");
        }
        finally
        {
            busy.Cancel();
            holder.Join();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool OpenClipboard(nint window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool CloseClipboard();

    private static void ExplanationsChange()
    {
        var button = new Button { Content = "Copy" };
        using var window = new Fixture(new Stack(button));
        ContextHelp.Set(button, "First");
        var bubble = button.ToolTip as ToolTip;
        ContextHelp.Set(button, "Second");
        Check(bubble is not null && button.ToolTip == bubble && Parts<TextBlock>(bubble).Append(bubble.Content as TextBlock).Any(text => text?.Text == "Second") && AutomationProperties.GetHelpText(button) == "Second", "Other words should reach the open explanation.");
        ContextHelp.Set(button, "");
        Check(button.ToolTip is null && AutomationProperties.GetHelpText(button) == "", "The explanation should be gone.");
        button.ToolTip = "of the application";
        ContextHelp.Set(button, "");
        Equal("of the application", button.ToolTip, "What somebody else explains should stay.");
    }

    private const string LibrariesFrom = "--libraries";

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern nint LoadLibraryW(string name);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern nint GetModuleHandleW(string name);

    /// <summary>In the other program: a library lies in the folder that it works in, where Windows usually looks too.</summary>
    private static void SayLibraries(AppShell shell, string folder) => shell.ContentRendered += (_, _) =>
    {
        const string name = "jsybeside.dll";
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(folder, name), true);
        Environment.CurrentDirectory = folder;
        static string Said(nint found) => found != 0 ? "yes" : "no";
        File.WriteAllLines(Path.Combine(folder, "libraries"), ["beside " + Said(LoadLibraryW(name)), "windows " + Said(LoadLibraryW("version.dll")), "drawing " + Said(GetModuleHandleW("wpfgfx_cor3.dll"))]);
        Environment.CurrentDirectory = Environment.SystemDirectory;
        shell.Quit();
    };

    /// <summary>A library beside the program or in the folder that it works in must never load by its name.</summary>
    private static void NoLibraryFromBeside() => InAFolder((folder, begin) =>
    {
        var program = begin([LibrariesFrom]);
        Check(program.WaitForExit(20_000), "The program did not end.");
        string[] said = File.ReadAllLines(Path.Combine(folder.FullName, "libraries"));
        Equal("beside no|windows yes|drawing yes", string.Join('|', said), "Where libraries come from.");
    });
}
