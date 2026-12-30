using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Jsy.Desktop;

/// <summary>Ways to act and to look that people had before: a main action with its others, the earlier choice of a file, symbols in a row, values below it, and a list that changes while somebody works in it.</summary>
internal static partial class LiveChecks
{
    private static void SplitButtons()
    {
        List<string> done = [];
        Command Act(string words, string glyph = "") => new(words, () => done.Add(words), glyph);
        Command save = Act("Save"), copy = Act("Save a copy", "copy"), zip = Act("Save as ZIP");
        var split = new SplitButton(save, [copy, null, zip], Jsy.Desktop.Look.Main);
        var pair = SplitButton.Pair(Act("Open"), Act("Open the folder", "openFolder"));
        using var window = new Fixture(new StackPanel { Children = { split, pair } });
        var arrow = Parts<MenuButton>(split).Single();
        window.Click(split.Main);
        window.Render();
        Equal("Save", string.Join(',', done), "One press on the words should do the usual thing.");
        Check(Near(Top(split.Main, split), Top(arrow, split)) && Near(split.Main.ActualHeight, arrow.ActualHeight) && Left(arrow, split) - split.Main.ActualWidth is > .5 and < 1.6 && arrow.ActualWidth >= 35, "The two parts should stand in one frame.");
        Equal(1, Parts<Symbol>(arrow).Count(symbol => symbol.IsVisible), "The arrow should show once.");
        Equal(Lang.Say("split.others", "Save"), AutomationProperties.GetName(arrow), "The arrow has no name that says what it belongs to.");

        // The menu from the words with the keyboard, and with one press on the arrow.
        split.Main.Focus();
        window.Press(Key.F4);
        window.Until(() => arrow.IsOpen, "F4 on the words should open the menu.");
        Equal("Save a copy,Save as ZIP", string.Join(',', OpenMenu()!.Items.OfType<MenuItem>().Where(item => item.IsVisible).Select(AutomationProperties.GetName)), "The menu does not have the other ways.");
        window.Press(Key.Escape);
        window.Until(() => !arrow.IsOpen, "Escape should close the menu.");
        window.Click(arrow);
        window.Until(() => arrow.IsOpen, "A press on the arrow should open the menu.");
        window.Click(OpenMenu()!.Items.OfType<MenuItem>().First());
        window.Render();
        Equal("Save,Save a copy", string.Join(',', done), "The other way did not run.");

        // What is not possible now goes, and the rest keeps its frame.
        arrow.Focus();
        (copy.IsHidden, zip.IsHidden) = (true, true);
        window.Render();
        Check(!arrow.IsVisible && split.Main.IsKeyboardFocused, "Without another way the arrow should go, and the keyboard to the words.");
        copy.IsHidden = false;
        window.Render();
        Check(arrow.IsVisible, "The arrow should be there again.");
        save.IsHidden = true;
        window.Render();
        Check(!split.IsVisible, "Without its main action the whole button should go.");

        // In a window of its own that closes again, because it stands before the first one. Two parts with a line of their own share one between them. It goes when neither can be pressed, and the edge comes back when a part is alone.
        var quick = Act("Look at it", "details");
        var other = Act("Look later");
        var usual = new SplitButton(quick, [other]);
        using (var apart = new Fixture(new StackPanel { Children = { usual, SplitButton.Pair(new Command("Open", () => { }) { Off = "Not now." }, new Command("Open the folder", () => { }, "openFolder") { Off = "Not now." }) } }))
        {
            Border[] Seams(Fixture of) => [.. Parts<SplitButton>(of.Window).SelectMany(part => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(part)).Select(at => VisualTreeHelper.GetChild(part, at)).OfType<Border>()).Where(seam => seam.IsVisible)];
            var beside = Parts<MenuButton>(usual).Single();
            InEveryTheme(apart, mode => Check(Seams(apart) is [var seam] && seam.Background == Colour("button-line") && Near(seam.ActualWidth, 1) && Near(Left(seam, usual), usual.Main.ActualWidth) && Near(Left(beside, usual), usual.Main.ActualWidth + 1)
                && usual.Main.BorderThickness.Right == 0 && beside.BorderThickness.Left == 0, $"One line should stand between the two parts in {mode}."));
            Equal(1, Seams(window).Length, "The main look has no line of its own, so it needs none between its parts.");
            quick.Off = "Not now.";
            apart.Render();
            Check(!usual.Main.IsEnabled && Seams(apart).Length == 1, "The line should stay as the edge of the part that can still be pressed.");
            quick.Off = "";
            other.IsHidden = true;
            apart.Render();
            Check(Seams(apart).Length == 0 && usual.Main.BorderThickness.Right == 1, "A part that stands alone should have its whole edge.");
        }

