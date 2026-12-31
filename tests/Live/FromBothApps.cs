using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Jsy.Desktop;
using Jsy.Desktop.Testing;
using Microsoft.Win32;

/// <summary>What two applications met while they were built on 1.0.0-rc.2.</summary>
internal static partial class LiveChecks
{
    private const string UsesItsOwnData = "--own-data", Slips = "--slips", TakesWords = "--takes-words";

    /// <summary>A press on something that is off reaches nothing. The test should fail there, and not later where the result is missing.</summary>
    private static void OffInAMenu()
    {
        int pressed = 0;
        Command off = new("Eject", () => pressed++) { Off = "A program still uses the drive." }, on = new("Open", () => pressed++);
        var menu = new MenuButton("More", () => (IEnumerable<Command?>)[off, on]);
        using var window = new Fixture(menu);
        menu.Open();
        window.Render();
        Throws<InvalidOperationException>(() => window.Steps.Item("Eject"), "A line of a menu that is off was pressed.", "A program still uses the drive.");
        Equal(0, pressed, "The command that is off ran.");
        window.Steps.Item("Open");
        window.Until(() => pressed == 1, "The line that is on did nothing.");
    }

    /// <summary>
    /// For the person a mistake in the code looks like every refusal: something did not work. So a check that only waits for the end of the work passes, although nothing in it worked.
    /// </summary>
    private static void MistakesInTheWork()
    {
        (int Failed, string Said) Try(Action check) => Heard(() => Jsy.Desktop.Testing.Checks.Run([], null, ("Work", check)));
        void Fails(Action check, string where, string why)
        {
            var (failed, said) = Try(check);
            Check(failed == 1 && said.Contains(why, StringComparison.Ordinal), $"A mistake {where} did not fail the check. It said: {said}");
        }
        void Passes(Action check, string where)
        {
            var (failed, said) = Try(check);
            Check(failed == 0, $"{where} is no mistake of the code, and the check failed: {said}");
        }

        // The work has its own thread, and there nobody can read a control. The words of this error follow the language of Windows.
        Fails(() =>
        {
            var name = new TextBox { Text = "Letters" };
            Works(_ => Task.FromResult(name.Text));
        }, "in a job", "VerifyAccess");
        Fails(() => Works(job => job.AddStep("Copy").Run(() => throw new NullReferenceException("A slip in a step."))), "in a step", "A slip in a step.");
        Fails(() => Orders(() => throw new InvalidCastException("A slip in a command.")), "in a command", "A slip in a command.");
        Fails(() => Sets(() => throw new ArgumentOutOfRangeException("size", "A slip in a setting.")), "in a setting", "A slip in a setting.");

        // What the world outside refuses, and what the application itself expects and has words for.
        Passes(() => Works(_ => throw new IOException("The drive is full.")), "A full drive");
        Passes(() => Works(_ => throw new InvalidOperationException("The backup is damaged.")), "A sentence of the application");
        Passes(() => Works(_ => throw new OperationCanceledException()), "An end that somebody wanted");
        Passes(() => Works(_ => throw new KeyNotFoundException("The file has no size.")), "A damaged file");
        Job.Explain = error => error is IndexOutOfRangeException ? "This key is not in the vault." : null;
        try { Passes(() => Works(_ => throw new IndexOutOfRangeException("Expected.")), "An error that has words in the application"); }
        finally { Job.Explain = null; }

        static void Works(Func<Job, Task> work)
        {
            var job = new Job("Copy", (its, _) => work(its));
            job.Start();
            Check(job.Ended.Wait(20_000), "The work did not end.");
        }
        static void Orders(Action work)
        {
            var shell = new AppShell("Orders");
            var command = new Command("Copy", work);
            var button = command.Button();
            shell.AddPage("Page", () => new ListPage(new Stack(button)));
            using var window = new Fixture(shell);
            window.Steps.Press("Copy");
            window.Until(() => Parts<Notice>(shell).Any(notice => notice.IsVisible), "The person does not read what went wrong.");
        }
        static void Sets(Action set)
        {
            var line = SettingLine.Switch("sun", "Start with Windows", "", () => false, _ => set());
            using var window = new Fixture(line);
            window.Toggle("Start with Windows");
            window.Until(() => Parts<TextBlock>(line).Any(text => text.IsVisible && text.Text.Contains("A slip in a setting.", StringComparison.Ordinal)), "The person does not read what went wrong.");
        }
    }

