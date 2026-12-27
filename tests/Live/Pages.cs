using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Jsy.Desktop;

/// <summary>Whole pages and panels: an answer, a guide, instructions, settings, help, about, the search for commands and movement.</summary>
internal static partial class LiveChecks
{
    private static void Answers()
    {
        int pressed = 0;
        var renew = new Command("Renew", () => { pressed++; });
        var header = new ResultHeader(Answer.Partly, "2 need you", "They end soon.", renew) { Note = "Checked at 14:02" };
        using var window = new Fixture(new StackPanel { Children = { header } }, 400);
        window.Heard();
        Check(window.Find("Partly · 2 need you · They end soon. · Checked at 14:02") is not null, "The answer cannot be read as a whole.");
        window.Invoke("Renew");
        Equal(1, pressed, "The next step did nothing.");
        header.Run("Reading 8 files");
        window.Render();
        Check(Line(header, "2 need you").IsVisible && Line(header, "Reading 8 files").IsVisible, "The answer before it should stay while a check runs.");
        Check(Ring(header)?.IsVisible == true, "Nothing shows that the check runs.");
        Equal(0, window.Heard().Length, "The start of a check is no news.");
        header.Show(Answer.NeedsYou, "2 need you", "They end soon.", renew);
        window.Render();
        Check(Parts<Symbol>(header).First(sign => sign.IsVisible).Glyph == "warning" && AutomationProperties.GetName(header).StartsWith("Needs you · 2 need you", StringComparison.Ordinal), "What needs the person should have the triangle and say so.");
        window.Heard();
        header.Show(Answer.Yes, "All are valid");
        window.Render();
        Check(window.Heard().Any(words => words.Contains("Yes · All are valid")), "A new answer is not read out.");
        Check(Ring(header)?.IsVisible != true && !Parts<Button>(header).Any(button => button.IsVisible), "The sign of the work or the old button stayed.");
        header.IsSmall = true;
        header.Show(Answer.No, "2 need you", "They end soon.", renew);
        window.Render();
        Check(header.ActualHeight < 60 && !Parts<TextBlock>(header).Any(line => line.Text == "They end soon." && line.IsVisible), "The small form is one line.");
        header.IsSmall = false;
        window.Render();
        Check(Line(header, "They end soon.").IsVisible, "The large form lost the reason.");
        InEveryTheme(window, _ =>
        {
            foreach (var answer in Enum.GetValues<Answer>()) header.Answer = answer;
            window.Render();
        });
        // Named lines, for an answer whose parts must not be mixed up.
        Fact known = new("Known", "The document was not changed."), unknown = new("Not known", "Who signed it.");
        header.Show(Answer.Partly, "Signed, but by whom?", "", renew, facts: [known, unknown]);
        window.Render();
        double At(FrameworkElement part) => part.TranslatePoint(new Point(), header).Y;
        Check(At(Line(header, "Signed, but by whom?")) < At(known) && At(known) < At(unknown) && At(unknown) < At(Parts<Button>(header).Single(button => button.IsVisible)), "The lines should stand between the sentence and the button.");
        Check(window.Find("Known: The document was not changed.", ControlType.Group) is not null && window.Find("Partly · Signed, but by whom? · Known: The document was not changed. · Not known: Who signed it.") is not null, "A line cannot be read together with its name.");
        foreach (bool small in (bool[])[true, false])
        {
            header.IsSmall = small;
            window.Window.Width = small ? 330 : 400;
            window.Render();
            Check(Line(header, "The document was not changed.").IsVisible && Line(header, "Not known").IsVisible, "The lines should show in every form.");
        }
        unknown.Value = "Whether it still counts.";
        header.Run("Asking again");
        window.Render();
        Check(Line(known, "The document was not changed.").Foreground == Colour("text-muted") && window.Find("Not known: Whether it still counts.", ControlType.Group) is not null, "Lines from before the check should be muted, and a new value should be read.");
        Throws<ArgumentException>(() => header.Facts = [new("1"), new("2"), new("3"), new("4")], "Four lines are too many.");
        header.Show(Answer.Yes, "Valid");
        window.Render();
        Check(header.Facts.Count == 0 && !known.IsVisible, "An answer without lines should show none.");
    }

