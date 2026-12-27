using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Choosing several records: tick, search for the next one, tick that too, look at all of them, and then act on all of them.</summary>
internal static partial class LiveChecks
{
    /// <summary>A page as an application makes it. The search decides what shows, and the list knows all folders.</summary>
    private sealed class Several
    {
        public readonly RecordList<Folder> List = new("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true, TickAllText = "Select all folders" };
        public readonly SearchField Search = new("Find a folder");
        public readonly Filter Large = new("Large");
        public readonly ListPage Page;
        public readonly SelectionBar Bar;
        public List<Folder> All;
        public int Ticks;

        public Several(int count, params Command[] commands)
        {
            All = [.. Folders(count)];
            List.AddColumn("Name", folder => new RecordTitle("folder", folder.Name));
            List.TickedChanged += () => Ticks++;
            Search.TextChanged += (_, _) => Show();
            var filters = new FilterBar(Large);
            filters.Changed += Show;
            Bar = List.SelectionBar(count => count == 1 ? "1 folder selected" : $"{count} folders selected", commands);
            Page = new ListPage(List) { Tools = Search, Filters = filters, Selection = Bar, Foot = count + " folders" };
            Show();
        }

        public void Show()
        {
            List.SetItems(All, folder => folder.Name.Contains(Search.Text) && (!Large.IsOn || folder.Files >= 100));
            Page.Show(List.Items.Count > 0 ? ListState.Ready : ListState.NothingFound);
        }

        public ListBoxItem Row(string name) => Parts<ListBoxItem>(List).First(row => row.IsVisible && row.DataContext.ToString() == name);
        public string Rows => string.Join(',', Parts<ListBoxItem>(List).Where(row => row.IsVisible).Select(row => row.DataContext.ToString()![7..]));
        public CheckBox Header => Parts<CheckBox>(List).First(box => !Parts<ListBoxItem>(List).Any(row => row.IsAncestorOf(box)));
        public string Words => AutomationProperties.GetName(Bar);
        public bool HasBar => Bar.IsVisible;
        public Button Button(string words) => Parts<Button>(Bar).First(button => AutomationProperties.GetName(button) == words || button.Content is string text && text == words);
        public System.Windows.Controls.Primitives.ToggleButton Only => Parts<System.Windows.Controls.Primitives.ToggleButton>(Bar).First();
    }

    private static void HiddenTicks()
    {
        var some = new Several(120);
        using var window = new Fixture(some.Page, 900, 600);
        some.Row("Folder 001").Focus();
        window.Press(Key.Space);
        window.Press(Key.Down);
        window.Press(Key.Space);
        Equal("f1,f2", string.Join(',', some.List.Ticked), "Space should tick two rows.");
        Check(some.Search.IsVisible, "The search went away with the first tick, so nobody can look for the next record.");
        some.Search.Text = "Folder 03";
        window.Render();
        Equal("f1,f2", string.Join(',', some.List.Ticked), "The search took the ticks away.");
        Equal(2, some.List.TickedAway, "The list should know how many ticked records are hidden.");
        Equal("2 folders selected, 2 not shown", some.Words, "The line should say that ticked records are hidden.");
        Check(some.Header.IsChecked == false, "The box in the header stands for the rows that show, and none of them is ticked.");
        Equal(Lang.Say("list.selectShown"), AutomationProperties.GetName(some.Header), "While something is hidden, the box in the header should say what it ticks.");
        some.Row("Folder 030").Focus();
        window.Press(Key.A, with: ModifierKeys.Control);
        Check(some.List.Ticked.Count == 12 && some.List.TickedAway == 2 && !some.List.Ticked.Contains("f40"), $"Ctrl+A should tick the ten rows that show and nothing hidden, not {some.List.Ticked.Count}.");
        Check(some.List.Ticked is ["f30", .., "f1", "f2"], "What shows should come first, then what is hidden.");
        some.Header.Focus();
        window.Press(Key.Space);
        Equal("f1,f2", string.Join(',', some.List.Ticked), "The box in the header should clear only the rows that show.");
        some.Search.Text = "";
        window.Render();
        Check(some.List.TickedAway == 0 && some.Words == "2 folders selected" && Parts<CheckBox>(some.Row("Folder 001")).Single().IsChecked == true, "The ticks should still be there when the search is empty again.");
        Equal("Select all folders", AutomationProperties.GetName(some.Header), "The box in the header should have its usual name again.");

        // Another version of a hidden record, and one that is no longer there.
        some.Large.IsOn = true;
        window.Render();
        Equal("f1,f2", string.Join(',', some.List.Ticked), "A filter took the ticks away.");
        Check(some.List.Update(some.All[1] with { Files = 7 }), "The list should know a record that the filter hides.");
        some.Ticks = 0;
        some.All.RemoveAt(2);
        some.Show();
        Check(some.List.Ticked is ["f1"] && some.Ticks == 1, "A record that is gone should lose its tick once, also a hidden one.");
        some.List.SetTicked(["f1", "f110", "f119"]);
        Equal("f110,f119,f1", string.Join(',', some.List.Ticked), "The application should reach hidden records too.");
        some.List.SetItems(some.All);
        Equal(0, some.List.TickedAway, "Records that are all given to show are not hidden.");

        // A range that began while the search hid a ticked record. On its way over that record and back, the record keeps its tick.
        some.Large.IsOn = false;
        some.List.SetTicked(["f1"]);
        some.Search.Text = "Folder 005";
        window.Render();
        some.Row("Folder 005").Focus();
        window.Press(Key.Space);
        some.Search.Text = "";
        window.Render();
        some.Row("Folder 005").Focus();
        for (int i = 0; i < 4; i++) window.Press(Key.Up, with: ModifierKeys.Shift);
        Equal("f0,f1,f3,f4,f5", string.Join(',', some.List.Ticked), "Shift with the arrow should tick the rows on the way.");
        for (int i = 0; i < 2; i++) window.Press(Key.Down, with: ModifierKeys.Shift);
        Equal("f1,f3,f4,f5", string.Join(',', some.List.Ticked), "What was ticked before the range should stay ticked when the range goes back.");
    }