    /// <summary>On the computer of a person nobody looks at the code, so the log has to say it. A command writes its error there itself, and once is enough.</summary>
    private static void MistakesInTheLog() => InAFolder((folder, begin) =>
    {
        var program = begin([Slips, "--quit"]);
        Check(program.WaitForExit(30_000) && program.ExitCode == 0, "The program did not end.");
        string log = Written(folder, "log.txt");
        Check(log.Contains("A slip in a job.", StringComparison.Ordinal), "The log says nothing about the mistake in a job: " + log);
        Equal(1, log.Split("A slip in a command.").Length - 1, "The log should have the mistake of a command once.");
        Check(!log.Contains("The drive is full.", StringComparison.Ordinal), "A usual refusal is no mistake, and its words can be private.");
    });

    private static void Slip(AppShell shell) => shell.Loaded += (_, _) =>
    {
        foreach (var error in (Exception[])[new NullReferenceException("A slip in a job."), new IOException("The drive is full.")]) new Job("Copy", (_, _) => throw error).Start();
        _ = new Command("Copy", () => throw new NullReferenceException("A slip in a command.")).Run();
    };

    /// <summary>The words of an application win over those of the library, so its own key with the same name changes a text that nobody looks at.</summary>
    private static void WordsThatGaveWay() => InAFolder((folder, begin) =>
    {
        string Took(string how)
        {
            Check(begin([how, "--quit"]) is var program && program.WaitForExit(30_000) && program.ExitCode == 0, "The program did not end.");
            return Written(folder, "gaveway");
        }
        Equal("en: job.retry, ro: job.retry", Took(TakesWords), "The words of the library that gave way are not named.");
        Equal("none", Took(Two), "Words of its own are named too.");
    });

    /// <summary>Whatever a control makes of its words, its name, its hint and its value come without the signs that hold a line together.</summary>
    private static void NobodyHearsTheSigns()
    {
        const string few = "E-mail", more = "Trimite-l într-un e-mail.";
        var list = new RecordList<string>(few, name => name, name => name) { Height = 120 };
        list.AddColumn(few, _ => new RecordTitle("mail"), (cell, name) => (cell.Title, cell.Detail) = (name, more));
        list.SetItems(["un e-mail"]);
        var said = new Stack(Words.Body(more), Words.Small(more), Words.Section(few), new Field(few, new TextBox(), more), new ListEditor(few, [new KnownValue("mail", few, more)]), new PanelLine("mail", few, more), new Fact(few, more),
            new Notice { Title = few, Message = more }, new Button { Content = more }, new CheckBox { Content = more }, Choice.Card("way", "mail", few, more), SettingLine.Switch("mail", few, more, () => true, _ => { }), new ConfirmPanel(more, few, more), list);
        using var window = new Fixture(new ScrollViewer { Content = said }, 520, 700);
        int asked = 0, seen = Parts<TextBlock>(said).Count(text => text.Text.Contains('\ufeff'));
        Ask(UIElementAutomationPeer.CreatePeerForElement(window.Window));
        Check(seen > 5 && asked > 15, $"Only {seen} texts have a sign and {asked} parts say such a word. Then this proves nothing.");

        void Ask(AutomationPeer peer)
        {
            // The text inside a button or a label is no part of its own for a screen reader.
            foreach (string? words in !peer.IsControlElement() ? [] : (string?[])[peer.GetName(), peer.GetHelpText(), (peer.GetPattern(PatternInterface.Value) as System.Windows.Automation.Provider.IValueProvider)?.Value])
            {
                if (words is null) continue;
                Check(!words.Contains('\ufeff') && !words.Contains('\u200b'), $"A screen reader gets a sign of the line in \"{words}\" ({peer.GetClassName()}).");
                if (words.Contains("mail", StringComparison.Ordinal)) asked++;
            }
            foreach (var part in peer.GetChildren() ?? []) Ask(part);
        }
    }

