using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>One main button in a window, quiet ones in its rows, and what the pictures of an application say about both.</summary>
internal static partial class LiveChecks
{
    private static void RivalsAreFound()
    {
        Button main = new Command("New key", () => { }).Button(Jsy.Desktop.Look.Main), red = new Command("Delete all", () => { }).Button(Jsy.Desktop.Look.Danger);
        var layout = new PanelLayout(new Stack(main, red));
        using var window = new Fixture(layout, 1100);
        Check(Pictures.Rivals(window.Window).Length == 0, "One main button and a red one are no rivals.");
        var panel = new SidePanel { Title = "Key", Body = new TextBox() };
        panel.SetCommands(new Command("Save", () => { }));
        layout.Open(panel);
        window.Render();
        Check(Pictures.Rivals(window.Window).Length == 0, "Behind a panel the main button of the page steps back, so it should not count.");
        // Red says that something is lost. That stays true while something else leads.
        InEveryTheme(window, mode => Check(main.Background == Colour("button") && Part<Border>(main, "Frame").BorderBrush == Colour("button-line") && Part<Border>(red, "Frame").BorderBrush == Colour("quiet-line") && red.Background == Colour("negative") && red.Foreground == Colour("on-negative"), $"Behind a panel only the main button should step back, and the red one stays red in {mode}."));
        // The second is out of view and switched off, and a person still finds it.
        using var other = new Fixture(new Stack(new Command("New key", () => { }).Button(Jsy.Desktop.Look.Main), new Border { Height = 2000 }, new Command("Renew", () => { }) { Off = "Nothing to renew." }.Button(Jsy.Desktop.Look.Main)));
        Equal("\"New key\"|\"Renew\"", string.Join('|', Pictures.Rivals(other.Window)), "Two main buttons should be named.");
        // The arrow of a split button is a part of it. With another main button both are named once.
        var split = new SplitButton(new Command("Open", () => { }), [new Command("Open with…", () => { })], Jsy.Desktop.Look.Main);
        using var one = new Fixture(new Stack(split), 1100);
        Check(Pictures.Rivals(one.Window).Length == 0, "The arrow counts as a button of its own: " + string.Join(", ", Pictures.Rivals(one.Window)));
        using var two = new Fixture(new Stack(new SplitButton(new Command("Open", () => { }), [new Command("Open with…", () => { })], Jsy.Desktop.Look.Main), new Command("Close", () => { }).Button(Jsy.Desktop.Look.Main)), 1100);
        Equal(2, Pictures.Rivals(two.Window).Length, "Main buttons, one of them split");
    }