    /// <summary>The panel of a record stays open while the person searches for something else. A filter never changes what they chose.</summary>
    private static void HiddenChoice()
    {
        var some = new Several(120);
        using var window = new Fixture(some.Page, 900, 600);
        var chosen = new List<string>();
        some.List.Chosen += folder => chosen.Add(folder.Id);
        string Marked() => string.Join(',', Parts<ListBoxItem>(some.List).Where(row => row.IsSelected).Select(row => row.DataContext.ToString()));
        window.Click(some.Row("Folder 003"));
        window.Render();
        // The person types into the search. With the keyboard in the list, the row under it would stay in view and move the list.
        some.Search.Focus();
        // One search takes away more than 40 rows, which lays the list out anew, and the other only a few.
        foreach (string search in new[] { "Folder 07", "Folder 00" })
        {
            some.Search.Text = search;
            window.Render();
            if (search == "Folder 07") Check(some.List.ChosenId == "f3" && Marked() == "", $"The search hides the chosen record. {some.List.ChosenId ?? "None"} is chosen and \"{Marked()}\" is marked.");
            some.Search.Text = "";
            window.Render();
            Check(some.List.ChosenId == "f3" && Marked() == "Folder 003", $"After \"{search}\" the row should be marked again, not \"{Marked()}\".");
        }
        some.Search.Text = "Folder 00";
        window.Render();
        some.All.RemoveAll(folder => folder.Id is "f4" or "f5");
        some.Large.IsOn = true;
        window.Render();
        some.Large.IsOn = false;
        window.Render();
        Check(Marked() == "Folder 003" && chosen is ["f3"], $"Only the press should be reported as a choice, not {string.Join(", ", chosen)}, and \"{Marked()}\" is marked.");

        // What the person or the application chooses meanwhile counts from then on.
        some.Search.Text = "Folder 07";
        window.Render();
        window.Click(some.Row("Folder 071"));
        some.Search.Text = "";
        window.Render();
        Check(some.List.ChosenId == "f71" && Marked() == "Folder 071", "The new choice should stay, not the hidden one.");
        some.Search.Text = "Folder 00";
        window.Render();
        some.List.ChosenId = null;
        some.Search.Text = "";
        window.Render();
        Check(some.List.ChosenId is null && Marked() == "", "When the panel closes meanwhile, nothing should be chosen.");
        some.Search.Text = "Folder 07";
        window.Render();
        some.List.ChosenId = "f3";
        Equal("f3", some.List.ChosenId, "The application can choose a record that does not show.");
        some.All.RemoveAll(folder => folder.Id == "f3");
        some.Show();
        Equal<string?>(null, some.List.ChosenId, "A record that is gone cannot be chosen.");
    }