    /// <summary>A review of pictures counts "Remove web-1" and "Remove web-2" as one function. With the words of another text it counts something that is not there.</summary>
    private static void WordsOfWhatIsPressed()
    {
        var window = new Fixture(new Stack(new Button { Content = Lang.Say("values.remove", "Why it could not be opened") }, new Button { Content = "Connect a folder" }, new Button { Content = Lang.Count("folders", 3) },
            new SettingLine("key", "Keys", "", new Button { Content = Lang.Say("values.change", "the order") })), 700, 420);
        using (window)
        {
            var all = Pressable.In(window.Window);
            string? From(string text) => all.SingleOrDefault(part => part.Text == text) is { } one ? $"{one.From}/{one.On}" : throw new InvalidOperationException($"\"{text}\" is not once in the window, only {string.Join(", ", all.Select(part => part.Text))}.");
            Equal("Remove {0}/", From("Remove Why it could not be opened"), "Another text fits the name too, and it was made from this one.");
            Equal("/", From("Connect a folder"), "Nobody counted anything here.");
            Equal("{0:N0} folders/", From("3 folders"), "A number was counted here.");
            Equal("Change {0}/Change the order", From("Change the order, Keys"), "The words belong to what stands on the button.");
        }
    }

    /// <summary>Three lines of one page can end with the same button. A screen reader says where each of them belongs, and somebody who looks for one by its name finds it.</summary>
    private static void ButtonsInSettings()
    {
        static string Name(Button button) => UIElementAutomationPeer.CreatePeerForElement(button).GetName();
        Button plain = new() { Content = "Open in the _browser" }, given = new() { Content = "Open" }, later = new() { Content = "Open" }, sign = new() { Content = new SymbolText("open", "Open") }, one = new() { Content = "Change" }, two = new() { Content = "Remove" };
        AutomationProperties.SetName(given, "Open the page of the licence");
        var command = new Command("Look", () => { });
        var ordered = command.Button();
        var more = new MenuButton("More for keys", () => (IEnumerable<Command?>)[command]);
        var page = new SettingsPage().Add("Help", new SettingLine("help", "Every version", "", plain), new SettingLine("help", "Licence", "", given), new SettingLine("help", "Questions", "", later), new SettingLine("help", "Guide", "", sign),
            new SettingLine("key", "Key", "", new Cluster(one, two)), new SettingLine("search", "Updates", "", ordered), new SettingLine("key", "Keys", "", more));
        using var window = new Fixture(page, 700, 700);
        Equal("Open in the browser, Every version", Name(plain), "The button does not say where it belongs.");
        Equal("Open the page of the licence", Name(given), "The name that the application gave is gone.");
        Equal("Open, Guide", Name(sign), "A button with a symbol does not say where it belongs.");
        Equal("Change, Key; Remove, Key", $"{Name(one)}; {Name(two)}", "Two buttons in one line do not say where they belong.");
        Equal("Look, Updates", Name(ordered), "The button of a command does not say where it belongs.");
        Equal("More for keys", Name(more), "A menu has a name of its own.");
        Equal("Change, Key; Change, Key", $"{window.Find("Change")?.Name}; {window.Find("Change", ControlType.Button)?.Name}", "A test that looks for the button before it presses it does not find it.");
        Equal("Change, Key", window.Ask("Change", element => element.Current.Name), "A test that asks about the button does not find it.");
        Check(window.Find("Chang") is null, "Half a word counts as the button.");
        // What stands on a button can change, and an old name would send the person to something else.
        (plain.Content, ((SymbolText)sign.Content).Text, command.Words) = ("Read it here", "Close", "Look again");
        window.Render();
        Equal("Read it here, Every version; Close, Guide; Look again, Updates", $"{Name(plain)}; {Name(sign)}; {Name(ordered)}", "The names did not follow the words.");
        AutomationProperties.SetName(later, "Ask a question");
        later.Content = "Ask";
        window.Render();
        Equal("Ask a question", Name(later), "The name that the application gave later is gone.");
        // Both ways of a test find it by the words that it shows.
        int pressed = 0;
        plain.Click += (_, _) => pressed++;
        window.Invoke("Read it here");
        window.Steps.Press("Read it here");
        Equal(2, pressed, "A test does not find the button by its words.");
    }