    private static void InstructionSteps()
    {
        var steps = new Instructions();
        for (int i = 1; i <= 10; i++) steps.Add("Do thing " + i, i == 2 ? "A detail" : "", i == 2 ? "https://192.0.2.10" : "", "Address");
        using var window = new Fixture(steps, 340);
        Check(window.Find("Step 2 of 10 · Do thing 2") is not null, "A step does not say its number.");
        Check(window.Find("Copy Address", ControlType.Button) is not null, "The line cannot be copied.");
        Check(Near(Left(Line(steps, "Do thing 1"), steps), Left(Line(steps, "Do thing 10"), steps)), "The words do not begin at the same place.");
    }

    private static void SettingPages()
    {
        bool on = false;
        string look = "Light";
        var page = new SettingsPage().Add("Look",
            SettingLine.Switch("sun", "Bright", "More light.", () => on, value => on = value),
            SettingLine.Choose("moon", "Mode", "", () => look, value => look = value == "Broken" ? throw new InvalidOperationException("no room") : value, "Light", ("Light", "Light"), ("Dark", "Dark"), ("Broken", "Broken")));
        using var window = new Fixture(page, 400);
        var (box, list) = (Parts<CheckBox>(page).Single(), Parts<ComboBox>(page).Single());
        var line = Parts<SettingLine>(page).First();
        line.Later = "Counts after the next start";
        window.Render();
        Check(!Parts<TextBlock>(page).Any(words => words.Text == line.Later && words.IsVisible), "A line says when a change counts before there is one.");
        Equal("CheckBox", window.Find("Bright", ControlType.CheckBox)?.Type, "The switch has no name.");
        window.Click(box);
        Check(on, "A switch does not apply at once.");
        Check(Reads(page, line.Later), "The line does not say when the change counts.");
        list.SelectedIndex = 1;
        window.Render();
        Equal("Dark", look, "A choice does not apply at once.");
        list.SelectedIndex = 2;
        window.Render();
        Equal(1, list.SelectedIndex, "A choice that failed should go back.");
        Check(Line(page, "Not changed: no room").IsVisible, "The person does not learn why.");
        window.Toggle("Bright");
        Check(!on && box.IsChecked == false, "A screen reader turns the switch, and the setting does not follow.");
        window.Toggle("Bright");
        Check(on && box.IsChecked == true, "A screen reader cannot turn the setting on again.");
        window.Invoke("Reset");
        Check(!on && look == "Light" && box.IsChecked == false && list.SelectedIndex == 0, "Reset left something.");
        window.Invoke("Undo");
        Check(on && look == "Dark" && box.IsChecked == true && list.SelectedIndex == 1, "Undo did not bring the settings back.");
        Check(window.Find("Reset", ControlType.Button) is not null, "After Undo the button should reset again.");
    }