    /// <summary>What is done with the ticked records reaches the hidden ones too. The line warns of them with a sign, and the question before a removal names both numbers.</summary>
    private static void HiddenWarning()
    {
        var some = new Several(120);
        using (var window = new Fixture(some.Page, 900, 600))
        {
            some.List.SetTicked(["f3", "f70", "f111"]);
            window.Render();
            Check(!Parts<StateLabel>(some.Bar).Any(label => label.IsVisible), "Nothing is hidden, so nothing should warn.");
            some.Search.Text = "Folder 0";
            window.Render();
            var warning = Parts<StateLabel>(some.Bar).SingleOrDefault(label => label.IsVisible);
            Check(warning is { State: State.Caution, Label: "1 not shown" } && Parts<Symbol>(warning).Any(sign => sign.IsVisible && sign.Glyph == "warning"), "A hidden record should be a warning with its sign.");
            Equal("3 folders selected, 1 not shown", some.Words, "A screen reader should hear both numbers.");
            some.Search.Text = "";
            window.Render();
            Check(!warning!.IsVisible && some.Words == "3 folders selected", "The warning should go when all of them show again.");
        }
        var (shell, _) = TestShell();
        using var shown = Show(shell);
        foreach (var (hidden, all, says) in ((int, int, string)[])[(1, 3, "1 of them is not shown now."), (2, 3, "2 of them are not shown now."), (3, 3, "None of them is shown now."), (1, 1, "It is not shown now."), (0, 3, "")])
        {
            var question = new ConfirmPanel($"Remove {all} folders?", "Remove", "Their backups stay.", danger: false).NotShown(hidden, all);
            var answer = shell.Ask(question);
            shown.Render();
            var lines = Parts<PanelLine>(question).Where(line => line.IsVisible).ToArray();
            if (says.Length == 0) Check(lines.Length == 0, "The question warned although every record shows.");
            else Check(lines is [{ Glyph: "warning", State: State.Caution } line] && line.Title == says, $"The question should say \"{says}\" with the sign of a warning.");
            shown.Press(Key.Escape);
            shown.Until(() => answer is { IsCompleted: true, Result: false }, "Leaving the question should mean no.");
        }
        Throws<ArgumentOutOfRangeException>(() => new ConfirmPanel("Remove 2 folders?", "Remove", "Their backups stay.").NotShown(3, 2), "More hidden records than records were accepted.");
    }