        var second = Parts<Button>(pair).Single(button => button != pair.Main);
        window.Click(second);
        window.Render();
        Check(done[^1] == "Open the folder" && AutomationProperties.GetName(second) == "Open the folder" && second.ToolTip is not null, "The second action of a pair needs one press and a name.");
        Throws<ArgumentException>(() => SplitButton.Pair(Act("Open"), Act("Without a symbol")), "A pair without a symbol for the second action should be refused.");
    }

    private static void EarlierChoice() => InFolder(folder =>
    {
        string[] paths = [.. new[] { "first.pem", "second.pem", "third.pem" }.Select(name => Path.Combine(folder, name))];
        foreach (string path in paths) File.WriteAllText(path, "key");
        var field = new PathField("_Key", PathMode.File, "test.earlier", new FileKind("Keys", "pem")) { KeepsEarlier = true };
        var plain = new PathField("_Other", PathMode.File, "test.plain");
        using var window = new Fixture(new StackPanel { Children = { field, plain } }, 900, 500);
        Button? Back(PathField of) => Parts<Button>(of).FirstOrDefault(button => button.IsVisible && button.Content as string == Lang.Say("path.back"));
        // The line has the whole path, or its end when there is no room.
        bool Shows(string path) => Parts<TextBlock>(field).Any(text => text.IsVisible && new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text.EndsWith(Path.GetFileName(path), StringComparison.Ordinal));
        void Choose(PathField of, string path)
        {
            of.Value = path;
            window.Until(() => of.IsGood, path + " should be good.");
            window.Render();
        }
        Choose(field, paths[0]);
        Check(Back(field) is null && field.Earlier.Count == 0, "There is nothing before the first choice.");
        Choose(field, paths[1]);
        Check(Back(field) is not null && field.Earlier.SequenceEqual([paths[0]]) && Shows(paths[0]), "The choice before should show with its path.");
        window.Click(Back(field)!);
        window.Until(() => field.IsGood && field.Value == paths[0], "One press should bring the first file back.");
        window.Render();
        Check(field.Editor.IsKeyboardFocused && field.Earlier.SequenceEqual([paths[1]]), "After that the other one is the earlier choice, and the keyboard is in the field.");

        // Words on the way to a path are no choice, and a field that was cleared by mistake gives its file back.
        field.Editor.SelectAll();
        foreach (var key in (Key[])[Key.A, Key.B, Key.C]) window.Press(key);
        window.Render();
        Check(field.Earlier.SequenceEqual([paths[0]]), "Over typed words the last good file should come back, not " + string.Join(',', field.Earlier) + ".");
        // Two files that are there, and the first one was only typed on the way to the second.
        foreach (string path in paths[1..])
        {
            field.Editor.Text = path;
            window.Until(() => field.IsGood && field.Value == path, path + " should be good.");
        }
        Check(field.Earlier.SequenceEqual([paths[0]]), "A file that was only typed on the way to another is no choice, so the field should not offer " + string.Join(',', field.Earlier) + ".");
        field.Value = "";
        window.Render();
        Check(field.Earlier.SequenceEqual([paths[0]]) && Back(field) is not null, "An emptied field should still offer its file.");
        window.Click(Back(field)!);
        window.Until(() => field.IsGood && field.Value == paths[0], "The file did not come back into the empty field.");

        field.Earlier = [paths[2]];
        window.Render();
        Check(Shows(paths[2]), "A choice from another day should show.");
        field.Earlier = [];
        window.Render();
        Check(Back(field) is null, "What was forgotten should not show.");
        Choose(plain, paths[0]);
        Choose(plain, paths[1]);
        Check(Back(plain) is null, "Without being asked a field keeps no earlier choice.");
    });

    private static void SymbolsInRows()
    {
        List<string> done = [];
        TaskCompletionSource? work = null;
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Name", folder => new RecordTitle("folder", folder.Name));
        list.AddActions(
            new RowAction<Folder>("retry", "Check now", async folder => { work = new(); await work.Task; done.Add("check " + folder.Name); }) { Shows = folder => folder.Files != 1 },
            new RowAction<Folder>("openFolder", "Open the folder", folder => done.Add("open " + folder.Name)) { Off = folder => folder.Files == 2 ? "The disk is away." : null }).HideBelow = 400;
        list.AddMenu(folder => "More for " + folder.Name, _ => [new Command("Details", () => { })]);
        int chosen = 0;
        list.Chosen += _ => chosen++;
        list.SetItems(Folders(4));
        using var window = new Fixture(list, 640, 460);
        Button? Of(string words, int row) => Parts<Button>(list).FirstOrDefault(button => button.IsVisible && AutomationProperties.GetName(button) == $"{words} · Folder {row:000}");
        Check(Of("Check now", 0) is not null && Of("Open the folder", 0) is not null, "A screen reader can't tell the symbols of the rows apart: " + string.Join(", ", Parts<Button>(list).Select(AutomationProperties.GetName)));
        window.Click(Of("Open the folder", 0)!);
        window.Render();
        Check(done.SequenceEqual(["open Folder 000"]) && chosen == 0, "A press on a symbol should do its work and nothing else.");
        Check(Of("Check now", 1) is null && Near(Left(Of("Open the folder", 1)!, list), Left(Of("Open the folder", 0)!, list)), "A missing symbol should leave its place, so the others stand below each other.");
        Check(Of("Open the folder", 2) is { IsEnabled: false } off && off.ToolTip?.ToString()?.Contains("The disk is away.") == true, "A symbol that is not possible should say why.");
        window.Click(Of("Check now", 3)!);
        window.Render();
        list.Update(new Folder("f3", "Folder 003", 30));
        window.Render();
        Check(Of("Check now", 3) is BusyButton { IsBusy: true }, "A record that changes should still show the work of its symbol.");
        work!.SetResult();
        window.Until(() => done.Contains("check Folder 003"), "The work did not end.");

        // Without room for them they are in the menu, so nothing is lost.
        window.Window.Width = 380;
        window.Render();
        Check(Of("Open the folder", 0) is null, "Below its width the column should be hidden.");
        var menu = Parts<MenuButton>(list).First(button => button.IsVisible);
        window.Click(menu);
        window.Until(() => menu.IsOpen, "The menu of the row did not open.");
        Equal("Check now,Open the folder,Details", string.Join(',', OpenMenu()!.Items.OfType<MenuItem>().Where(item => item.IsVisible).Select(AutomationProperties.GetName)), "The menu should have what the narrow row can't show.");
        window.Press(Key.Escape);
    }

    private static void ValuesBelowTheRow()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Name", folder => new RecordTitle("folder", folder.Name));
        list.AddText("Files", folder => folder.Files + " files").StackBelow = 500;
        list.SetItems(Folders(300));
        using var window = new Fixture(list, 760, 460);
        ListBoxItem First() => Parts<ListBoxItem>(list).First(row => row.DataContext.ToString() == "Folder 000");
        TextBlock Value() => Parts<TextBlock>(First()).Single(text => text.Text == "0 files");
        TextBlock Title() => Parts<TextBlock>(First()).First(text => text.IsVisible && text.Text == "Folder 000");
        double usual = First().ActualHeight;
        Check(Near(Top(Value(), First()) + Value().ActualHeight / 2, Top(Title(), First()) + Title().ActualHeight / 2), "With room the value should stand beside the name.");
        Check(Value().IsVisible && !Parts<TextBlock>(First()).Any(text => text.IsVisible && text.Text == "Files"), "With room the value stands in its column.");
        window.Window.Width = 420;
        window.Render();
        double end = Top(Title(), First()) + Title().ActualHeight, from = Top(Value(), First());
        Check(Value().IsVisible && from >= end && First().ActualHeight >= from + Value().ActualHeight && First().ActualHeight > usual,
            $"Without room the value should stand below the name, and the row should have the room for it. The name ends at {end:0.#}, the value begins at {from:0.#} and is {Value().ActualHeight:0.#} high, the row was {usual:0.#} high and is {First().ActualHeight:0.#}.");
        Check(Parts<TextBlock>(First()).Any(text => text.IsVisible && text.Text == "Files"), "Below the row the value needs the name of its column.");
        Check(!Parts<TextBlock>(list).Any(text => text.IsVisible && text.Text == "Files" && Up<ListBoxItem>(text) is null), "The name should not stand above the list too.");
        // The handle belongs to this thread, and a screen reader asks from another one.
        nint handle = new System.Windows.Interop.WindowInteropHelper(window.Window).Handle;
        string read = string.Join(" | ", window.Client(() => AutomationElement.FromHandle(handle)
            .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ListItem)).Cast<AutomationElement>().Take(2).Select(row => row.Current.Name + " " + row.Current.ItemStatus).ToArray()));
        Check(read.Contains("Files 0 files"), $"A screen reader should hear the value with the name of its column, not \"{read}\".");
        window.Window.Width = 760;
        window.Render();
        Check(Near(First().ActualHeight, usual), "With room again the row should be as high as before.");
    }

    /// <summary>The same values stand below each other in all rows, so a person can compare them.</summary>
    private static void ValuesInLine()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Name", folder => new RecordTitle("folder", folder.Name));
        var load = list.AddNumber("Load", folder => folder.Files == 2 ? "" : folder.Files == 1 ? "100 %" : folder.Files + " %");
        var seen = list.AddText("Seen", folder => folder.Files == 3 ? "a very long time ago" : "today");
        (load.StackBelow, seen.StackBelow) = (500, 500);
        load.FitTo("100 %");
        seen.FitTo("yesterday");
        list.SetItems(Folders(6));
        using var window = new Fixture(list, 440, 460);
        ListBoxItem Row(int number) => Parts<ListBoxItem>(list).First(row => row.DataContext.ToString() == $"Folder {number:000}");
        TextBlock? Shown(int number, string words) => Parts<TextBlock>(Row(number)).SingleOrDefault(text => text.IsVisible && text.Text == words);
        double[] begins = [.. Enumerable.Range(0, 6).Select(number => Left(Shown(number, "Seen")!, list))];
        Check(begins.All(left => Near(left, begins[0])), $"The second value should begin at one place in all rows, not at {string.Join(", ", begins.Select(left => left.ToString("0.#")))}.");
        double End(int number, string words) => Left(Shown(number, words)!, list) + Shown(number, words)!.ActualWidth;
        Check(Near(End(0, "0 %"), End(1, "100 %")), $"The amounts should end at one place, not at {End(0, "0 %"):0.#} and {End(1, "100 %"):0.#}.");
        Check(Shown(2, "Load") is null && Shown(1, "Load") is not null, "A record without a value should not show the name of it.");
        // The same words in a text of its own with all the room it wants.
        var whole = Shown(3, "a very long time ago")!;
        var alone = new TextBlock { Text = whole.Text, FontFamily = whole.FontFamily, FontSize = whole.FontSize, FontWeight = whole.FontWeight };
        TextOptions.SetTextFormattingMode(alone, TextOptions.GetTextFormattingMode(whole));
        alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Check(whole.ActualWidth >= alone.DesiredSize.Width - 1 && Near(whole.ActualHeight, Shown(1, "today")!.ActualHeight),
            $"A value that is longer than the samples should still show in full and in one line. It is {whole.ActualWidth:0.#} by {whole.ActualHeight:0.#} and wants {alone.DesiredSize.Width:0.#} by {alone.DesiredSize.Height:0.#}.");
    }

    /// <summary>Every row has its own answer. It stays while the list is searched, scrolled and made narrow, and nothing changes it by accident.</summary>
    private static void AnswerInEveryRow()
    {
        Dictionary<string, string> answers = new() { ["f4"] = "nothing that is offered" };
        int chosen = 0;
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddColumn("Name", folder => new RecordTitle("folder", folder.Name));
        // The record f3 takes no other answer.
        var choice = list.AddChoice("When it is there", folder => answers.GetValueOrDefault(folder.Id, "both"), (folder, answer) => { if (folder.Id != "f3") answers[folder.Id] = answer; }, ("both", "Keep both"), ("skip", "Leave it out"), ("replace", "Replace"));
        choice.StackBelow = 500;
        list.Chosen += _ => chosen++;
        var all = Folders(1000);
        list.SetItems(all);
        using var window = new Fixture(list, 760, 460);
        var body = Parts<ListBox>(list).Single();
        ComboBox Box(string name) => Parts<ComboBox>(Parts<ListBoxItem>(body).First(row => row.DataContext?.ToString() == name)).Single();
        string Says(string name) => Box(name).SelectedItem as string ?? "nothing";
        Check(Says("Folder 000") == "Keep both" && Says("Folder 004") == "nothing", "A row should show its answer, and none when that is not one of them.");
        Equal("When it is there · Folder 001", AutomationProperties.GetName(Box("Folder 001")), "The drop-down does not say which record it is about.");
        Check(Near(Box("Folder 000").ActualWidth, Box("Folder 004").ActualWidth) && Box("Folder 000").ActualWidth is > 90 and < 260, "All drop-downs should be as wide as their longest answer.");

        // With the pointer and with the keyboard.
        window.Click(Box("Folder 001"));
        window.Until(() => Box("Folder 001").IsDropDownOpen, "A press should open the answers.");
        window.Press(Key.Down);
        window.Press(Key.Enter);
        window.Until(() => !Box("Folder 001").IsDropDownOpen && answers.GetValueOrDefault("f1") == "skip", "The answer from the open list was not kept.");
        window.Press(Key.Down);
        Equal("replace", answers["f1"], "An arrow key should change the answer of the row with the keyboard.");
        Check(chosen == 0 && list.ChosenId is null && list.Ticked.Count == 0, "An answer should neither choose nor tick its row.");
        Box("Folder 003").Focus();
        window.Press(Key.Down);
        Equal("Keep both", Says("Folder 003"), "After an answer that the application does not take, the row should show the old one.");

        // The wheel scrolls the list, also with the pointer over the answer and the keyboard in it.
        Box("Folder 001").Focus();
        var scroll = Parts<ScrollViewer>(body).First();
        window.Wheel(Box("Folder 001"), -1);
        Equal("replace", answers["f1"], "The wheel should not change an answer.");
        window.Wheel(Box("Folder 001"), 1);
        Check(scroll.VerticalOffset > 0 && answers["f1"] == "replace", $"The wheel over an answer should scroll the list. It stands at {scroll.VerticalOffset:0.#}.");
        scroll.ScrollToEnd();
        window.Render();
        Check(Parts<ComboBox>(body).Count() < 60, "Only the rows in view should have a drop-down.");
        scroll.ScrollToTop();
        window.Render();
        Equal("Replace", Says("Folder 001"), "The answer should be there again after scrolling.");
        list.SetItems(all, folder => folder.Id is "f1" or "f2");
        window.Render();
        Check(Says("Folder 001") == "Replace" && Says("Folder 002") == "Keep both", "The answers should stay while the list is searched.");

        // One answer for all.
        foreach (var folder in all)
        {
            answers[folder.Id] = "skip";
            list.Update(folder);
        }
        list.SetItems(all);
        window.Render();
        Check(Says("Folder 000") == "Leave it out" && Says("Folder 001") == "Leave it out" && Says("Folder 004") == "Leave it out", "The rows should show an answer that was given to all.");
        nint handle = new System.Windows.Interop.WindowInteropHelper(window.Window).Handle;
        string read = window.Client(() => AutomationElement.FromHandle(handle).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ListItem)).Current.Name);
        Check(read.Contains("Leave it out", StringComparison.Ordinal), $"A screen reader should hear the answer with the row, not \"{read}\".");

        // Without room for a column the answer stands below the name and still works.
        window.Window.Width = 420;
        window.Render();
        var below = Box("Folder 000");
        Check(below.IsVisible && Near(below.ActualWidth, Box("Folder 001").ActualWidth) && Top(below, list) > Top(Parts<RecordTitle>(Parts<ListBoxItem>(body).First()).First(), list) + 12, "In a narrow list the answers should stand below the names, equally wide.");
        below.Focus();
        window.Press(Key.Down);
        Equal("replace", answers["f0"], "An answer below the name should still change.");
        Throws<ArgumentException>(() => list.AddChoice("One", folder => 1, (_, _) => { }, (1, "Only")), "A choice of one should be refused.");
    }

    /// <summary>Each of several disks needs two values: the line with a tick takes a pair of fields.</summary>
    private static void TwoValuesForEach()
    {
        PanelLine Disk(string name, out CheckBox tick, out ComboBox linux, out TextBox folder)
        {
            tick = Choice.Tick(name);
            linux = new ComboBox { ItemsSource = (string[])["Ubuntu", "Debian"], SelectedIndex = 0 };
            folder = new TextBox { Text = "/mnt/" + name.ToLowerInvariant() };
            return new PanelLine(tick, "48 GB", new FieldPair(new Field("Linux", linux), new Field("Folder", folder), threshold: 280));
        }
        PanelLine data = Disk("Data", out var one, out var first, out var firstFolder), photos = Disk("Photos", out var two, out var second, out var secondFolder);
        using var window = new Fixture(new StackPanel { Children = { data, photos } }, 440, 460);
        Check(!first.IsVisible && !second.IsVisible, "A disk without its tick should ask for nothing.");
        window.Click(one);
        window.Click(two);
        window.Render();
        Check(new FrameworkElement[] { first, firstFolder, second, secondFolder }.All(part => part.IsVisible), "A ticked disk should show both of its values.");
        Check(Near(Top(first, data), Top(firstFolder, data)) && Left(firstFolder, data) > Left(first, data) + first.ActualWidth && first.ActualWidth > 120, "With room the two values should stand beside each other.");
        second.SelectedIndex = 1;
        secondFolder.Text = "/mnt/other";
        window.Click(two);
        window.Render();
        Check(!second.IsVisible && first.IsVisible, "Only the disk without its tick should lose its fields.");
        window.Click(two);
        window.Render();
        Check(second.SelectedIndex == 1 && secondFolder.Text == "/mnt/other" && first.SelectedIndex == 0 && firstFolder.Text == "/mnt/data", "Each disk should keep its own two values.");
        nint handle = new System.Windows.Interop.WindowInteropHelper(window.Window).Handle;
        string groups = string.Join(", ", window.Client(() => AutomationElement.FromHandle(handle).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Edit)).Cast<AutomationElement>()
            .Select(edit => { var up = TreeWalker.ControlViewWalker.GetParent(edit); while (up is not null && up.Current.ControlType != System.Windows.Automation.ControlType.Group) up = TreeWalker.ControlViewWalker.GetParent(up); return (up?.Current.Name ?? "no group") + ": " + edit.Current.Name; }).ToArray()));
        Equal("Data: Folder, Photos: Folder", groups, "Two fields with the same name need the name of their disk.");
        window.Window.Width = 300;
        window.Render();
        Check(Top(firstFolder, data) >= Top(first, data) + first.ActualHeight && Near(Left(firstFolder, data), Left(first, data)), "Without room the second value should stand below the first.");
    }

    /// <summary>The person lets the part that runs be finished, or stops at once. The result says what is finished.</summary>
    private static void TwoWaysToStop()
    {
        string[] names = ["Documents", "Photos", "Music"];
        TaskCompletionSource[] gates = [new(), new(), new()];
        var job = new Job("Copy three folders", async (job, stop) =>
        {
            for (int i = 0; i < names.Length; i++)
            {
                int now = i;
                job.StopHereIfAsked();
                job.StopLaterWords = i < names.Length - 1 ? "Stop after " + names[i] : "";
                await job.AddStep(names[i]).Run(() => gates[now].Task.WaitAsync(stop));
            }
        }) { StopWords = "Stop now", StopEffect = "What was copied of this folder is deleted.", DoneWords = "All are copied." };
        foreach (string name in names) job.AddStep(name);
        var view = new JobView(job);
        Button later = view.StopLaterButton(), stop = view.StopButton();
        using var window = new Fixture(new StackPanel { Children = { view, later, stop } }, 460);
        bool Shows(string words) => Parts<TextBlock>(view).Any(text => text.IsVisible && text.Text == words);
        string soon = Lang.Say("job.later"), effect = Lang.Say("job.effect", "Stop now", "What was copied of this folder is deleted.");
        Check(!later.IsVisible && !stop.IsVisible && !Shows(effect), "Before the start there is nothing to stop.");
        job.Start();
        window.Until(() => later.IsVisible && later.Content as string == "Stop after Documents" && stop.IsVisible, "The second way to stop should say after which part.");
        window.Render();
        Check(Shows(effect), "It should say what becomes of the part that runs before anybody presses.");

        // The wish can be taken back, and the work goes on meanwhile.
        window.Click(later);
        window.Until(() => job.StopsLater && later.Content as string == Lang.Say("job.dontstop") && Shows(soon), "After the press it should say when the work stops, and offer the way back.");
        Check(job.State == JobState.Running && stop.IsVisible, "The part that runs goes on, and stopping now stays possible.");
        window.Click(later);
        window.Until(() => !job.StopsLater && later.Content as string == "Stop after Documents" && !Shows(soon), "A second press should take the wish back.");
        gates[0].SetResult();
        window.Until(() => job.Steps[1].State == StepState.Running && later.Content as string == "Stop after Photos", "Without the wish the next part should begin.");

        window.Click(later);
        window.Until(() => job.StopsLater, "The wish does not arrive.");
        gates[1].SetResult();
        window.Until(() => ShowsEnd(view) || job.Steps[2].State == StepState.Running, "The second part does not end.");
        window.Render();
        Equal("Stopped, Complete, Complete, NotRun", string.Join(", ", (string[])[job.State.ToString(), .. job.Steps.Select(step => step.State.ToString())]), "The work should end after the part that ran, with that part finished.");
        Equal("Stopped. Finished: Documents, Photos. Not finished: Music.", job.Result, "The result should name what is finished and what is not.");
        Check(!later.IsVisible && !stop.IsVisible && !Shows(effect) && !Shows(soon) && Shows(job.Result), "After the end only the result should show.");

        // Once more: the last part has nothing after it, and stopping now breaks it off.
        job.Start();
        window.Until(() => job.Steps[2].State == StepState.Running && !later.IsVisible && stop.IsVisible, "In the last part only stopping now is left.");
        Check(!job.StopsLater, "The wish belongs to the attempt before.");
        job.StopLater();
        Check(!job.StopsLater, "Without another part there is nothing to stop later.");
        window.Click(stop);
        window.Until(() => !job.IsActive, "Stopping now does not end the work.");
        Check(job.State == JobState.Stopped && job.Steps[2].State == StepState.Cancelled && job.Result.EndsWith("Not finished: Music.", StringComparison.Ordinal), "Stopping now should break off the part that runs, and say so.");
        gates[2].SetResult();
        job.Start();
        window.Until(() => job.State == JobState.Done, "The third attempt should finish the rest.");
        Equal("All are copied.", job.Result, "The end says another result.");
    }

    /// <summary>Some work can be stopped only until it changes something. The button goes at that moment, a press that came in time counts, and a later one does nothing.</summary>
    private static void StopEnds()
    {
        const string why = "The disk is being changed. This has to finish.", unchanged = "Nothing was changed yet.";
        bool breaks = false;
        TaskCompletionSource check = new(), write = new();
        Job New() => new("Restore the disk", async (job, stop) =>
        {
            await job.AddStep("Check the backup").Run(() => check.Task.WaitAsync(stop));
            job.MustFinish(why);
            await job.AddStep("Write the disk").Run(async () =>
            {
                job.Say("Block 1 of 9");
                await write.Task;
                if (breaks) throw new IOException("The disk does not answer.");
            });
        }) { StopWords = "Stop restoring", StopEffect = unchanged, DoneWords = "The disk is restored." };
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var first = New();
        var view = new JobView(first);
        var row = new RowState();
        row.Follow(first);
        var stop = view.StopButton();
        var panel = new SidePanel { Title = "Restore", Body = new StackPanel { Children = { view, row } } };
        panel.SetButtons(stop);
        shell.Open(panel);
        shell.Jobs.Start(first);
        bool Shows(string words) => Parts<TextBlock>(view).Any(text => text.IsVisible && text.Text.Contains(words, StringComparison.Ordinal));
        window.Until(() => stop.IsVisible && row.StopText.Length > 0 && Shows(unchanged), "Before the change it can be stopped, and it says what that does.");
        stop.Focus();
        check.SetResult();
        window.Until(() => first.Steps.Count > 1 && first.Steps[1].State == StepState.Running && !stop.IsVisible, "The button should go when the disk is changed.");
        window.Until(() => Shows(why) && Shows("Block 1 of 9"), "The person should read why the button is gone.");
        Check(!Shows(unchanged) && row.StopText.Length == 0, "Something still offers to stop the work.");
        Check(view.IsKeyboardFocusWithin, "With its button gone, the keyboard should stay at the work.");
        string[] heard = window.Heard();
        Equal(1, heard.Count(words => words == why), $"The reason should be read out once. Heard: {string.Join(", ", heard)}.");
        first.Stop();
        Equal(JobState.Running, first.State, "A press that comes too late should do nothing.");
        // The next message of the work replaces the one before, but not the reason.
        for (int block = 2; block <= 9; block++)
        {
            first.Say($"Block {block} of 9");
            window.Until(() => Shows($"Block {block} of 9"), $"The work says something new, and nobody sees block {block}.");
            Check(Shows(why), $"The reason went away when the work said something new, at block {block}.");
        }
        first.AddStep("Check the disk");
        window.Until(() => Shows("Check the disk"), "The new step does not show.");
        Check(Shows(why), "The reason went away with a new step.");
        Check(!window.Heard().Contains(why), "The reason was read out again.");
        write.SetResult();
        window.Until(() => first.State == JobState.Done, "The work does not end.");
        window.Until(() => Shows("The disk is restored."), "The result does not show.");
        Check(!Shows(why) && first.MustFinishWords.Length == 0, "The work is over, and its page still says that it has to finish.");

        // It fails after the change began. The next attempt can be stopped again, until it comes to the same step.
        (check, write, breaks) = (new(), new(), true);
        var third = New();
        view = new JobView(third);
        var again = view.StopButton();
        panel.Body = new StackPanel { Children = { view, again } };
        shell.Jobs.Start(third);
        check.SetResult();
        window.Until(() => Shows(why) && !again.IsVisible, "The reason should show again.");
        write.SetResult();
        window.Until(() => third.State == JobState.Failed && Shows("The disk does not answer."), "The failure does not show.");
        Check(!Shows(why), "The work failed, and its page still says that it has to finish.");
        (check, write, breaks) = (new(), new(), false);
        // The first step is done, so this attempt comes to the change at once. A part that can be stopped again takes the reason away.
        _ = third.Retry();
        window.Until(() => Shows(why) && !again.IsVisible, "The second attempt should say it too.");
        third.StopWords = "Stop here";
        window.Until(() => again.IsVisible && !Shows(why), "With the button back, the reason has nothing more to say.");
        write.SetResult();
        window.Until(() => third.State == JobState.Done, "The third work does not end.");
        shell.ClosePanel();

        // The same moment while the window asks what becomes of the work.
        (check, write) = (new(), new());
        var second = New();
        shell.Jobs.Start(second);
        window.Until(() => second.State == JobState.Running, "The second work does not start.");
        shell.Close();
        window.Render();
        Check(window.Find("Stop restoring and close", ControlType.Button) is { Enabled: true }, "The question should offer to stop the work.");
        Check(Reads(Lang.Say("leave.message")), "While the work can be stopped, the question should say that closing stops it.");
        Check(Parts<BusyButton>(shell).Single(button => button.IsVisible && button.Content is "Stop restoring and close").Focus(), "The button takes no keyboard.");
        check.SetResult();
        window.Until(() => window.Find("Stop the work and close", ControlType.Button) is { Enabled: false }, "The question still offers to stop it.");
        Check(Reads($"{Lang.Say("leave.fixed", second.Title)} {why}"), "The question should say that the work can't be stopped, and why.");
        Check(!Reads(Lang.Say("leave.message")), "The question still says that closing stops the work.");
        window.Until(() => shell.Panel is { IsKeyboardFocusWithin: true }, "With its button off, the keyboard should stay in the question.");
        window.Invoke("Keep the window open");
        write.SetResult();
        window.Until(() => second.State == JobState.Done, "The second work does not end.");

        bool Reads(string words) => Parts<TextBlock>(shell).Any(text => text.IsVisible && text.Text == words);

        // The press and the change at the same time. Whoever is first wins, and both know it.
        int wrong = 0, pressed = 0, changed = 0;
        for (int round = 0; round < 200; round++)
        {
            // Left to itself the work is always faster, so in every second round it waits until the window says that it stops.
            bool pressFirst = round % 2 == 0, byHand = round % 4 > 1;
            using var together = new Barrier(2);
            using var over = new ManualResetEventSlim();
            var race = new Job("Restore the disk", (job, stop) =>
            {
                together.SignalAndWait();
                if (pressFirst) SpinWait.SpinUntil(() => job.State == JobState.Stopping, 2000);
                bool threw = false;
                if (byHand) job.StopWords = "";
                else
                {
                    try { job.MustFinish(why); }
                    catch (OperationCanceledException) { threw = true; }
                }
                bool stops = job.State == JobState.Stopping;
                if (stops && !stop.IsCancellationRequested || !byHand && stops != threw) Interlocked.Increment(ref wrong);
                if (stops) Interlocked.Increment(ref pressed);
                else Interlocked.Increment(ref changed);
                over.Set();
                return Task.CompletedTask;
            }) { StopWords = "Stop restoring" };
            race.Start();
            together.SignalAndWait();
            race.Stop();
            over.Wait();
        }
        Equal(0, wrong, "The window said that the work stops, and the work did not know it and went on.");
        Check(pressed >= 100 && changed > 0, $"Both orders should have happened: {pressed} times the press was first, {changed} times the change.");
    }

    private const string Placed = "--placed", Moves = "--moves", Forgets = "--forgets";
    private static int windowsPlaced;

    /// <summary>In the program of its own: write where the window is, move it, turn the setting off, and let the window be made again.</summary>
    private static void SayPlace(AppStarted started, AppShell shell, string folder, string[] arguments)
    {
        bool again = ++windowsPlaced > 1;
        void Say() => File.AppendAllText(Path.Combine(folder, "placed"), shell.Place + ";");
        shell.Loaded += (_, _) => shell.Dispatcher.BeginInvoke(() =>
        {
            Say();
            if (again || !arguments.Contains(Moves))
            {
                shell.Quit();
                return;
            }
            (shell.Left, shell.Top, shell.Width, shell.Height) = (40, 50, 820, 560);
            shell.Layout.PanelWidth = 460;
            shell.UpdateLayout();
            if (arguments.Contains(Forgets)) ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(Parts<CheckBox>(shell).Single())).Toggle();
            Say();
            started.LanguageCode = started.LanguageCode == "en" ? "ro" : "en";
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static void PlaceIsKeptOrNot() => InAFolder((folder, begin) =>
    {
        string file = Path.Combine(folder.FullName, "placed");
        string[] Run(params string[] more)
        {
            File.Delete(file);
            Check(begin([Placed, "--no-sign", .. more]).WaitForExit(30_000), "The program did not end.");
            return File.ReadAllText(file).Split(';', StringSplitOptions.RemoveEmptyEntries);
        }
        static string Size(string place)
        {
            int[] numbers = [.. place.Split(' ').Select(int.Parse)];
            return $"{numbers[2] - numbers[0]} x {numbers[3] - numbers[1]}";
        }
        var first = Run(Moves);
        Check(first.Length == 3 && first[0] != first[1], "The window did not move: " + string.Join(" | ", first));
        Equal(first[1], first[2], "The window that is made again in another language should stand where the old one stood.");
        Equal(first[1], Run()[0], "The next start should have the window where it was.");
        var off = Run(Moves, Forgets);
        Equal(off[1], off[2], "Also without the setting the window should stay where it is when it is made again.");
        string stored = File.ReadAllText(Path.Combine(folder.FullName, "settings.json"));
        Check(!stored.Contains(off[1], StringComparison.Ordinal), "The place is still in the settings: " + stored);
        string next = Run()[0];
        Equal(Size(first[0]), Size(next), "Without the setting each start should have the usual size.");
        Check(next.EndsWith(" 460", StringComparison.Ordinal), "The width of the side panel has nothing to do with the window and should stay, not be " + next + ".");
    });

    private static void FactsInColumns()
    {
        var facts = Enumerable.Range(0, 5).Select(i => new Fact("Name " + i, i == 1 ? "A value that needs more than one line in a narrow column" : "Value " + i)).ToArray();
        var grid = new FactGrid(facts);
        using var window = new Fixture(grid, 800, 460);
        Check(Near(Top(facts[0], grid), Top(facts[3], grid)) && Near(Left(facts[4], grid), Left(facts[0], grid)) && Top(facts[4], grid) > Top(facts[0], grid) + 20, "Four facts should share a line, and the fifth begins the next one.");
        Check(Near(facts[0].ActualWidth, facts[2].ActualWidth), "The columns should be equally wide.");
        // A state is a little lower than words, and the second value goes on in a second line. The names still stand in line.
        var state = new Fact("State", new RowState { State = State.Active, Label = "Ready" });
        grid.Children.Add(state);
        window.Render();
        double NameOf(Fact fact) => Top(Parts<TextBlock>(fact).First(), grid);
        Check(Near(NameOf(facts[0]), NameOf(facts[1])) && Near(NameOf(facts[4]), NameOf(state)), $"The names of one line should stand beside each other, not at {NameOf(facts[0]):0.#}, {NameOf(facts[1]):0.#} and at {NameOf(facts[4]):0.#}, {NameOf(state):0.#}.");
        grid.Children.Remove(state);
        window.Window.Width = 260;
        window.Render();
        Check(facts.Zip(facts.Skip(1)).All(pair => Near(Left(pair.First, grid), Left(pair.Second, grid)) && Top(pair.Second, grid) >= Top(pair.First, grid) + pair.First.ActualHeight), "In a narrow place the facts should stand below each other.");
    }

    private static void CardsThatAct()
    {
        List<string> done = [];
        LineButton Way(string words) => new(new Command(words, () => done.Add(words), "add"), "What it does, in some words.");
        LineButton[] ways = [Way("Open"), Way("Create"), Way("Find"), Way("Restore")];
        var cards = new ActionCards(ways);
        using var window = new Fixture(cards, 1100, 460);
        string Lines() => string.Join(',', ways.GroupBy(way => Math.Round(Top(way, cards))).Select(line => line.Count()));
        Equal("4", Lines(), "Four ways should stand beside each other.");
        Check(ways.All(way => Near(way.ActualWidth, ways[0].ActualWidth) && Near(way.ActualHeight, ways[0].ActualHeight)), "All cards should have one size.");
        // There is room for three.
        window.Window.Width = 740;
        window.Render();
        Equal("2,2", Lines(), "Without room for four they should stand two and two, not three and one.");
        window.Click(ways[2]);
        window.Render();
        Equal("Find", string.Join(',', done), "One press should begin at once.");
        Check(ways.All(way => window.Find(AutomationProperties.GetName(way)) is not null || AutomationProperties.GetName(way).Length == 0), "A card has no name.");
    }

    /// <summary>A person searches, ticks and moves with the keyboard while records change, come and go every moment.</summary>
    private static void ListThatChanges()
    {
        var all = Folders(300).ToList();
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddColumn("Name", _ => new RecordTitle("folder"), (cell, folder) => cell.Title = folder.Name).SortBy(folder => folder.Name);
        var files = list.AddNumber("Files", folder => folder.Files.ToString()).SortBy(folder => folder.Files);
        string wanted = "";
        void Refresh() => list.SetItems(all, folder => folder.Name.Contains(wanted));
        Refresh();
        using var window = new Fixture(list, 760, 460);
        ListBoxItem Row(string name) => Parts<ListBoxItem>(list).First(row => row.IsVisible && row.DataContext.ToString() == name);
        Row("Folder 004").Focus();
        window.Press(Key.Space);
        window.Press(Key.Down);
        list.ChosenId = "f5";
        window.Render();
        string[] ticked = [.. list.Ticked];
        for (int round = 0; round < 30; round++)
        {
            // One changes, one far away goes, a new one comes, and in some rounds the search changes too.
            all[4] = all[4] with { Files = 1000 + round };
            all[5] = all[5] with { Files = 2000 + round };
            all.RemoveAt(all.Count - 1);
            all.Insert(0, new Folder("n" + round, $"Folder 9{round:00}", round));
            if (round == 10) wanted = "005";
            if (round == 20) wanted = "";
            all.Sort((one, other) => string.CompareOrdinal(one.Name, other.Name));
            Refresh();
            window.Render();
            string now = $"In round {round} ";
            Check(Row("Folder 005").IsKeyboardFocusWithin, now + $"the keyboard left the row for {Keyboard.FocusedElement}.");
            Check(list.ChosenId == "f5" && Row("Folder 005").IsSelected, now + "another row was chosen.");
            Check(list.Ticked.SequenceEqual(ticked), now + "the ticks were " + string.Join(',', list.Ticked) + ".");
            Check(Parts<TextBlock>(Row("Folder 005")).Any(text => text.Text == (2000 + round).ToString()), now + "the row shows an old value.");
        }
        // A record with a tick that goes takes its tick with it, so an action never reaches what is no longer there.
        all.RemoveAll(folder => folder.Id == ticked[0]);
        Refresh();
        window.Render();
        Equal(0, list.Ticked.Count, "A record that is gone should have no tick.");
    }
}