    /// <summary>Romanian joins its short words with a hyphen, and WPF parts after every one. A long name has to part there, or it stands out of a narrow place.</summary>
    private static void ShortWordsStayTogether()
    {
        const string words = "Încearcă din nou sau oprește-l acum. Într-un minut ți-am răspuns, dă-mi-o, trimite un e-mail sau vezi wsl-manager-window-tests-linux și anti-virus.";
        string[] whole = ["oprește-l", "Într-un", "ți-am", "dă-mi-o", "e-mail"];
        TextBlock held = Words.Body(words), usual = new() { Text = words, TextWrapping = TextWrapping.Wrap, FontSize = 16, FontFamily = Words.Font };
        var host = new StackPanel { Children = { held, usual }, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(new ScrollViewer { Content = host }, 900, 620);
        int parted = 0, inName = 0;
        for (int width = 150; width <= 620; width += 5)
        {
            host.Width = width;
            window.Render();
            parted += LineStarts(usual).Count(line => line.Before == '-' && !IsLong(line.Begins));
            foreach (var (before, begins) in LineStarts(held).Where(line => line.Before == '-'))
            {
                Check(IsLong(begins), $"At {width} a short word is parted before \"{begins}\".");
                inName++;
            }
        }
        Check(parted > 0, "WPF should part a short word at its hyphen. Without that this check proves nothing.");
        Check(inName > 0, "A long name should be able to go on after its hyphen.");
        double one = Width(held), other = Width(usual);
        Check(Math.Abs(one - other) < .6, $"The signs for the lines take room: {one:0.00} and {other:0.00}.");
        Equal(words, UIElementAutomationPeer.CreatePeerForElement(held).GetName(), "A screen reader gets other words.");
        NobodyHearsTheSigns();

        // The line goes on to the end of the text, so its length says where it begins.
        bool IsLong(string begins)
        {
            int at = words.Length - begins.TrimEnd('\r', '\n').Length;
            return !whole.Contains(words[(words.LastIndexOf(' ', at) + 1)..].Split(' ')[0].TrimEnd('.', ','));
        }
        static double Width(TextBlock text)
        {
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return text.DesiredSize.Width;
        }
    }

    /// <summary>
    /// A program that a person starts, with the entries that Windows kept from the folder before. Entries of a copy that is still there, and of a drive that nobody plugged in, stay.
    /// </summary>
    private static void EntriesFollowTheFolder() => InAFolder((folder, begin) =>
    {
        const string classes = @"Software\Classes", run = @"Software\Microsoft\Windows\CurrentVersion\Run", approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", opened = $@"{classes}\JSY.Quiettest";
        string own = Path.Combine(AppData.ProgramFolder, "Data"), here = Environment.ProcessPath!;
        bool isOurs = !Directory.Exists(own);
        string copy = Path.Combine(folder.FullName, "copy", "Old.exe"), gone = Path.Combine(folder.FullName, "gone", "Old.exe"), missing = $@"{"QRSTUVWXYZ".First(letter => !Directory.Exists($@"{letter}:\"))}:\Apps\Old.exe";
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), copy);
        // Each entry as the application made it, in the folder where it was then.
        void Comes(string messages, string menu, string start)
        {
            Entries().Messages.TurnOn();
            new OpenWith(QuietName, "jsyquiet") { Program = copy }.TurnOn();
            Write($@"{classes}\jsy-quiettest\shell\open\command", null, $"\"{messages}\" \"--at=%1\"");
            Write($@"{opened}\shell\open\command", null, $"\"{menu}\" \"%1\"");
            Write(run, QuietName, $"\"{start}\" --quietly --from=D:\\Letters");
            // The person said No in the Task Manager.
            using var no = Registry.CurrentUser.CreateSubKey(approved);
            no.SetValue(QuietName, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
        }
        (WindowsMessages Messages, OpenWith Menu, StartWithWindows Start) Entries() => (new(QuietName) { Program = copy, Folder = folder.FullName }, new(QuietName, "jsyquiet"), new(QuietName));
        string Leads() => string.Join("; ", Entries() is var (messages, menu, start) ? (string[])[messages.Leads, menu.Leads, start.Leads] : []);
        try
        {
            // The start with Windows comes last, so once that has changed the other two were looked at.
            Comes(copy, missing, gone);
            begin([UsesItsOwnData, AppStart.Quietly]);
            Wait(() => Entries().Start.Leads == here, $"The start with Windows still leads to the folder from before: {Leads()}");
            Equal($"{copy}; {missing}; {here}", Leads(), "An entry of a copy, or of a drive that is not there now, was taken.");
            Equal($"\"{here}\" --quietly --from=D:\\Letters", Read(run, QuietName), "What the program is started with is lost.");
            Equal(StartWithWindowsState.Refused, Entries().Start.State, "The No of the person in Windows is lost.");
            Ends();

            Comes(gone, gone, copy);
            begin([UsesItsOwnData, AppStart.Quietly]);
            Wait(() => Entries().Menu.Leads == here && Entries().Messages.Leads == here, $"An entry still leads to the folder from before: {Leads()}");
            Equal($"\"{here}\",0", Read($@"{opened}\DefaultIcon", null), "The files show the picture of a program that is gone.");
            using (var kinds = Registry.CurrentUser.OpenSubKey($@"{classes}\.jsyquiet\OpenWithProgids")) Check(kinds?.GetValueNames().Contains("JSY.Quiettest") == true, "The kind of file lost its application.");
            Thread.Sleep(500);
            Equal($"{here}; {here}; {copy}", Leads(), "The start with Windows leads to a copy that is still there, and it was taken.");
            Ends();

            // A test or an example gives the settings a folder of their own. It must not take what belongs to the application of the person.
            Comes(gone, gone, gone);
            Check(begin([AppStart.Quietly, "--quit"]).WaitForExit(30_000), "The program did not end.");
            Equal($"{gone}; {gone}; {gone}", Leads(), "A program with another folder for its settings took the entries.");
        }
        finally
        {
            Entries().Messages.TurnOff();
            Entries().Menu.TurnOff();
            Entries().Start.TurnOff();
            Registry.CurrentUser.DeleteSubKeyTree($@"{classes}\.jsyquiet", false);
        }

        void Ends()
        {
            Check(begin([UsesItsOwnData, Path.Combine(folder.FullName, "quit")]).WaitForExit(20_000), "The second start did not end.");
            Wait(() => !Directory.Exists(own) || !isOurs || Free(own), "The program still holds its folder.");
        }
        static bool Free(string data)
        {
            try { Directory.Delete(data, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
            return true;
        }
        static string? Read(string place, string? name)
        {
            using var key = Registry.CurrentUser.OpenSubKey(place);
            return key?.GetValue(name) as string;
        }
        static void Write(string place, string? name, string words)
        {
            using var key = Registry.CurrentUser.CreateSubKey(place);
            key.SetValue(name, words);
        }
    });
}