    private static void OnlyTheTicked()
    {
        var some = new Several(120);
        using var window = new Fixture(some.Page, 900, 600);
        some.List.SetTicked(["f3", "f70", "f111"]);
        some.Search.Text = "Folder 07";
        window.Render();
        string words = Lang.Say("list.onlyTicked");
        // As a screen reader does it, which sends no click.
        window.Toggle(words);
        Equal("003,070,111", some.Rows, "The list should show the ticked records and no others.");
        Check(some.Only.IsChecked == true && some.List.TickedAway == 0 && some.Words == "3 folders selected", "The line should say that the list shows only these.");
        Equal(10, some.List.Items.Count, "What the search found should stay the same for the application.");
        window.Click(Parts<CheckBox>(some.Row("Folder 070")).Single());
        window.Render();
        Check(some.Rows == "003,070,111" && some.List.Ticked is ["f3", "f111"], "A row whose tick is taken away should stay where it is, so the person can take it back.");
        window.Toggle(words);
        Check(some.Rows.StartsWith("070,071", StringComparison.Ordinal) && some.List.TickedAway == 2, "Turned off, the list should show what the search finds.");

        // Whoever types looks for something else.
        window.Toggle(words);
        some.Search.Text = "Folder 01";
        window.Render();
        Check(some.Only.IsChecked == false && some.Rows.StartsWith("010,011", StringComparison.Ordinal), "A search should show what it finds, not only the ticked records.");
        window.Toggle(words);
        some.Large.IsOn = true;
        window.Render();
        Check(some.Only.IsChecked == false, "A filter should show what it lets through, not only the ticked records.");
        some.Large.IsOn = false;

        // The search finds nothing. The ticked records can still be seen, and without them the message is back.
        some.Search.Text = "nothing";
        window.Render();
        EmptyPage? Stands() => Parts<EmptyPage>(some.Page).FirstOrDefault(each => each.IsVisible);
        Check(Stands() is not null && some.HasBar && some.Words == "2 folders selected, 2 not shown", "Without a result the line should still say what is ticked.");
        window.Toggle(words);
        Check(Stands() is null && some.Rows == "003,111", "The ticked records should show in place of the message.");
        some.Show();
        window.Render();
        Check(Stands() is null && some.Rows == "003,111", "A refresh of the application should not end it.");
        window.Invoke(Lang.Say("list.clearTicks"));
        Check(!some.HasBar && some.List.Ticked.Count == 0 && Stands() is not null, "Without a tick the list should show what the search finds again.");

        // A new record is opened by the application, so it has to show.
        some.Search.Text = "";
        some.List.SetTicked(["f3"]);
        window.Toggle(words);
        some.List.ChosenId = "f50";
        window.Render();
        Check(some.List.ChosenId == "f50" && some.Only.IsChecked == false && some.Row("Folder 050").IsVisible, "A record that the application chooses should show.");
        window.Toggle(words);
        some.All.RemoveAll(folder => folder.Id == "f3");
        some.Show();
        window.Render();
        Check(!some.HasBar && some.List.Items.Count == 119 && Parts<ListBoxItem>(some.List).Count() > 5, "When the last ticked record is gone the list should show all others.");
    }

    private static void TheLineOfTicks()
    {
        var done = new List<string>();
        Command Act(string words) => new(words, () => done.Add(words));
        var some = new Several(120, Act("Back up"), Act("Move"), Act("Copy"), new Command("Delete", () => done.Add("Delete")) { IsDanger = true });
        using var window = new Fixture(some.Page, 900, 600);
        Check(!some.HasBar, "Without a tick there should be no line.");
        double top = Top(some.List, some.Page);
        var foot = Parts<TextBlock>(some.Page).First(text => text.Text == "120 folders");

        // The last row that shows goes on showing when the line takes its room.
        var last = Parts<ListBoxItem>(some.List).Last(row => Bottom(row, some.Page) < Top(foot, some.Page));
        last.Focus();
        window.Heard();
        window.Press(Key.Space);
        window.Render();
        Check(some.HasBar && Near(Top(some.List, some.Page), top), "The line moved the list.");
        Check(Bottom(last, some.Page) <= Top(foot, some.Page) + 1 && Bottom(foot, some.Page) <= Top(some.Bar, some.Page) + 1 && Bottom(some.Bar, some.Page) <= some.Page.ActualHeight,
            $"The ticked row ends at {Bottom(last, some.Page):0}, the foot is from {Top(foot, some.Page):0} to {Bottom(foot, some.Page):0} and the line begins at {Top(some.Bar, some.Page):0}.");
        window.Press(Key.Down);
        window.Press(Key.Space);
        window.Press(Key.Down);
        window.Press(Key.Space);
        string? ticked = (Keyboard.FocusedElement as ListBoxItem)?.DataContext.ToString();
        window.Wait(TimeSpan.FromMilliseconds(700));
        Equal("3 folders selected", string.Join('|', window.Heard()), "Several ticks after each other should be counted aloud once.");

        // From the row to its commands with Tab.
        for (int i = 0; i < 8 && !some.Bar.IsKeyboardFocusWithin; i++) window.Press(Key.Tab);
        Check(some.Bar.IsKeyboardFocusWithin, "Tab should lead from the list to the line.");
        Equal("Back up,Move," + Lang.Say("list.more"), string.Join(',', Parts<Button>(some.Bar).Where(button => button.Content is string && AutomationProperties.GetName(button) != Lang.Say("list.clearTicks")).Select(button => button.Content)),
            "Of four commands two should be buttons and the others in the menu.");
        window.Click(some.Button("Move"));
        Equal("Move", string.Join(',', done), "The command did not run.");
        var more = Parts<MenuButton>(some.Bar).Single();
        more.Open();
        window.Render();
        window.Invoke("Delete");
        Equal("Move,Delete", string.Join(',', done), "The command in the menu did not run.");
        Check(some.List.Ticked.Count == 3, "Only the application or the person clears the ticks after the work.");

        var scroll = Parts<ScrollViewer>(some.List).First();
        double place = scroll.VerticalOffset;
        string? On() => (Keyboard.FocusedElement as ListBoxItem)?.DataContext.ToString();
        some.Button(Lang.Say("list.clearTicks")).Focus();
        window.Press(Key.Enter);
        window.Render();
        Check(!some.HasBar && some.List.Ticked.Count == 0, "Clear should take all ticks away.");
        Check(ticked is not null && On() == ticked, $"The keyboard should be on the row that was ticked last, {ticked}, and is on {On() ?? Keyboard.FocusedElement?.ToString()}.");
        Check(Near(scroll.VerticalOffset, place), $"The list moved from {place:0} to {scroll.VerticalOffset:0}, although the person was looking at it.");
        // The person has gone somewhere else in the list meanwhile.
        some.List.SetTicked(["f1"]);
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight / 2);
        window.Render();
        place = scroll.VerticalOffset;
        some.Button(Lang.Say("list.clearTicks")).Focus();
        window.Press(Key.Enter);
        window.Render();
        Check(On() is not null && Near(scroll.VerticalOffset, place), $"The list moved from {place:0} to {scroll.VerticalOffset:0} to give the keyboard to {On() ?? "nobody"}.");
        scroll.ScrollToVerticalOffset(0);
        window.Render();
        Check(Near(Bottom(foot, some.Page), some.Page.ActualHeight - 8) || Bottom(foot, some.Page) > some.Page.ActualHeight - 16, "The foot should be at the lower edge again.");