    /// <summary>The main button can stand in a row that needs the person. It steps back behind a panel like every other one, and comes back with the same row.</summary>
    private static void RowsStepBack()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddColumn("", folder => new Command("Open " + folder.Name, () => { }).Button(Jsy.Desktop.Look.Main), (_, _) => { }).Key = "open";
        list.SetItems(Folders(1));
        var page = new ListPage(list);
        page.Show(ListState.Ready);
        var layout = new PanelLayout(page);
        using var window = new Fixture(layout, 1100);
        window.Render();
        var main = Parts<Button>(list).Single(button => button.Content is string words && words.StartsWith("Open"));
        Check(main.Background == Colour("accent"), "The button of the row should lead.");
        var panel = new SidePanel { Title = "Folder", Body = new TextBox() };
        layout.Open(panel);
        window.Render();
        InEveryTheme(window, mode => Check(main.Background == Colour("button"), $"In {mode} the button of a row leads still behind a panel."));
        layout.Close();
        window.Render();
        Check(main.Background == Colour("accent"), "Without the panel the button of the row should lead again.");
    }

    /// <summary>The first step stands in the middle of an empty list. The one above the list offers the same, and only one of them leads.</summary>
    private static void ToolsStepBack()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        var add = new Command("Add a folder", () => { });
        var above = add.Button(Jsy.Desktop.Look.Main);
        var page = new ListPage(list) { Tools = new Ends(new SearchField("Search"), above) };
        var layout = new PanelLayout(page);
        using var window = new Fixture(layout, 1100);
        page.Show(ListState.Empty, "Add the first one.", add);
        window.Render();
        InEveryTheme(window, mode => Check(above.Background == Colour("button") && Parts<EmptyPage>(page).SelectMany(Parts<Button>).Single(button => button.IsVisible).Background == Colour("accent"), $"Before an empty list the button above it should look like a second one, in {mode}."));
        Check(Pictures.Rivals(window.Window).Length == 0, "Both buttons count as the main one: " + string.Join(", ", Pictures.Rivals(window.Window)));

        // A panel is open while the first record arrives. The page stays behind it.
        var panel = new SidePanel { Title = "Folder", Body = new TextBox() };
        layout.Open(panel);
        window.Render();
        list.SetItems(Folders(3));
        page.Show(ListState.Ready);
        window.Render();
        Check(above.Background == Colour("button"), "With the first record the button came to the front behind an open panel.");
        layout.Close();
        window.Render();
        Check(above.Background == Colour("accent"), "With records in the list the button above it should lead again.");

        // The first step can be away, for example until a program is installed. Then the button above the list is the only one.
        var first = new Command("Install it", () => { }) { IsHidden = true };
        page.Show(ListState.Empty, "Nothing is here yet.", first);
        window.Render();
        Check(above.Background == Colour("accent"), "The tools stepped back for a first step that nobody can see.");
        first.IsHidden = false;
        window.Render();
        Check(above.Background == Colour("button"), "The first step came later, and both look like the main one.");
        first.IsHidden = true;
        window.Render();
        Check(above.Background == Colour("accent"), "The first step went away again, and nothing leads.");

        // Nothing found offers no main button, so the one above stays as it is.
        page.Show(ListState.NothingFound);
        window.Render();
        Check(above.Background == Colour("accent"), "A page without a main button took the lead from the tools.");
    }

    /// <summary>The field of a quiet button is there under the pointer. The keyboard needs the same, or it shows a ring around empty ground.</summary>
    private static void QuietFieldWithKeyboard()
    {
        var delete = new Command("Delete", () => { }).Button(Jsy.Desktop.Look.Quiet);
        var usual = new Command("Open", () => { }).Button();
        using var window = new Fixture(new StackPanel { Children = { delete, usual } });
        Border? Field(UIElement button) => AdornerLayer.GetAdornerLayer(button)?.GetAdorners(button)?.SelectMany(Parts<Border>).FirstOrDefault(part => part.Name == "Field");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Render();
        InEveryTheme(window, mode => Check(delete.IsKeyboardFocused && HasOutline(delete) && Field(delete) is { ActualWidth: > 20 } field && field.Background == Colour("hover"), $"With the keyboard a quiet button has no field in {mode}."));
        Check(Field(delete) is { } inside && Math.Abs(inside.ActualWidth - delete.ActualWidth) < 1, "The field of the keyboard has another width than the one of the pointer.");
        window.Press(Key.Tab);
        window.Render();
        Check(usual.IsKeyboardFocused && HasOutline(usual) && Field(usual) is null && Field(delete) is null, "The field stayed on the button without the keyboard, or a usual button got one.");
    }

    private static void StepsHaveTheirLook()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddStep(folder => new NextStep("Delete", () => { }) { Look = Jsy.Desktop.Look.Quiet }, "Delete");
        list.SetItems(Folders(3));
        using var window = new Fixture(list);
        var steps = Parts<BusyButton>(list).Where(button => button.IsVisible).ToArray();
        Check(steps.Length == 3 && steps.All(Theme.GetIsQuiet), "What every row offers should be quiet.");
        try
        {
            _ = new NextStep("Delete", () => { }) { Look = Jsy.Desktop.Look.Danger };
            throw new InvalidOperationException("A row accepts a red step.");
        }
        catch (ArgumentException) { }
    }

    /// <summary>A review leads from one picture to the next with the places of the buttons, and the list of functions finds the buttons that it does not name.</summary>
    private static void PressedInPictures()
    {
        var port = new NumberField("_Port", 1, 65535) { Value = 22 };
        var names = new ListEditor("_Other names") { IsOptional = true };
        names.Values = ["camera"];
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { Height = 160, CanTick = true };
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(200));
        int followed = 0;
        var link = new Hyperlink(new Run("Read more"));
        link.Click += (_, _) => followed++;
        var shows = new CheckBox { Content = "Also the hidden ones" };
        var off = new Button { Content = "Not now", IsEnabled = false };
        // Each of these is built from other controls, and a person sees one thing to press in it.
        var built = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Field("_Kind of key", new ComboBox { ItemsSource = (string[])["Ed25519", "RSA 4096"], SelectedIndex = 0 }) { Width = 180 }, new Field("_Password", new PasswordBox()) { Width = 180 },
                new SearchField("Find a key") { Text = "web", Width = 180, VerticalAlignment = VerticalAlignment.Bottom }, new Disclosure("Show the log", "Hide the log", new TextBox()) { VerticalAlignment = VerticalAlignment.Bottom }
            }
        };
        var far = new Button { Content = "Far below" };
        Window Make() => new() { Title = "Buttons", Content = new ScrollViewer { Content = new Stack(new PathField("_Folder", PathMode.Folder, "test"), port, names, list, new TextBlock(link), shows, built, off, new Grid { Children = { new Button { Content = "Behind something" }, new Border { Background = System.Windows.Media.Brushes.White } } }, new Border { Height = 3000 }, far) } };

        string folder = Path.Combine(Path.GetTempPath(), "jsy-press-" + Environment.ProcessId);
        try
        {
            Throws<ArgumentException>(() => new Pictures(Make, (_, _) => { }).Add("buttons", _ => { }, Sizes.Wide, 900, 860).Run(folder, "never"), "A name without a screen should not count as a screen without a mistake.");
            Equal(0, new Pictures(Make, (_, _) => { }).Add("buttons", _ => { }, Sizes.Wide, 900, 860).Run(folder, "1/1", Looks.Light, Sizes.All, Lang.Current), "The picture has a mistake.");
            var all = Pressable.Read(Path.Combine(folder, $"buttons-wide-light-{Lang.Current}.png"));
            Pressable One(string text) => all.SingleOrDefault(part => part.Text == text) ?? throw new InvalidOperationException($"\"{text}\" is not once in the picture, only {string.Join(", ", all.Select(part => part.Text))}.");
            Check(One("Browse… Folder") is { Kind: "button", On: "Browse…", From: null, Row: false }, "What stands on the button is missing: " + One("Browse… Folder"));
            Check(One("Less, Port").On == "Less" && One("More, Port").On == "More", "The arrows of a number do not say what stands on them.");
            Check(One("Remove camera") is { From: "Remove {0}", On: null }, "The words with a changing part have no origin: " + One("Remove camera"));
            Check(One("Read more").Kind == "link" && One("Also the hidden ones") is { Kind: "choice", Row: false }, "The link or the tick box has another kind.");
            Check(One("Kind of key") is { Kind: "choice", On: null } && One("Show the log").Kind == "button" && One(Lang.Say("password.show")).Kind == "button" && One(Lang.Say("search.clear")).Kind == "button", "A list to choose from, the head of a log, the eye of a password or the cross of a search has another kind.");
            Check(all.All(part => part.Text is not ("Ed25519" or "RSA 4096")), "What was chosen counts as something to press.");
            var rows = all.Where(part => part.Kind == "row").ToArray();
            Check(rows.Length is > 1 and < 10 && rows.All(row => row is { Row: true, On: null, From: null } && row.Text.StartsWith("Folder ", StringComparison.Ordinal)), "Only the rows in view belong into the picture, as content: " + string.Join(", ", rows.Select(row => row.Text)));
            Check(all.Where(part => part.Kind == "choice" && part.Text != "Also the hidden ones").All(part => part.Row || !part.Text.StartsWith("Folder ", StringComparison.Ordinal)), "The tick of a row is content too.");
            Check(all.All(part => part.Text is not ("Not now" or "Behind something" or "Far below" or "Close" or "Minimise")), "Something that nobody can press here is in the picture.");
            Check(all.All(part => part is { X: >= 0, Y: >= 0, W: > 0, H: > 0 } && part.X + part.W <= 100.1 && part.Y + part.H <= 100.1), "A place lies outside the picture.");
            // The names stand below each other as in the window, and the button to choose a folder stands at the right.
            Check(One("Browse… Folder").Y < One("Less, Port").Y && One("Less, Port").Y < One("Remove camera").Y && One("Remove camera").Y < rows[0].Y && rows[^1].Y < One("Read more").Y, "The places are in another order than in the window.");
            Equal(0, followed, "Looking pressed the link.");

            // A text without words shows nothing and still takes the press. A field that covers a button is there to be seen.
            var (faults, said) = Heard(() => new Pictures(() => new Window
            {
                Title = "Covered",
                Content = new Stack(new Grid { Children = { new Button { Content = "Renew" }, new TextBlock() } },
                    new Grid { Children = { new Button { Content = "Behind something" }, new Border { Background = System.Windows.Media.Brushes.White } } })
            }, (_, _) => { }).Add("covered", _ => { }, Sizes.Wide, 500, 300).Run(folder, "1/1", Looks.Light, Sizes.All, Lang.Current));
            Check(faults == 1 && said.Contains($"COVERED covered-wide-light-{Lang.Current}: Renew", StringComparison.Ordinal) && !said.Contains("Behind something", StringComparison.Ordinal), $"Nobody can press Renew, and the picture test says {faults}: {said}");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
