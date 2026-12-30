using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Paths, filters, the states of a list, the picker and the look into a backup.</summary>
internal static partial class LiveChecks
{
    /// <summary>A folder for one check that goes away with it.</summary>
    private static void InFolder(Action<string> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), "jsy-choose-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try { check(folder); }
        finally { Directory.Delete(folder, true); }
    }

    private static void PathChecks() => InFolder(folder =>
    {
        string key = Path.Combine(folder, "server.pem"), text = Path.Combine(folder, "notes.txt"), missing = Path.Combine(folder, "missing.pem");
        File.WriteAllText(key, "key");
        File.WriteAllText(text, "notes");
        var file = new PathField("_Key", PathMode.File, "test.file", new FileKind("Keys", "pem")) { Help = "Ends with .pem." };
        var files = new PathField("Files", PathMode.Files, "test.files");
        var place = new PathField("Folder", PathMode.Folder, "test.folder") { IsWritten = true };
        var save = new PathField("Save as", PathMode.NewFile, "test.save", new FileKind("Zip files", "zip"));
        using var window = new Fixture(new StackPanel { Children = { file, files, place, save } }, 900, 700);
        void Says(PathField field, string value, string error, string what)
        {
            int checks = 0;
            void Count() => checks++;
            field.Checked += Count;
            field.Value = value;
            window.Until(() => checks > 0, $"{what} was not checked.");
            field.Checked -= Count;
            Equal(error, field.Error, what + " says something else.");
            Check(field.IsGood == (error.Length == 0) && Theme.GetIsInvalid(field.Editor) == !field.IsGood, what + " has the wrong mark.");
        }
        Equal("Edit", window.Find("Key", System.Windows.Automation.ControlType.Edit)?.Type, "The field has no name.");
        Says(file, missing, Lang.Say("path.noFile"), "A missing file");
        Says(file, folder, Lang.Say("path.isFolder"), "A folder in place of a file");
        Says(file, text, Lang.Say("path.kind", ".pem"), "The wrong kind");
        Says(file, "server.pem", Lang.Say("path.whole"), "Half a path");
        Says(file, Path.Combine(folder, "server?.pem"), Lang.Say("path.letters"), "A file with a wrong name");
        Says(file, $"\"{key}\"", "", "A path in quotes");
        Check(file.Value == key && file.Good.Length > 0 && Parts<TextBlock>(file).Any(line => line.IsVisible && line.Text == file.Good), "The good answer does not show.");
        // At once, because the new answer can be there a moment later.
        file.Editor.Text = missing;
        Check(file.Good.Length == 0 && file.Error.Length == 0, "A change should remove the answer before.");
        Says(files, $"\"{key}\" \"{text}\"", "", "Two files");
        Check(files.Values.SequenceEqual([key, text]), "The two files are not told apart.");
        Says(place, missing, Lang.Say("path.noFolder"), "A missing folder");
        Says(place, key, Lang.Say("path.isFile"), "A file in place of a folder");
        Says(place, folder, "", "A folder");
        string fresh = Path.Combine(folder, "New", "Backups");
        Says(place, fresh, Lang.Say("path.noFolder"), "A new folder that nobody makes");
        Says(place, Path.Combine(folder, "a|b", "Backups"), Lang.Say("path.letters"), "A folder in one with a wrong name");
        place.MayBeNew = true;
        Says(place, fresh, "", "A new folder that the application makes");
        Check(place.Good.StartsWith(Lang.Say("path.new"), StringComparison.Ordinal) && !Directory.Exists(Path.Combine(folder, "New")), "Nothing says that the folder will be made, or the check made it: " + place.Good);
        Says(place, Path.Combine(folder, "a|b"), Lang.Say("path.letters"), "A new folder with a wrong name");
        Says(place, Path.Combine(key, "Backups"), Lang.Say("path.isFile"), "A new folder inside a file");
        // This one refuses everybody. The folder of Windows refuses only those without the rights of an administrator, and the computers of GitHub have them.
        var closed = Directory.CreateDirectory(Path.Combine(folder, "Closed"));
        var rights = closed.GetAccessControl();
        rights.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateDirectories, AccessControlType.Deny));
        closed.SetAccessControl(rights);
        Says(place, Path.Combine(closed.FullName, "Backups"), Lang.Say("path.noWrite"), "A new folder where nobody may write");
        Says(place, Path.Combine(Environment.SystemDirectory, "Backups"), Environment.IsPrivilegedProcess ? "" : Lang.Say("path.noWrite"), "A new folder where only an administrator may write");
        Says(place, folder, "", "A folder again");
        place.Needs = 1L << 60;
        window.Until(() => place.Error.Length > 0, "Too little room was not noticed.");
        Check(place.Error.StartsWith(Lang.Say("path.room", Lang.Size(1L << 60), "").Split(',')[0], StringComparison.Ordinal), "The room that is needed is missing: " + place.Error);
        place.Needs = 0;
        window.Until(() => place.IsGood, "With enough room the folder should be good again.");
        char gone = Enumerable.Range('D', 23).Select(letter => (char)letter).Last(letter => !Directory.Exists(letter + @":\"));
        Says(place, gone + @":\Backups", Lang.Say("path.noDrive", gone + ":"), "A drive that is gone");
        string zip = Path.Combine(folder, "new.zip");
        Says(save, zip, "", "A new file");
        Says(save, Path.Combine(folder, "new.txt"), Lang.Say("path.ending", ".zip"), "A name with another ending");
        string deep = Path.Combine(folder, "New", "list.zip");
        Says(save, deep, Lang.Say("path.noFolder"), "A file in a folder that nobody makes");
        save.MayBeNew = true;
        Says(save, deep, "", "A file in a folder that the application makes");
        Check(save.Good.StartsWith(Lang.Say("path.new"), StringComparison.Ordinal) && !Directory.Exists(Path.Combine(folder, "New")), "Nothing says that the folder of the file will be made, or the check made it: " + save.Good);
        Says(save, Path.Combine(folder, "New", "list.txt"), Lang.Say("path.ending", ".zip"), "Another ending in a folder that the application makes");
        save.MayBeNew = false;
        File.WriteAllText(zip, "");
        Says(save, zip, Lang.Say("path.exists"), "A name that is taken");
        save.MayReplace = true;
        Says(save, zip, "", "A file that may be replaced");
        Check(save.Good.StartsWith(Lang.Say("path.replaces"), StringComparison.Ordinal), "Nothing says that the file will be replaced.");
        // An address that nobody has. The window must go on meanwhile.
        place.Limit = TimeSpan.FromMilliseconds(700);
        long began = Environment.TickCount64;
        place.Value = @"\\192.0.2.1\share\folder";
        window.Render();
        Check(Environment.TickCount64 - began < 500, "A dead network drive stopped the window.");
        window.Until(() => place.Error.Length > 0, "A dead network drive was not noticed.");
        file.Editor.Text = "";
        window.Before.Focus();
        var answer = file.Check();
        window.Until(() => answer.IsCompleted, "The check of an empty field did not end.");
        Check(!answer.Result && file.Error == Lang.Say("path.chooseFile") && file.Editor.IsKeyboardFocused, "An empty field should say what is missing and take the keyboard.");
        window.Drag(window.Before, file.Editor, file.Editor, key);
        window.Until(() => file.IsGood && file.Value == key, "A dropped file did not arrive.");
        Equal(folder, FileChoice.LastFolder("test.file"), "The folder of the dropped file was not remembered.");
        window.Drag(window.Before, file.Editor, file.Editor, text);
        Equal(key, file.Value, "A file of the wrong kind should not be taken.");
    });

    private static void ListStates()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        var search = new SearchField("Find a folder");
        var soon = new Filter("Soon");
        var page = new ListPage(list) { Tools = new Ends(search, new Button { Content = "Add" }), Filters = new FilterBar(soon) };
        int tries = 0;
        var retry = new Command("Try again", () => { tries++; });
        using var window = new Fixture(page, 900, 600);
        EmptyPage? Stands() => Parts<EmptyPage>(page).FirstOrDefault(each => each.IsVisible);
        ProgressBar Moving() => Parts<ProgressBar>(page).First(bar => bar.IsIndeterminate);
        page.Show(ListState.Loading);
        window.Render();
        Check(Stands() is null, "A short wait should show nothing.");
        window.Wait(TimeSpan.FromMilliseconds(400));
        Check(Stands() is { IsRunning: true }, "A longer wait should show the ring.");
        list.SetItems(Folders(20));
        page.Show(ListState.Ready);
        window.Render();
        Check(Stands() is null && list.IsVisible, "The list did not come back.");
        double top = Top(list, page);
        page.Show(ListState.Loading);
        window.Wait(TimeSpan.FromMilliseconds(400));
        window.Render();
        Check(list.IsVisible && Moving().IsVisible && Near(Top(list, page), top), "Known rows should stay in their place below the moving line.");
        page.Show(ListState.Checking);
        window.Render();
        Check(!Moving().IsVisible && Line(page, Lang.Say("list.checking")).IsVisible, "The foot should say that it is checking.");
        page.Show(ListState.Failed, "The server did not answer.", retry, "HTTP 503");
        window.Render();
        var notice = Parts<Notice>(page.Notices).First(each => each.IsVisible);
        Check(list.IsVisible && notice is { Message: "The server did not answer.", Details: "HTTP 503", Action: not null }, "A failure should stand above the known rows.");
        list.SetItems([]);
        page.Show(ListState.Failed, "The server did not answer.", retry, "HTTP 503");
        window.Render();
        Check(!list.IsVisible && !notice.IsVisible && Stands() is { Details: "HTTP 503" }, "Without rows the failure should take the place of the list.");
        window.Click(Parts<Button>(Stands()!).First(button => button.Content is "Try again"));
        Equal(1, tries, "Try again does nothing.");
        page.Show(ListState.Offline);
        window.Render();
        Equal(Lang.Say("list.offline"), Stands()?.Title, "Offline has the wrong words.");
        search.Text = "nothing";
        soon.IsOn = true;
        page.Show(ListState.NothingFound);
        window.Render();
        search.TextChanged += (_, _) =>
        {
            list.SetItems(Folders(3));
            page.Show(ListState.Ready);
        };
        var clear = Parts<Button>(Stands()!).First(button => button.Content is string words && words == Lang.Say("list.clearBoth"));
        clear.Focus();
        window.Press(Key.Enter);
        Check(search.Text.Length == 0 && !soon.IsOn && list.IsVisible && list.IsKeyboardFocusWithin, "Clearing should show the list again and give it the keyboard, not " + Keyboard.FocusedElement + ".");
    }

    private static void FilterBars()
    {
        int number = 3;
        var expired = new Filter("Expired", () => number, State.Error);
        var soon = new Filter("Expires soon", () => 5, State.Caution);
        var old = new Filter("Old");
        var bar = new FilterBar(expired, soon, old);
        int changes = 0;
        bar.Changed += () => changes++;
        using var window = new Fixture(new StackPanel { Children = { bar } }, 800);
        ToggleButton Chip(int at) => Parts<ToggleButton>(bar).ElementAt(at);
        var clear = Parts<Button>(bar).First(button => button.Content is string words && words == Lang.Say("filter.clear"));
        Check(!clear.IsVisible && Line(bar, "3").Foreground == Colour("negative"), "The number has not the colour of its state.");
        double left = Left(Chip(1), bar);
        window.Click(Chip(0));
        Check(expired.IsOn && changes == 1 && clear.IsVisible && Near(Left(Chip(1), bar), left), "A filter should turn on and move nothing.");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Right);
        window.Press(Key.Space);
        Check(expired.IsOn && soon.IsOn && !old.IsOn && Chip(1).IsKeyboardFocused, "Several filters should be on.");
        window.Press(Key.Tab);
        Check(window.After.IsKeyboardFocused, "The filters should be one stop.");
        number = 0;
        bar.Refresh();
        window.Render();
        Check(Line(bar, "0").Foreground == Colour("text-muted"), "Nothing expired is no reason for red.");
        Equal("Expired, 0", System.Windows.Automation.AutomationProperties.GetName(Chip(0)), "The name has the old number.");
        clear.Focus();
        window.Press(Key.Enter);
        Check(bar.On.Count == 0 && !bar.IsFiltering && Chip(0).IsKeyboardFocused, "Clear all should lead back to the first filter.");
        window.Window.Width = 340;
        window.Render();
        var menu = Parts<MenuButton>(bar).First();
        Check(menu.IsVisible && !Chip(0).IsVisible && menu.IsKeyboardFocused, "In a narrow place there should be one button with a menu.");
        window.Click(menu);
        Check(menu.IsOpen, "The menu does not open.");
        window.Press(Key.Down);
        window.Press(Key.Enter);
        Check(menu.IsOpen && bar.On.Count == 1, "The menu should stay open for the next filter.");
        // A screen reader sets the tick of an entry without a click.
        MenuItem Entry(string words) => OpenMenu()!.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetName(item) == words);
        void Toggle(string words) => ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Entry(words)).GetPattern(PatternInterface.Toggle)).Toggle();
        bool was = old.IsOn;
        Toggle("Old");
        window.Render();
        Check(old.IsOn != was && Entry("Old").IsChecked == old.IsOn, "A filter does not follow the tick of a screen reader.");
        Toggle("Old");
        window.Render();
        Check(old.IsOn == was && Entry("Old").IsChecked == old.IsOn, "A screen reader cannot turn the filter back.");
        window.Press(Key.Escape);
    }

    private static void OneFilter()
    {
        var bar = FilterBar.OneOf(new Filter("All", () => 9), new Filter("Active", () => 7), new Filter("Expired", () => 2, State.Error));
        int changes = 0;
        bar.Changed += () => changes++;
        using var window = new Fixture(new StackPanel { Children = { bar } }, 800);
        Check(bar.On is [{ Words: "All" }] && !bar.IsFiltering, "The first one should be on.");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Right);
        Check(bar.On is [{ Words: "Active" }] && changes == 1 && bar.IsFiltering, "The arrow key should move the choice.");
        window.Press(Key.End);
        Check(bar.On is [{ Words: "Expired" }] && changes == 2, "End should choose the last one.");
        window.Press(Key.Space);
        Check(bar.On is [{ Words: "Expired" }] && changes == 2 && Parts<ToggleButton>(bar).Last().IsChecked == true, "The one choice cannot be taken away.");
        Equal("RadioButton", window.Find("Expired, 2")?.Type, "A screen reader should hear one choice of a few.");
    }

    private static void PickerKeys()
    {
        var few = new Picker<string>("Choose a vault")
        {
            Options = [new("a", "Work") { Detail = "on Studio" }, new("b", "Home") { Off = "The drive is missing." }, new("c", "Archive") { State = State.Active, StateWords = "Open" }]
        };
        var many = new Picker<int>("Choose a server") { Options = [.. Enumerable.Range(1, 40).Select(i => new Option<int>(i, $"server {i:00}") { Detail = i % 2 == 0 ? "București" : "Cluj" })] };
        int others = 0;
        few.Other = new Command(Picker<string>.OtherWords, () => { others++; });
        string? now = null;
        few.Changed += option => now = option.Value;
        using var window = new Fixture(new StackPanel { Children = { new Field("_Vault", few), new Field("_Server", many) } }, 600);
        few.Focus();
        window.Press(Key.Down);
        Check(few.IsOpen && Keyboard.FocusedElement is ListBoxItem { DataContext: Option<string> { Value: "a" } }, "The first option should have the keyboard, not " + Keyboard.FocusedElement + ".");
        window.Press(Key.Down);
        window.Press(Key.Enter);
        Check(!few.IsOpen && now == "c" && few.Chosen?.Title == "Archive" && few.IsKeyboardFocused, "The arrow key should pass over an option that is off, and Enter should choose.");
        // The press that closes the list also reaches the field. How WPF hands it on differs, so once is not enough.
        for (int round = 1; round <= 12; round++)
        {
            window.Click(few);
            Check(few.IsOpen, $"Round {round}: a click should open the list.");
            window.Click(few);
            Check(!few.IsOpen, $"Round {round}: a second click should close the list.");
        }
        window.Press(Key.F4);
        window.Press(Key.Escape);
        Check(!few.IsOpen && few.IsKeyboardFocused && few.Chosen?.Value == "c", "Escape should close and change nothing.");
        // The pointer comes before Windows has drawn the list and then rests. The press has to count all the same.
        for (int round = 1; round <= 6; round++)
        {
            few.Open();
            window.Render();
            window.Click(Parts<Button>(PickerFrame(few)).First(button => button.IsVisible && button.Content is string words && words == Picker<string>.OtherWords));
            Check(others == round && !few.IsOpen, $"Round {round}: Other… should close the list and run once. It ran {others} times, the list is {(few.IsOpen ? "open" : "closed")}, the pointer is over {Mouse.DirectlyOver}.");
        }
        few.Open();
        window.Render();
        Parts<ListBoxItem>(PickerFrame(few)).First().BringIntoView();
        window.Render();
        window.Click(Parts<ListBoxItem>(PickerFrame(few)).First());
        Check(!few.IsOpen && now == "a" && few.IsKeyboardFocused, "A click should choose an option.");
        window.Press(Key.Space);
        Check(few.IsOpen, "The space bar should open the list after a choice with the pointer.");
        window.Press(Key.Escape);
        many.Focus();
        window.Press(Key.Down);
        var search = Parts<SearchField>(PickerFrame(many)).First();
        Check(search.IsKeyboardFocused, "Forty options need a search.");
        search.Text = "bucuresti 04";
        window.Render();
        Equal(1, Parts<ListBoxItem>(PickerFrame(many)).Count(row => row.IsVisible), "The search should look at both lines and at every word.");
        window.Press(Key.Enter);
        Check(many.Chosen?.Value == 4 && !many.IsOpen, "Enter in the search should choose the first one.");
        Equal("ComboBox", window.Find("Server", System.Windows.Automation.ControlType.ComboBox)?.Type, "A screen reader should find a combo box.");
        InEveryTheme(window, _ => { });
    }

    /// <summary>What a picker shows while it is open.</summary>
    private static FrameworkElement PickerFrame(Button picker) => (FrameworkElement)((DockPanel)picker.Content).Children.OfType<Popup>().First().Child;

    /// <summary>Ready, off and wrong, a picker has the same field, line and corners as a choice of Windows in this look.</summary>
    private static void PickerLook()
    {
        FrameworkElement[] Pair() => [new Picker<string>("Choose") { Options = [new("a", "One")] }, new ComboBox { ItemsSource = new[] { "One" } }];
        FrameworkElement[] ready = Pair(), off = Pair(), wrong = Pair();
        foreach (var part in off) part.IsEnabled = false;
        foreach (var part in wrong) Theme.SetIsInvalid(part, true);
        var all = new StackPanel();
        foreach (var part in (FrameworkElement[])[.. ready, .. off, .. wrong]) all.Children.Add(part);
        using var window = new Fixture(all, 600, 500);
        string Face(FrameworkElement part)
        {
            var outline = Part<Border>(part, "Outline");
            return $"{outline.Background} {outline.BorderBrush} {outline.BorderThickness} {outline.CornerRadius} {Part<System.Windows.Shapes.Rectangle>(part, "Dash").IsVisible} {((Control)part).Foreground} {((Control)part).FontWeight} {part.ActualHeight} {part.Margin}";
        }
        InEveryTheme(window, mode =>
        {
            foreach (var (what, pair) in new[] { ("ready", ready), ("off", off), ("wrong", wrong) }) Equal(Face(pair[1]), Face(pair[0]), $"A picker that is {what} should look like every other choice in {mode}.");
            Check(Part<Border>(wrong[0], "Outline").BorderBrush == Colour("negative") && Part<Border>(ready[0], "Outline").BorderBrush == Colour("border-strong") && Part<Border>(off[0], "Outline").BorderBrush == Colour("disabled-line"), $"The states of a picker look alike in {mode}.");
        });
        Theme.SetIsInvalid(wrong[0], false);
        window.Render();
        Equal(Face(ready[0]), Face(wrong[0]), "A picker that is right again should look like before.");
    }

    /// <summary>The closed picker shows the whole name of what is chosen, in a second line when it has to. In one line it is as high as every other field.</summary>
    private static void PickerNames()
    {
        const string name = "Certificate of the notary office for signing contracts";
        var picker = new Picker<string>("Choose a certificate") { Options = [new("a", "Short"), new("b", name), new("c", @"C:\Studio\Office\Documents\Certificates\2026\office.pfx")], Width = 260 };
        _ = picker.Choose("a");
        using var window = new Fixture(new Stack(picker, new TextBox { Width = 260 }), 500);
        double one = picker.ActualHeight;
        Check(Near(one, Parts<TextBox>(window.Window).First().ActualHeight), $"A picker with one line is {one} high.");
        _ = picker.Choose("b");
        window.Render();
        Check(Parts<TextBlock>(picker).Any(text => text.IsVisible && text.Text == name && text.TextTrimming == TextTrimming.None) && picker.ActualHeight > one + 20, "The chosen name should stand whole.");
        _ = picker.Choose("c");
        window.Render();
        string shown = Parts<TextBlock>(picker).First(text => text.IsVisible && text.Text.Length > 0).Text;
        Check(shown.StartsWith(@"C:\…\") && shown.EndsWith("office.pfx") && Near(picker.ActualHeight, one), $"The chosen path became {shown}.");
    }

    private static void PickerSource()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<Option<int>>>();
        var picker = new Picker<int>("Choose a server") { Source = _ => answer.Task };
        using var window = new Fixture(new StackPanel { Children = { picker } }, 600);
        picker.Focus();
        window.Press(Key.F4);
        Check(picker is { IsOpen: true, IsLoading: true } && Line(PickerFrame(picker), Lang.Say("list.loading")).IsVisible, "The list should say that it is loading.");
        answer.SetException(new InvalidOperationException("No answer."));
        window.Until(() => !picker.IsLoading, "The failure did not arrive.");
        var again = Parts<Button>(PickerFrame(picker)).First(button => button.IsVisible && button.Content is string words && words == Lang.Say("job.retry"));
        Check(Line(PickerFrame(picker), "No answer.").IsVisible, "The reason is missing.");
        answer = new();
        window.Click(again);
        answer.SetResult([new(1, "one"), new(2, "two")]);
        window.Until(() => picker.Options.Count == 2, "The options did not arrive.");
        Check(picker.IsOpen && Parts<ListBoxItem>(PickerFrame(picker)).Count(row => row.IsVisible) == 2, "The options should show in the open list.");
        picker.Close();
    }

    private static void ContentTicks()
    {
        var picker = new ContentPicker("Backup", "", (folder, _) => folder == "Closed" ? throw new UnauthorizedAccessException() : Task.FromResult<IReadOnlyList<ContentEntry>>(folder switch
        {
            "" => [new("b.txt", "b.txt", false, 100, Note: "Changed since", Glyph: "link"), new("Many", "Many", true, 5000, null, 5000), new("Two", "Two", true, 30, null, 2), new("Closed", "Closed", true, 7, null, 1), new("None", "None", true, 0, null, 0)],
            "Two" => [new("Two/1", "one.txt", false, 10), new("Two/2", "two.txt", false, 20)],
            "Many" => [.. Enumerable.Range(1, 5000).Select(i => new ContentEntry("Many/" + i, $"file {i}", false, 1))],
            _ => []
        }));
        using var window = new Fixture(picker, 700, 560);
        var list = Parts<ListBox>(picker).First();
        ListBoxItem Row(string name) => Parts<ListBoxItem>(list).First(row => System.Windows.Automation.AutomationProperties.GetName(row).StartsWith(name, StringComparison.Ordinal) || Parts<TextBlock>(row).Any(text => text.Text == name));
        void Tick(string name) => window.Click(Parts<CheckBox>(Row(name)).First());
        Check(Parts<ListBoxItem>(list).Select(row => Parts<RecordTitle>(row).First().Title).SequenceEqual(["Closed", "Many", "None", "Two", "b.txt"]), "Folders should stand first, in the order of their names.");
        var noted = Parts<RecordTitle>(Row("b.txt")).First();
        Check(noted.Detail == "Changed since" && noted.Glyph == "link" && Parts<TextBlock>(noted).Any(text => text.IsVisible && text.Text == "Changed since"), "The word about an entry and its own symbol should show.");
        Check(Parts<RecordTitle>(Row("Two")).First() is { Glyph: "folder", Detail: "" }, "An entry without a word should look as before.");
        Parts<SearchField>(picker).First().Text = "changed";
        window.Render();
        Equal("b.txt", string.Join(',', Parts<ListBoxItem>(list).Where(row => row.IsVisible).Select(row => Parts<RecordTitle>(row).First().Title)), "The search should find the word about an entry.");
        Parts<SearchField>(picker).First().Text = "";
        window.Render();
        Tick("Two");
        Equal(Lang.Count("files", 2) + ", " + Lang.Size(30), picker.Summary, "A folder should count for what is inside.");
        window.Click(Row("Two"), new Point(200, 20), 2);
        Equal("Two", picker.Folder, "A double click should open the folder.");
        Check(Parts<CheckBox>(Row("one.txt")).First().IsChecked == true, "What is inside a ticked folder should be ticked.");
        Tick("one.txt");
        Check(picker.Ticked is [{ Path: "Two/2" }], "Without one part, only the other part should stay.");
        Tick("one.txt");
        Check(picker.Ticked is [{ Path: "Two" }], "With all parts, the folder should stand for them again.");
        Tick("two.txt");
        window.Press(Key.Back);
        Equal("", picker.Folder, "Backspace should lead back.");
        Equal(Lang.Count("content.inside", 1), Parts<RecordTitle>(Row("Two")).First().Mark, "The folder should show the ticks inside.");
        string Named(object? row) => row is ListBoxItem item ? Parts<RecordTitle>(item).FirstOrDefault()?.Title ?? "a row without a title" : row?.ToString() ?? "nothing";
        Check(Row("Two").IsKeyboardFocused, $"The keyboard should be on the folder that it left, not on {Named(Keyboard.FocusedElement)}. Chosen is {Named(list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem))}.");
        window.Click(Row("Many"), new Point(200, 20), 2);
        Check(Parts<ListBoxItem>(list).Count() < 60, "Only the lines in view should exist.");
        var search = Parts<SearchField>(picker).First();
        search.Text = "no such file";
        window.Render();
        Check(Parts<EmptyPage>(picker).Any(page => page.IsVisible && page.Title == Lang.Say("list.nothingFound")) && picker.Ticked.Count == 1, "The search should find nothing and keep the ticks.");
        search.Text = "";
        window.Press(Key.Up, with: ModifierKeys.Alt);
        window.Click(Row("Closed"), new Point(200, 20), 2);
        Check(Parts<EmptyPage>(picker).Any(page => page.IsVisible && page.Text == Lang.Say("content.noAccess")), "A folder without the right should say so.");
        window.Press(Key.Up, with: ModifierKeys.Alt);
        window.Click(Row("None"), new Point(200, 20), 2);
        Check(Parts<EmptyPage>(picker).Any(page => page.IsVisible && page.Title == Lang.Say("content.empty")), "An empty folder should say so.");
    }
}