        // The same with nothing in the list.
        some.List.SetTicked(["f1"]);
        some.Search.Text = "nothing";
        window.Render();
        some.Button(Lang.Say("list.clearTicks")).Focus();
        window.Press(Key.Enter);
        Check(!some.HasBar && some.Page.IsKeyboardFocusWithin && Keyboard.FocusedElement is UIElement { IsVisible: true }, "The keyboard should stay on the page, not on " + Keyboard.FocusedElement + ".");
        // All rows are ticked, so there is nothing else to leave out.
        some.Search.Text = "";
        some.List.SetTicked(some.All.Select(folder => folder.Id));
        window.Render();
        Check(!some.Only.IsVisible, "When everything is ticked, showing only these would change nothing.");
    }

    /// <summary>The line comes and goes in every size of the window and of the text, and nothing else on the page moves.</summary>
    private static void TheLineAtEverySize()
    {
        var faults = new List<string>();
        Theme.Follow(app.Resources, Appearance.Light);
        try
        {
            foreach (int count in (int[])[400, 12])
            foreach (double text in (double[])[1, 1.5, 2.25])
                foreach (var size in (Size[])[new(1090, 750), new(480, 700), new(480, 1000), new(760, 480), new(760, 560), new(760, 620)])
                {
                    Theme.TextSize = text;
                    string where = $"{count} rows, {size.Width:0} by {size.Height:0} at {text:P0}";
                    var some = new Several(count, new Command("Back up", () => { }), new Command("Remove from the list", () => { }));
                    using var window = new Fixture(some.Page, size.Width, size.Height);
                    var outer = Parts<ScrollViewer>(some.Page).First();
                    some.Row("Folder 000").Focus();
                    window.Render();
                    double before = Top(some.Row("Folder 001"), some.Page), end = Bottom(some.Row("Folder 000"), some.Page), scrolls = outer.ScrollableHeight, high = some.List.ActualHeight;
                    // As a person ticks it. A row that the program ticks stays where it is, also out of view.
                    window.Press(Key.Space);
                    window.Render();
                    // Nothing moves while the ticked row still shows. Where the line would cover it, or leave no room for the names and one row, the page gives way.
                    bool fits = end <= outer.ActualHeight;
                    if (fits && !Near(before, Top(some.Row("Folder 001"), some.Page))) faults.Add($"{where}: a row moved from {before:0} to {Top(some.Row("Folder 001"), some.Page):0}");
                    if (scrolls < .5 && outer.ScrollableHeight > .5 && high - some.Bar.ActualHeight > 160) faults.Add($"{where}: the whole page began to scroll, with a list of {high:0} and a line of {some.Bar.ActualHeight:0}");
                    if (Hidden(some.Row("Folder 000")) is { Length: > 0 } gone) faults.Add($"{where}: the ticked row {gone}");
                    // Where the line needs the room of the last row, it comes at the end of what scrolls.
                    bool scrollsAlong = outer.IsAncestorOf(some.Bar);
                    if (!scrollsAlong && outer.ActualHeight < 130) faults.Add($"{where}: the line leaves {outer.ActualHeight:0} for the page");
                    if (!scrollsAlong && Bottom(some.Bar, some.Page) > some.Page.ActualHeight + .5 || Right(some.Bar, some.Page) > some.Page.ActualWidth + .5) faults.Add(where + ": the line goes over the edge");
                    foreach (var part in Parts<FrameworkElement>(some.Bar).Where(part => part.IsVisible && part is Button or TextBlock))
                        if (Right(part, some.Bar) > some.Bar.ActualWidth || Bottom(part, some.Bar) > some.Bar.ActualHeight || Left(part, some.Bar) < 0) faults.Add($"{where}: {part} stands outside the line");
                    if (!scrollsAlong && outer.ActualHeight + some.Bar.ActualHeight > some.Page.ActualHeight + .5) faults.Add(where + ": the line covers the page");
                    // The row with the keyboard is never behind the line.
                    some.Row("Folder 000").Focus();
                    for (int i = 0; i < 11; i++) window.Press(Key.Down);
                    window.Render();
                    if (AwayFromKeyboard() is { Length: > 0 } away)
                        faults.Add($"{where}: the row with the keyboard {away}, page {outer.ActualHeight:0}, line {some.Bar.ActualHeight:0}, list {some.List.ActualHeight:0}, {(outer.ScrollableHeight > .5 ? $"page scrolls to {outer.VerticalOffset:0} of {outer.ScrollableHeight:0}" : "list scrolls")}");
                }
            if (IsLowScreen)
            {
                Console.WriteLine($"  A window of 640 to 1040 has no room on this screen of {SystemParameters.WorkArea.Height:0}, so these heights are not tried here.");
                Check(faults.Count == 0, string.Join("; ", faults));
                return;
            }
            // The lowest window in which only the list scrolls, and a line that takes most of that list. Then the page has to give way, or the ticked row is gone.
            bool gaveWay = false;
            foreach (double text in (double[])[1, 1.5])
            {
                Theme.TextSize = text;
                var tall = new Several(400, new Command("Back up all of them now", () => { }), new Command("Move them to another computer", () => { }), new Command("Remove from the list", () => { }));
                using var close = new Fixture(tall.Page, 360, 1040);
                var outer = Parts<ScrollViewer>(tall.Page).First();
                bool Scrolls(int height)
                {
                    close.Window.Height = height;
                    close.Render();
                    return outer.ScrollableHeight > .5;
                }
                int lowest = 1040;
                while (lowest > 300 && !Scrolls(lowest - 10)) lowest -= 10;
                for (int height = lowest; height < lowest + 60; height += 20)
                {
                    if (Scrolls(height)) faults.Add($"360 by {height} at {text:P0}: the page scrolls, and it did not in a lower window");
                    tall.Row("Folder 000").Focus();
                    close.Press(Key.Space);
                    close.Render();
                    gaveWay |= outer.ScrollableHeight > .5;
                    if (Hidden(tall.Row("Folder 000")) is { Length: > 0 } gone) faults.Add($"360 by {height} at {text:P0}: the ticked row {gone}, with a line of {tall.Bar.ActualHeight:0} and a list of {tall.List.ActualHeight:0}");
                    close.Press(Key.Space);
                    close.Render();
                }
            }
            if (!gaveWay) faults.Add("the page never gave way to a high line, so this shows nothing");
            Theme.TextSize = 2.25;
            // With the largest text in a narrow window the line is higher than three rows. At some of these heights the page would keep less than one row beside it.
            var narrow = new Several(400, new Command("Back up", () => { }), new Command("Remove from the list", () => { }));
            using var low = new Fixture(narrow.Page, 480, 1040);
            for (int height = 1040; height >= 640; height -= 40)
            {
                low.Window.Height = height;
                low.Render();
                narrow.Row("Folder 000").Focus();
                low.Press(Key.Space);
                low.Render();
                if (Hidden(narrow.Row("Folder 000")) is { Length: > 0 } gone) faults.Add($"400 rows, 480 by {height} at {2.25:P0}: the ticked row {gone}, with a line of {narrow.Bar.ActualHeight:0} and a list of {narrow.List.ActualHeight:0}");
                low.Press(Key.Space);
            }
        }
        finally
        {
            Theme.TextSize = 0;
            Theme.Unfollow(app.Resources);
        }
        Check(faults.Count == 0, string.Join("; ", faults));
    }