    /// <summary>Windows answers late, says no, or the person changes their mind. The line shows what counts at every moment.</summary>
    private static void SettingsThatWait()
    {
        bool on = false;
        int asked = 0;
        string place = "Here";
        TaskCompletionSource answer = new();
        async Task Ask(bool value)
        {
            asked++;
            answer = new();
            await answer.Task;
            on = value;
        }
        var page = new SettingsPage().Add("Windows", SettingLine.Switch("sun", "Start with Windows", "", () => on, Ask),
            SettingLine.Choose("moon", "Place", "", () => place, async value =>
            {
                await Task.Delay(60);
                place = value == "Far" ? throw new InvalidOperationException("no way there") : value;
            }, "Here", ("Here", "Here"), ("There", "There"), ("Far", "Far")));
        using var window = new Fixture(page, 400);
        var (box, list, line) = (Parts<CheckBox>(page).Single(), Parts<ComboBox>(page).Single(), Parts<SettingLine>(page).First());
        bool Turns() => Parts<FrameworkElement>(line).Any(part => part.GetType().Name == "Spinner" && part.IsVisible);
        double height = line.ActualHeight;
        window.Click(box);
        window.Render();
        Check(asked == 1 && !on && box.IsChecked == true && Turns(), "While it waits, the switch should stay as it was pressed and a ring should turn.");
        Equal(height, line.ActualHeight, "Nothing should move while it waits.");
        window.Press(Key.Space);
        window.Render();
        Check(asked == 1 && box is { IsChecked: true, IsKeyboardFocused: true }, "Another wish should wait, and the keyboard should stay.");
        answer.SetResult();
        window.Until(() => on && !Turns(), "The answer did not arrive.");
        Check(box.IsChecked == true, "The switch should stay on.");
        window.Heard();
        window.Click(box);
        answer.SetException(new InvalidOperationException("Windows says no"));
        window.Until(() => !Turns(), "The refusal did not arrive.");
        window.Render();
        Check(on && box.IsChecked == true && Line(page, "Not changed: Windows says no").IsVisible, "After a refusal the switch should go back and say why.");
        Check(window.Heard().Any(heard => heard.Contains("Windows says no")), "The refusal was not read out.");
        window.Click(box);
        answer.SetCanceled();
        window.Until(() => !Turns(), "The way back did not end.");
        window.Render();
        Check(on && box.IsChecked == true && !Parts<TextBlock>(line).Any(words => words.IsVisible && words.Text.StartsWith("Not changed", StringComparison.Ordinal)), "Who changes their mind needs no message.");
        list.SelectedIndex = 1;
        window.Until(() => place == "There", "The choice did not arrive.");
        list.SelectedIndex = 2;
        window.Until(() => Parts<TextBlock>(page).Any(words => words.IsVisible && words.Text == "Not changed: no way there"), "The choice was not refused.");
        Check(place == "There" && list.SelectedIndex == 1, "A choice that was refused should go back.");
        // Reset takes a moment too, and Undo stays until the person changes something.
        window.Invoke("Reset");
        window.Until(() => place == "Here", "Reset did not reach the choice.");
        answer.SetResult();
        window.Until(() => !on && !Turns(), "Reset did not reach the switch.");
        window.Render();
        window.Invoke("Undo");
        window.Until(() => place == "There", "Undo did not reach the choice.");
        answer.SetResult();
        window.Until(() => on && !Turns(), "Undo did not reach the switch.");
        // Undo comes while Reset still works.
        window.Invoke("Reset");
        window.Render();
        window.Invoke("Undo");
        window.Render();
        Check(box.IsChecked == true, "The switch should show where it is going.");
        int before = asked;
        answer.SetResult();
        window.Until(() => asked == before + 1, "Undo should follow Reset.");
        answer.SetResult();
        window.Until(() => on && !Turns() && place == "There", "Undo should win over Reset.");
    }

    private static void GuideSteps()
    {
        int made = 0;
        var name = new TextBox();
        var field = new Field("Name", name);
        var note = new TextBox();
        var guide = new Guide(new Command("Create it", () => { made++; }));
        guide.AddStep("Name", new Stack(field), () => field.Error = name.Text.Length > 0 ? "" : "Give it a name.").Summary = () => name.Text;
        var extra = guide.AddStep("Extra", new Stack(Words.Body("Extra")));
        guide.AddStep("Note", new Stack(new Field("Note", note)));
        using var window = new Fixture(guide, 800);
        Equal(false, window.Find("Note", ControlType.Button)?.Enabled, "A step that was not open can be pressed.");
        Check(window.Find("Back", ControlType.Button) is null, "The first step has nothing before it.");
        window.Invoke("Next");
        Equal(0, guide.Step, "A step that is not complete lets go on.");
        Check(name.IsKeyboardFocused && field.Error.Length > 0, "The keyboard is not where something is missing.");
        name.Text = "Plan";
        extra.IsHidden = true;
        window.Press(Key.Enter);
        window.Render();
        Check(guide.Step == 1 && note.IsKeyboardFocused, "Enter should go to the next step and its first field.");
        note.Text = "Kept";
        window.Invoke("Next");
        window.Invoke("Name");
        window.Render();
        Check(guide.Step == 0 && window.Find("Back to the summary") is not null, "A line of the summary should lead to its step and back.");
        name.Text = "";
        Equal(0, made, "Nothing may be made before the last button.");
        name.Text = "Other";
        window.Invoke("Back to the summary");
        Check(window.Find("Other") is not null || Line(guide, "Other").IsVisible, "The summary shows the old answer.");
        window.Invoke("Create it");
        Equal(1, made, "The last button did nothing.");
        guide.Step = 1;
        window.Render();
        Equal("Kept", note.Text, "A step lost what was typed.");
        window.Window.Width = 420;
        window.Render();
        Check(Line(guide, "Step 2 of 3").IsVisible, "A narrow guide does not say where it is.");
    }