    /// <summary>A person can make the window of an application as low as it goes and still have a large text in it. Ticking never takes the last row away, and every button of the line can be reached.</summary>
    private static void TheLineInTheLowestWindow()
    {
        var faults = new List<string>();
        Theme.Follow(app.Resources, Appearance.Light);
        try
        {
            foreach (int count in (int[])[400, 12])
            foreach (double text in (double[])[1.5, 2.25])
            {
                Theme.TextSize = text;
                var some = new Several(count, new Command("Back up", () => { }), new Command("Remove from the list", () => { }));
                var shell = new AppShell("Test");
                shell.AddPage("Folders", () => some.Page);
                shell.AddPage("Backups", () => new ListPage(new Stack(new TextBlock())));
                using var window = Show(shell);
                void Resize(double width, double height)
                {
                    (shell.Width, shell.Height) = (width, height);
                    window.Render();
                }
                Resize(shell.MinWidth, shell.MinHeight);
                string where = $"{count} rows, {shell.ActualWidth:0} by {shell.ActualHeight:0} at {text:P0}, a page of {some.Page.ActualHeight:0}";
                var outer = Parts<ScrollViewer>(some.Page).First();
                var row = some.Row("Folder 001");
                row.BringIntoView();
                window.Render();
                if (Hidden(row) is { Length: > 0 } early) faults.Add($"{where}: before the tick the row {early}");
                double before = Top(row, some.Page);
                some.List.SetTicked(["f1"]);
                window.Render();
                if (!Near(before, Top(row, some.Page))) faults.Add($"{where}: the ticked row moved from {before:0} to {Top(row, some.Page):0}");
                if (Hidden(row) is { Length: > 0 } gone) faults.Add($"{where}: the ticked row {gone}, with a line of {some.Bar.ActualHeight:0}");
                foreach (var button in Parts<System.Windows.Controls.Primitives.ButtonBase>(some.Bar).Where(part => part.IsVisible).ToArray())
                {
                    button.Focus();
                    window.Render();
                    if (!button.IsKeyboardFocused || Hidden(button) is { Length: > 0 }) faults.Add($"{where}: with the keyboard on it, \"{AutomationProperties.GetName(button)}\" {Hidden(button)}");
                }
                // The window grows and shrinks again under the keyboard. The line changes its place, and the button in it keeps the keyboard and shows.
                var held = some.Only;
                held.Focus();
                Resize(Math.Max(1400, shell.MinWidth), 1000);
                if (outer.IsAncestorOf(some.Bar) || !held.IsKeyboardFocused) faults.Add($"{where}: in a high window the line stands {(outer.IsAncestorOf(some.Bar) ? "in" : "below")} the page, and the keyboard is on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}");
                Resize(shell.MinWidth, shell.MinHeight);
                if (!held.IsKeyboardFocused || Hidden(held) is { Length: > 0 }) faults.Add($"{where}: low again, the keyboard is on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}, and its button {Hidden(held)}");
                some.List.SetTicked([]);
                window.Render();
                if (some.HasBar || !some.Page.IsKeyboardFocusWithin) faults.Add(where + ": the line stayed, or the keyboard left the page with it");
                if (some.Page.Selection is { } empty && outer.IsAncestorOf(empty)) faults.Add(where + ": the line is empty and still has its place in what scrolls");
            }
        }
        finally
        {
            Theme.TextSize = 0;
            Theme.Unfollow(app.Resources);
        }
        Check(faults.Count == 0, string.Join("; ", faults));
    }
}