    private static void HelpTexts()
    {
        var subjects = new HelpSubjects(typeof(LiveChecks).Assembly)
            .Add("en", "keys", "# Keys\nMake one with `Ctrl+N`.\n\n## Next\n1. Open **it**.\n2. See [disks](disks).")
            .Add("en", "disks", "# Disks\nA disk holds folders.\n- [Nowhere](gone)");
        Equal("en: disks leads to gone", string.Join('|', subjects.Differences()), "A link that leads nowhere is not found.");
        var (shell, _) = TestShell();
        shell.Commands.Add(new Command("Lock now", () => { }, "lock", "Ctrl+L"));
        using var window = Show(shell);
        var help = new HelpPanel(subjects).Follow(shell);
        var form = new SidePanel { Title = "New key", Body = new TextBox { Text = "typed" }, HelpSubject = "keys" };
        shell.Open(form);
        window.Render();
        FocusIn(form);
        window.Press(Key.F1);
        window.Render();
        Check(shell.Panel == help && help.Subject == "keys", "F1 did not open the subject of the panel.");
        help.Subject = "disks";
        window.Render();
        Check(window.Find("Disks") is not null, "The subject does not show.");
        window.Press(Key.Left, with: ModifierKeys.Alt);
        window.Render();
        Equal("keys", help.Subject, "Back did not lead to the subject before.");
        var search = Parts<SearchField>(help).Single();
        search.Text = "folders";
        window.Render();
        Check(window.Find("Disks", ControlType.Button) is not null || Parts<LineButton>(help).Single().Title == "Disks", "The search did not look through the texts.");
        search.Text = "";
        help.Subject = HelpPanel.Keyboard;
        window.Render();
        Check(window.Find("Lock now · Ctrl+L") is not null, "The shortcuts do not come from the commands.");
        shell.ClosePanel();
        window.Render();
        Check(shell.Panel == form && ((TextBox)form.Body!).Text == "typed", "The help did not lead back to the open task.");
    }

    /// <summary>A long subject: its headings at the top, sources, a timeline, a comparison and documents that the application brings along.</summary>
    private static void LongHelp()
    {
        string folder = System.IO.Directory.CreateTempSubdirectory("jsy-help").FullName;
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "law.txt"), "The law.");
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "run.cmd"), "exit");
        string more = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(folder, "more")).FullName;
        System.IO.File.WriteAllText(System.IO.Path.Combine(more, "deep.txt"), "Deep.");
        string filler = string.Join("\n\n", Enumerable.Repeat("A sentence that only makes this subject as long as a law.", 14));
        var subjects = new HelpSubjects(typeof(LiveChecks).Assembly) { Files = folder }
            .Add("en", "laws", $"""
                # The law today
                It counts in the whole country.
                > [Law 214, art. 4](file:law.txt), read today
                ## How we got here
                * 18 July 2001 | The first law | It knew two kinds. [Law 455](file:law.txt)

                * 5 July 2024 | The law of today | It knows three.
                *> February 2027 | The wallet | A signature on the phone.
                ## The three kinds
                | What you compare | Simple | Advanced | Qualified |
                | --- | --- | --- | --- |
                | Who gives it | anybody | the state | a provider |
                | What it is worth | a proof | as much as by hand here | as much as by hand everywhere |
                ## Other countries
                {filler}
                ## Words
                The end of it, about **certificates**.
                """)
            .Add("en", "bad", "# Bad\n[a](file:gone.txt) [b](file:run.cmd) [c](file:../law.txt) [d](file:more/deep.txt) [e](file:more\\deep.txt) [f](file:law.txt:x) [g](file:law.txt)");
        try
        {
            Equal("gone.txt, run.cmd, ../law.txt, more/deep.txt, more\\deep.txt, law.txt:x", string.Join(", ", subjects.Differences().Select(line => line.Replace("en: bad has no document ", ""))), "Only a document that lies in the folder may open.");
            var (shell, _) = TestShell();
            shell.Width = 1300;
            using var window = Show(shell);
            shell.Help = () => subjects;
            shell.ShowHelp("laws");
            window.Render();
            var help = (HelpPanel)shell.Panel!;
            Hyperlink[] Links() => [.. Parts<TextBlock>(help).Where(text => text.IsVisible).SelectMany(text => text.Inlines.OfType<Hyperlink>())];
            string Words(Hyperlink link) => ((Run)link.Inlines.FirstInline).Text;
            // A line that is made of parts has them and no Text.
            bool Shows(TextBlock text, string words) => string.Concat(text.Inlines.OfType<Run>().Select(run => run.Text)) == words;
            TextBlock Part(string words) => Parts<TextBlock>(help).First(text => text.IsVisible && Shows(text, words));
            Equal("How we got here|The three kinds|Other countries|Words", string.Join('|', Links().Take(4).Select(Words)), "A long subject should list its headings at the top.");
            var first = Line(help, "In this subject");
            var source = Parts<TextBlock>(help).First(text => text.Inlines.OfType<Hyperlink>().Any(link => Words(link) == "Law 214, art. 4"));
            Check(source.FontSize < Part("It counts in the whole country.").FontSize && source.TranslatePoint(default, help).Y - Part("It counts in the whole country.").TranslatePoint(new Point(0, Part("It counts in the whole country.").ActualHeight), help).Y is >= 0 and < 6, "The source should be a quiet line right below its paragraph.");
            var points = Parts<TimelinePoint>(help).ToArray();
            Equal("18 July 2001 The first law|5 July 2024 The law of today|February 2027 The wallet", string.Join('|', points.Select(point => point.Time + " " + point.Title)), "The points of the timeline are wrong.");
            Check(points[2].IsAhead && !points[1].IsAhead && Parts<TextBlock>(points[0]).Any(text => text.Inlines.OfType<Hyperlink>().Any(link => Words(link) == "Law 455")), "A point should say that it is ahead, and keep the link in its text.");
            // Beside the page there is no room for four columns, so each value stands below the name of its column.
            var narrow = Parts<TextBlock>(help).Where(text => text.IsVisible && Shows(text, "Advanced")).ToArray();
            Equal(2, narrow.Length, "In a narrow panel every row should repeat the names of the columns.");
            Check(window.Find("Who gives it · Simple: anybody · Advanced: the state · Qualified: a provider") is not null, "A screen reader should hear each value with its column.");
            window.Invoke("Open wide");
            window.Render();
            Check(help.IsWide && Parts<TextBlock>(help).Count(text => text.IsVisible && Shows(text, "Advanced")) == 1 && Part("anybody").TranslatePoint(default, help).Y == Part("the state").TranslatePoint(default, help).Y, "With room the values should stand beside each other.");
            window.Invoke("Show beside the page");
            window.Render();
            Check(!help.IsWide, "The help does not go back beside the page.");
            Links().Single(link => Words(link) == "Other countries").DoClick();
            window.Render();
            var heading = Parts<TextBlock>(help).Single(text => text.Text == "Other countries" && text.Inlines.OfType<Hyperlink>().All(_ => false));
            double top = heading.TranslatePoint(default, help).Y;
            Check(!IsSeen(first, help) && top is > 40 and < 200 && heading.IsKeyboardFocused, $"The heading should stand at the top with the keyboard on it, not at {top:0}.");
            Links().Single(link => Words(link) == "Words").DoClick();
            window.Render();
            Check(IsSeen(Parts<TextBlock>(help).Last(text => text.Text == "Words"), help), "The last heading should come into view.");
            help.Subject = "bad";
            window.Render();
            Links()[1].DoClick();
            window.Render();
            Check(Parts<Notice>(help).Any(notice => notice.IsVisible && notice.Message == "The document run.cmd is not in the folder of this app."), "A link that may not open should say so.");
            string[] faults = Widths(shell, width => ((FrameworkElement)shell.Content).Width = width, 340, 1240, 12);
            Equal("", string.Join(" | ", faults), "The help at every width:");
        }
        finally { System.IO.Directory.Delete(folder, true); }

        static bool IsSeen(FrameworkElement part, FrameworkElement panel) => part.TranslatePoint(default, panel).Y is var y && y > 0 && y + part.ActualHeight < panel.ActualHeight;
    }

    private static void FocusIn(SidePanel panel) => Parts<TextBox>(panel).First().Focus();

    private static void AboutPages()
    {
        var about = new AboutPage("Test", "1.2.3");
        about.Add("Worker", "7");
        using var window = new Fixture(new Stack(about), 400);
        Check(about.Text.StartsWith("Test") && about.Text.Contains("Version: 1.2.3") && about.Text.Contains("Worker: 7") && about.Text.Contains("Windows: "), "The text to copy is not complete.");
        Check(!about.Text.Contains(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase), "The text to copy names the person.");
        var licence = Parts<Disclosure>(about).First();
        licence.IsExpanded = true;
        window.Render();
        Check(Parts<TextBlock>(licence).Any(words => words.Text.Length > 300), "The licence of the package does not show.");
        // As long as the notices of .NET. The beginning is there at once, and nothing of it gets lost on the way.
        string[] paragraphs = [.. Enumerable.Range(1, 400).Select(i => $"Notice {i}\n\n{string.Concat(Enumerable.Repeat("Permission is granted free of charge. ", 6))}")];
        about.AddLicence("Long", string.Join("\n\n", paragraphs));
        var longest = Parts<Disclosure>(about).Last();
        longest.IsExpanded = true;
        window.Window.UpdateLayout();
        string All() => string.Concat(Parts<TextBlock>(longest).Where(words => words.Text.Length > 200).Select(words => words.Text));
        Check(All().StartsWith("Notice 1\n", StringComparison.Ordinal) && !All().Contains("Notice 400\n", StringComparison.Ordinal), "The beginning should show at once, and the rest should come after it.");
        window.Until(() => All().Contains("Notice 400\n", StringComparison.Ordinal), "The end of a long licence did not come.");
        Equal(400, System.Text.RegularExpressions.Regex.Count(All(), "Notice \\d+\n"), "Paragraphs are missing.");
    }

    private static void AboutInSettings()
    {
        int made = 0;
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var settings = new SidePanel { Title = "Settings", Body = new SettingsPage().Add("Test", SettingsPage.About("1.2.3", () => { made++; return new AboutPage("Test", "1.2.3"); })) };
        shell.Open(settings);
        window.Render();
        Check(window.Find("Version 1.2.3") is not null && made == 0, "The line does not say the version, or the page was made before somebody opened it.");
        for (int i = 0; i < 2; i++)
        {
            window.Invoke("About");
            window.Render();
            Check(shell.Panel is { Title: "About" } about && about.Previous == settings, "About did not open in front of the settings.");
            window.Invoke("Back");
            window.Render();
            Equal(settings, shell.Panel, "The way back does not lead to the settings.");
        }
        Equal(1, made, "The page was made again.");
    }

    private static void FindCommands()
    {
        int added = 0, locked = 0;
        var (shell, _) = TestShell();
        shell.Commands.Add(new Command("Add key", () => { added++; }, "add", "Ctrl+N"));
        shell.Commands.Add(new Command("Șterge tot", () => { }) { Off = "Nothing is chosen." });
        shell.Commands.Add(new Command("Lock", () => { locked++; }, "lock"));
        shell.Commands.Add(new Command("Erase all", () => { }, "delete") { IsDanger = true });
        using var window = Show(shell);
        var search = Parts<SearchField>(shell).First();
        search.Focus();
        CommandSearch.Open(shell);
        window.Render();
        var popup = Parts<Popup>(shell).Single();
        SearchField Field() => Parts<SearchField>(popup.Child).Single();
        string[] Names() => [.. Parts<ListBoxItem>(popup.Child).Select(line => AutomationProperties.GetName(line))];
        Check(Field().IsKeyboardFocused, "The search has no keyboard.");
        Check(Names().Length >= 4 && Names()[^1].EndsWith("Nothing is chosen."), "A command that is not possible should come last, with its reason: " + string.Join('|', Names()));
        Field().Text = "sterge";
        window.Render();
        Equal("Șterge tot · Nothing is chosen.", string.Join('|', Names()), "Accents should not matter.");
        window.Press(Key.Escape);
        window.Render();
        Check(!popup.IsOpen && search.IsKeyboardFocused, "Escape should give the keyboard back.");
        CommandSearch.Open(shell);
        window.Render();
        popup = Parts<Popup>(shell).Single();
        Field().Text = "ak";
        window.Render();
        window.Press(Key.Enter);
        window.Render();
        Check(added == 1 && locked == 0 && search.IsKeyboardFocused, "Enter should run the first command and give the keyboard back.");
        CommandSearch.Open(shell);
        window.Render();
        popup = Parts<Popup>(shell).Single();
        Check(Names()[0].StartsWith("Add key"), "The last used command should be first.");
        window.Click(Parts<ListBoxItem>(popup.Child).First());
        Check(added == 2 && !popup.IsOpen && search.IsKeyboardFocused, $"A click should run the command and give the keyboard back. It ran {added} times, the pointer is over {Mouse.DirectlyOver}, the keyboard on {Keyboard.FocusedElement}.");
        CommandSearch.Open(shell);
        window.Render();
        popup = Parts<Popup>(shell).Single();
        var erase = Parts<ListBoxItem>(popup.Child).Single(line => AutomationProperties.GetName(line) == "Erase all");
        Check(!erase.IsSelected && erase.Foreground == Colour("negative"), "A command that removes something should be red.");
        Field().Text = "erase";
        window.Render();
        erase = Parts<ListBoxItem>(popup.Child).Single();
        Check(erase.IsSelected && Part<Border>(erase, "Item").Background == Colour("negative") && erase.Foreground == Colour("on-negative"), "The chosen command that removes something should be filled with red.");
        window.Click(shell, new Point(20, shell.ActualHeight - 20));
        Check(!popup.IsOpen && added == 2 && locked == 0, "A click beside the search should close it and run nothing.");
        Check(!Parts<Popup>(shell).Any(), "The search left something behind.");
    }

    private static void Movement()
    {
        var card = new Border { Width = 200, Height = 80, Background = (Brush)app.Resources["accent"] };
        using var window = new Fixture(card, 400);
        double left = Left(card, window.Window);
        Motion.Slide(card);
        Motion.Fade(card);
        Check(Motion.IsOn || card.CacheMode is null && card.Opacity == 1, "Without animations everything should be there at once.");
        window.Wait(TimeSpan.FromMilliseconds(400));
        window.Render();
        Check(card.Opacity == 1 && card.CacheMode is null && Near(left, Left(card, window.Window)), "Something of the movement stayed.");
    }
}
