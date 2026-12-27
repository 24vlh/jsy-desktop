using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Jsy.Desktop;

/// <summary>Lists of records, what sits in their rows, and the panel beside them.</summary>
internal static partial class LiveChecks
{
    private sealed record Folder(string Id, string Name, int Files = 0, int? Percent = null);

    private static Folder[] Folders(int count) => [.. Enumerable.Range(0, count).Select(i => new Folder("f" + i, $"Folder {i:000}", i))];

    private static void Dots()
    {
        var done = new List<string>();
        int made = 0;
        var more = new MenuButton("More for Photos", () =>
        {
            made++;
            return [MenuButton.Item("lock", "Rename", () => done.Add("rename"), "It is in use."), MenuButton.Item("copy", "Copy_name", () => done.Add("copy")),
                new Separator(), MenuButton.Heading("For good", "The files stay.", State.Caution), MenuButton.Heading("Alone"), MenuButton.Item("delete", "Remove", () => done.Add("remove"), danger: true)];
        }) { HorizontalAlignment = HorizontalAlignment.Right };
        var none = new MenuButton("Nothing", () => []);
        var words = new MenuButton("Sort by", () => [MenuButton.Item("", "Name", () => { })]) { Content = "Sort by", HorizontalAlignment = HorizontalAlignment.Left };
        var like = new Button { Content = "Sort by", HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(new StackPanel { Children = { more, none, words, like } });
        MenuItem[] Items() => [.. OpenMenu()!.Items.OfType<MenuItem>()];

        more.Focus();
        window.Press(Key.Enter);
        Check(more.IsOpen && made == 1, "Enter does not open the menu.");
        Check(Items()[1].IsKeyboardFocused, "The first action that is possible should be ready, not " + Keyboard.FocusedElement + ".");
        Check(!Items()[0].IsEnabled && AutomationProperties.GetHelpText(Items()[0]) == "It is in use.", "The reason for a switched off action is missing.");
        Check(Parts<TextBlock>(Items()[0]).Any(text => text is { Text: "It is in use.", IsVisible: true }), "The reason is not visible.");
        Check(Items()[2].Foreground == Colour("negative"), "The dangerous action is not red.");
        Check(Parts<AccessText>(Items()[1]).Any(text => text.Text == "Copy__name") || Parts<TextBlock>(Items()[1]).Any(text => text.Text == "Copy_name"), "The underscore of a name is lost.");
        double scale = VisualTreeHelper.GetDpi(more).DpiScaleX;
        var frame = Frame(OpenMenu()!);
        var gap = frame.PointToScreen(new Point(frame.ActualWidth, 0)) - more.PointToScreen(new Point(more.ActualWidth, more.ActualHeight));
        Check(Math.Abs(gap.X) <= 1.5 * scale && Math.Abs(gap.Y / scale - 4) <= 1.5, $"The menu is not at its button but {gap} away.");
        window.Press(Key.Escape);
        Check(!more.IsOpen && more.IsKeyboardFocused && done.Count == 0, "Escape should close the menu and lead back to the button.");
        window.Press(Key.Down);
        Check(more.IsOpen && made == 2, "The down arrow does not open a new menu.");
        window.Press(Key.Down);
        Check(Items()[2].IsKeyboardFocused, "The arrow key should pass over the line and the heading, not stop on " + Keyboard.FocusedElement + ".");
        Equal(3, Items().Length, "A heading became an action.");
        Check(Parts<TextBlock>(OpenMenu()!).Any(text => text is { Text: "For good", IsVisible: true }), "The heading is not visible.");
        var said = Parts<TextBlock>(OpenMenu()!).Single(text => text.Text == "The files stay.");
        Check(said.IsVisible && said.Foreground == Colour("warning"), "The second line of the heading does not show its state.");
        Equal("For good · The files stay.", AutomationProperties.GetName((UIElement)OpenMenu()!.Items[3]!), "The second line of the heading is not read.");
        Equal(1, Parts<TextBlock>((UIElement)OpenMenu()!.Items[4]!).Count(text => text.IsVisible), "A heading of one line has an empty second one.");
        Equal(AutomationControlType.Text, UIElementAutomationPeer.CreatePeerForElement((UIElement)OpenMenu()!.Items[3]!).GetAutomationControlType(), "A screen reader cannot read the heading.");
        window.Press(Key.Up);
        Check(Items()[1].IsKeyboardFocused, "The way back should pass over the heading too.");
        window.Press(Key.Enter);
        Check(!more.IsOpen && more.IsKeyboardFocused, "After an action the button should have the keyboard.");
        Equal("copy", string.Join('|', done), "The action did not run once.");
        window.Press(Key.Down, with: ModifierKeys.Alt);
        Check(more.IsOpen, "Alt and the down arrow do not open the menu.");
        window.Press(Key.Escape);

        Equal(ExpandCollapseState.Collapsed, window.Ask("More for Photos", node => ((ExpandCollapsePattern)node.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Current.ExpandCollapseState), "A screen reader hears the wrong state.");
        window.Ask("More for Photos", node => { ((ExpandCollapsePattern)node.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand(); return true; });
        window.Render();
        Check(more.IsOpen, "A screen reader cannot open the menu.");
        window.Ask("More for Photos", node => { ((ExpandCollapsePattern)node.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse(); return true; });
        window.Render();
        Check(!more.IsOpen, "A screen reader cannot close the menu.");

        for (int round = 1; round <= 6; round++)
        {
            window.Click(more);
            Check(more.IsOpen && Items().All(item => !item.IsKeyboardFocused), $"Round {round}: a click should open the menu without choosing an action. It is {(more.IsOpen ? "open" : "closed")}, the pointer is over {Mouse.DirectlyOver}, the keyboard on {Keyboard.FocusedElement}.");
            window.Click(more);
            Check(!more.IsOpen, $"Round {round}: a second click should close the menu.");
        }
        window.Click(more);
        window.Click(Items()[2]);
        Equal("copy|remove", string.Join('|', done), "A click on an action does not run it.");

        none.Focus();
        window.Press(Key.Enter);
        Check(!none.IsOpen && none.IsKeyboardFocused, "A button without actions opened an empty menu.");
        Check(words.ActualHeight == like.ActualHeight && words.ActualWidth > like.ActualWidth && Parts<Symbol>(words).Single().Glyph == "chevronDown", "With a word it should look like any other button and have an arrow.");
        Equal(ControlType.Button, window.Ask("Sort by", node => node.Current.ControlType), "The button with a word has no name.");
        words.Focus();
        window.Press(Key.Enter);
        var start = Frame(OpenMenu()!).PointToScreen(new Point()) - words.PointToScreen(new Point());
        Check(Math.Abs(start.X) <= 1.5 * scale, "The menu of a button with words should start where the button starts.");
        window.Press(Key.Escape);
    }

    private static void RowStates()
    {
        var state = new RowState { Label = "Copying, 10%", IsRunning = true, Percent = 10, StopText = "Stop copying" };
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        int stops = 0;
        state.StopRequested += (_, _) => stops++;
        using var window = new Fixture(new StackPanel { Children = { state } });
        var parts = Parts<FrameworkElement>(state).Where(part => part is TextBlock or ProgressBar or Symbol or BusyButton).ToArray();
        var (bar, stop, symbol) = (Parts<ProgressBar>(state).Single(), Parts<BusyButton>(state).Single(), Parts<Symbol>(state).Single());
        Check(bar is { IsVisible: true, Value: 10 } && !symbol.IsVisible && stop.IsVisible, "Running work is shown wrongly.");
        for (int i = 11; i <= 60; i++) (state.Percent, state.Label) = (i, $"Copying, {i}%");
        Equal(0, window.Heard().Length, "Every step of the progress was announced.");
        Check(bar.Value == 60 && parts.All(Parts<FrameworkElement>(state).Contains), "The parts did not change in place.");
        state.Percent = null;
        window.Render();
        Check(!bar.IsVisible, "Without a percentage there should be no bar.");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Enter);
        window.Press(Key.Enter);
        Check(stops == 1 && state.IsStopping && stop is { IsBusy: true, IsKeyboardFocused: true }, "Stop should ask once and show that it is stopping.");
        window.Heard();
        (state.IsRunning, state.State, state.Label) = (false, State.Active, "Copied");
        Equal("Copied", string.Join('|', window.Heard()), "The end should be announced once.");
        Check(!stop.IsVisible && !state.IsStopping && state.IsKeyboardFocused, "The keyboard was lost with the stop button.");
        Check(symbol.IsVisible && symbol.Glyph == "check" && symbol.Foreground == Colour("positive"), "The final sign is wrong.");
        Equal(Colour("text"), Parts<TextBlock>(state).First(text => text.Text == "Copied").Foreground, "Words that need no attention should not be coloured.");
        (state.State, state.Label) = (State.Error, "The disk is full");
        window.Render();
        Equal(Colour("negative"), Parts<TextBlock>(state).First(text => text.Text == "The disk is full").Foreground, "A failure should be red.");
        state.SymbolName = "neverDone";
        window.Render();
        Equal("neverDone", symbol.Glyph, "The chosen sign is missing.");
        Equal("Group", window.Find("The disk is full")?.Type, "The state cannot be read.");
        Throws<ArgumentException>(() => state.Percent = 101, "A percentage above 100 was accepted.");
        // A list makes a row again and again while it scrolls.
        var rests = new RowState { Label = "Saved", State = State.Active, StopText = "Stop saving" };
        using var other = new Fixture(new StackPanel { Children = { rests } });
        Equal(1, Parts<Control>(rests).Count(), "A row whose work does not run should have its sign and nothing for work.");
        (rests.Percent, rests.IsRunning) = (20, true);
        other.Render();
        Check(Parts<ProgressBar>(rests).Single() is { IsVisible: true, Value: 20 } && Parts<BusyButton>(rests).Single() is { IsVisible: true, Content: "Stop saving" }, "When work begins the row should show how far it is and offer to stop.");
    }

    private static void Drops()
    {
        int chosen = 0;
        var choose = new Button { Content = "Choose files…" };
        choose.Click += (_, _) => chosen++;
        var area = new DropArea("Drop key files here", "Only .pub files", choose) { Height = 170, Accepts = files => files.All(file => file.EndsWith(".pub")) };
        var source = new Border { Height = 40, Background = Brushes.Transparent };
        var dropped = new List<string>();
        area.Dropped += files => dropped.AddRange(files);
        using var window = new Fixture(new StackPanel { Children = { source, area } });
        var edge = Parts<Rectangle>(area).First();
        Check(edge.Stroke == Colour("border-strong") && edge.StrokeDashArray is { Count: > 0 }, "The area should have a dashed edge.");
        Equal("Group", window.Find("Drop key files here")?.Type, "The area has no name.");
        var seen = new List<(bool Held, DragDropEffects Effect)>();
        area.AddHandler(UIElement.PreviewDragOverEvent, new DragEventHandler((_, e) => seen.Add((area.IsHeld && edge.Stroke == Colour("accent") && edge.Fill == Colour("accent-soft"), e.Effects))), true);
        window.Drag(source, area, area, @"C:\Keys\one.pub", @"C:\Keys\two.pub");
        Check(seen.Count > 0 && seen.All(each => each is (true, DragDropEffects.Copy)), "Files over the area are not shown as welcome.");
        Equal(@"C:\Keys\one.pub|C:\Keys\two.pub", string.Join('|', dropped), "The dropped files did not arrive once.");
        Check(!area.IsHeld, "The area still shows files after they were dropped.");
        dropped.Clear();
        seen.Clear();
        window.Drag(source, area, area, @"C:\Keys\one.txt");
        Check(seen.Count > 0 && seen.All(each => each is (false, DragDropEffects.None)) && dropped.Count == 0, "Files that do not fit were accepted.");
        window.Drag(source, area, window.After, @"C:\Keys\one.pub");
        Check(dropped.Count == 0 && !area.IsHeld, "Files that went on to another place were taken.");

        window.Click(area, new Point(12, 12));
        Equal(1, chosen, "A click in the area should do what its button does.");
        window.Click(choose);
        Equal(2, chosen, "A click on the button should count once.");
        choose.IsEnabled = false;
        window.Click(area, new Point(12, 12));
        Equal(2, chosen, "A switched off button still works through the area.");

        var page = new Border { Background = Brushes.Transparent, Child = new TextBox { Height = 80 } };
        var cover = new DropArea("Drop files on this page") { Surface = page, Cover = true };
        var place = new Grid { Height = 170, Children = { page, cover } };
        ((StackPanel)area.Parent).Children.Add(place);
        cover.Dropped += files => dropped.AddRange(files);
        window.Window.Height = 700;
        window.Render();
        Check(!cover.IsVisible, "The cover shows without files.");
        bool shown = false;
        page.AddHandler(UIElement.PreviewDragOverEvent, new DragEventHandler((_, _) => shown |= cover.IsVisible), true);
        window.Drag(source, page, page, @"C:\Keys\three.pub");
        Check(shown && !cover.IsVisible, "The cover should show only while files are held over the page.");
        Equal(@"C:\Keys\three.pub", string.Join('|', dropped), "A text box on the page kept the files.");
    }

    private static (RecordList<Folder> List, PanelLayout Layout, StackPanel Page, Button Add) Page(int count = 30)
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { Height = 260 };
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(count));
        var add = new Button { Content = "Add" };
        var page = new StackPanel { Children = { add, list } };
        return (list, new PanelLayout(page), page, add);
    }

    private static string FocusedRow() => (Keyboard.FocusedElement as ListBoxItem)?.DataContext?.ToString() ?? Keyboard.FocusedElement?.ToString() ?? "nothing";

    private static void Panels()
    {
        var (list, layout, page, add) = Page();
        TextBox name = new(), last = new();
        var below = new Button { Content = "Below" };
        var form = new SidePanel { Title = "Add a folder", Detail = "Two steps", Body = new StackPanel { Children = { name, new Border { Height = 900 }, last, below } } };
        form.SetButtons(new Button { Content = "Cancel" }, new Button { Content = "Save" });
        var details = new SidePanel { Title = "Details", Body = new StackPanel { Children = { Text("Words"), new Button { Content = "Open" } } } };
        int asked = 0, closed = 0;
        form.Closing += (_, _) => asked++;
        form.Closed += (_, _) => closed++;
        add.Click += (_, _) => layout.Open(form);
        list.Chosen += folder =>
        {
            details.Title = folder.Name;
            layout.Show(details);
        };
        using var window = new Fixture(layout, 1200, 640);
        double whole = page.ActualWidth;
        add.Focus();
        window.Press(Key.Enter);
        Check(layout.Panel == form && name.IsKeyboardFocused, "An opened form should start in its first field, not on " + Keyboard.FocusedElement + ".");
        Equal(400d, form.ActualWidth, "The panel has the wrong width.");
        Equal(whole - 401, page.ActualWidth, "The list should make room for the panel and keep its own line.");
        Check(page.IsVisible && !layout.IsNarrow, "The list should stay beside the panel.");
        Equal("Group", window.Find("Add a folder")?.Type, "The panel has no name.");
        name.Text = "Photos";
        last.Focus();
        window.Render();
        var scroll = Parts<ScrollViewer>(form).First();
        double offset = scroll.VerticalOffset;
        Check(offset > 100, "The form did not scroll to its last field.");
        window.Press(Key.Escape);
        Check(layout.Panel is null && asked == 1 && closed == 1, "Escape should ask once and close the form.");
        Check(add.IsKeyboardFocused, "Closing should lead back to the button, not to " + Keyboard.FocusedElement + ".");
        Equal(whole, page.ActualWidth, "The list should have its width again.");
        window.Press(Key.Enter);
        Check(name.Text == "Photos" && Math.Abs(scroll.VerticalOffset - offset) < 1, "The form lost what was typed or its place.");
        Check(last.IsKeyboardFocused, "The kept form should go on where the person stopped, not on " + Keyboard.FocusedElement + ".");
        name.Focus();
        below.Focus();
        layout.Close();
        Check(asked == 1 && closed == 2, "Close by the app should not ask.");

        list.ChosenId = "f1";
        Parts<ListBoxItem>(list).ElementAt(1).Focus();
        window.Press(Key.Down);
        window.Press(Key.Up);
        Check(layout.Panel is null && FocusedRow() == "Folder 001", "The arrow keys should not open a panel. The keyboard is on " + FocusedRow() + ".");
        window.Click(Parts<ListBoxItem>(list).ElementAt(1));
        Check(layout.Panel == details && FocusedRow() == "Folder 001", "Pressing the chosen row should show its details and leave the keyboard in the list, not on " + FocusedRow() + ".");
        window.Press(Key.Down);
        Check(details.Title == "Folder 002" && FocusedRow() == "Folder 002", "The arrow keys should go on in the list while the details follow.");
        Check(layout.Open(form) && layout.Panel == form && name.IsKeyboardFocused, "Another panel should take the place, with the keyboard in its field and not on its last button.");
        window.Press(Key.Escape);
        Equal("Folder 002", FocusedRow(), "Leaving the form should lead back to the row.");
        layout.Open(form);
        Parts<ListBoxItem>(list).ElementAt(2).Focus();
        window.Press(Key.Down);
        Check(layout.Panel == form && FocusedRow() == "Folder 003", "The arrow keys should not take the place of a form.");
        window.Click(Parts<ListBoxItem>(list).ElementAt(2));
        Check(layout.Panel == details && details.Title == "Folder 002" && closed == 4, "A click on a row should show its details in place of the form.");

        details.Previous = form;
        Throws<ArgumentException>(() => form.Previous = details, "Two panels lead to each other.");
        layout.Open(form);
        name.Focus();
        layout.Open(details);
        window.Render();
        Check(layout.Panel == details && closed == 4, "A panel that opens another one should not be closed.");
        window.Press(Key.Escape);
        Check(layout.Panel == form && name.IsKeyboardFocused, "The arrow back should lead to the panel before, not to " + Keyboard.FocusedElement + ".");
        InEveryTheme(window, mode => Check(form.Background == Colour("surface-soft") && form.BorderBrush == Colour("quiet-line"), $"The panel ignores {mode}."));
        window.Click(Parts<Button>(form).First());
        Check(layout.Panel is null, "The button in the header does not close the panel.");
    }

    private static void NarrowPanels()
    {
        var (list, layout, page, add) = Page();
        var name = new TextBox();
        var form = new SidePanel { Title = "Add a folder", Body = name, BackText = "Back to folders" };
        var details = new SidePanel { Title = "Details", Body = new Button { Content = "Open" } };
        list.Chosen += _ => layout.Show(details);
        list.Activated += _ => layout.Open(details);
        add.Click += (_, _) => layout.Open(form);
        using var window = new Fixture(layout, 760, 640);
        Check(layout.IsNarrow, "The window should count as narrow.");
        double whole = layout.ActualWidth;
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Tab);
        window.Press(Key.Down);
        window.Press(Key.Down);
        Check(layout.Panel is null && FocusedRow() == "Folder 002", "Moving through the list should not cover it. The keyboard is on " + FocusedRow() + ".");
        window.Press(Key.Enter);
        Check(layout.Panel == details && details.ActualWidth == whole + 2 && !page.IsVisible, "Enter should show the details in place of the list.");
        Equal("Button", window.Find("Back")?.Type, "The arrow back has no name.");
        window.Press(Key.Escape);
        Check(layout.Panel is null && page.IsVisible, "Escape should lead back to the list.");
        Equal("Folder 002", FocusedRow(), "The keyboard should be back on the row.");
        window.Click(Parts<ListBoxItem>(list).First(row => row.DataContext?.ToString() == "Folder 003"));
        Check(layout.Panel == details, "A click on a row should show its details.");
        window.Click(Parts<Button>(details).First(button => AutomationProperties.GetName(button) == "Back"));
        Equal("Folder 003", FocusedRow(), "The arrow back should lead to the row.");

        add.Focus();
        window.Press(Key.Enter);
        Check(name.IsKeyboardFocused && form.Background == Colour("canvas"), "The form should cover the list.");
        window.Window.Width = 1200;
        window.Render();
        Check(!layout.IsNarrow && page.IsVisible && form.ActualWidth == 400 && name.IsKeyboardFocused, "In a wide window the form should be beside the list again, with the keyboard in it.");
        add.Focus();
        window.Window.Width = 760;
        window.Render();
        Check(form.IsKeyboardFocusWithin, "The keyboard stayed below the panel, on " + Keyboard.FocusedElement + ".");
        window.Press(Key.Escape);
        Check(add.IsKeyboardFocused, "Leaving should lead back to the button, not to " + Keyboard.FocusedElement + ".");
        window.Window.Width = 1200;
        window.Render();
        form.IsWide = true;
        layout.Open(form);
        window.Render();
        Check(!page.IsVisible && form.ActualWidth == layout.ActualWidth + 2, "A wide panel should cover the list in a wide window too.");
    }

    private static void PanelQuestions()
    {
        var (_, layout, _, add) = Page();
        var name = new TextBox();
        var form = new SidePanel { Title = "Add a folder", Body = name };
        var other = new SidePanel { Title = "Other", Body = new Button { Content = "Other button" } };
        bool refuse = true;
        int closed = 0;
        form.Closing += (_, e) => e.Cancel = refuse;
        form.Closed += (_, _) => closed++;
        using var window = new Fixture(layout, 1200, 640);
        add.Focus();
        layout.Open(form);
        window.Press(Key.Escape);
        Check(layout.Panel == form && name.IsKeyboardFocused && closed == 0, "The form closed although it refused.");
        Check(!layout.Open(other) && !layout.Show(other) && layout.Panel == form, "Another panel took the place of a form that refused.");
        Check(layout.Open(form), "Opening the open panel again should work.");
        refuse = false;
        Check(layout.Open(other) && closed == 1, "The other panel should open now.");
        window.Render();
        window.Press(Key.Escape);
        Check(add.IsKeyboardFocused, "The panel that took the place should lead back to the first button, not to " + Keyboard.FocusedElement + ".");
        var help = new SidePanel { Title = "Help", Body = Text("Words"), Previous = form };
        layout.Open(form);
        layout.Open(help);
        refuse = true;
        Check(!layout.Open(other) && layout.Panel == form && name.IsKeyboardFocusWithin, "Behind the help the form that refuses should come forward with its field, not " + Keyboard.FocusedElement + ".");
        refuse = false;
        var combo = new ComboBox { Items = { "One", "Two" }, SelectedIndex = 0 };
        form.Body = combo;
        layout.Open(form);
        combo.IsDropDownOpen = true;
        window.Render();
        window.Press(Key.Escape);
        Check(!combo.IsDropDownOpen && layout.Panel == form, "Escape should first close the open choice only.");
    }

    private static void BigList()
    {
        int cells = 0;
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddColumn("Name", folder => { cells++; return new RecordTitle("folder", folder.Name, "Sample"); });
        list.AddText("Files", folder => folder.Files.ToString());
        list.SetItems(Folders(1000));
        using var window = new Fixture(list);
        var scroll = Parts<ScrollViewer>(list).First();
        int Rows() => Parts<ListBoxItem>(list).Count();
        Check(Rows() is > 5 and < 60, $"The list made {Rows()} rows for 1,000 records.");
        Check(cells < 60, $"The list made {cells} cells.");
        scroll.ScrollToEnd();
        window.Render();
        Check(Parts<ListBoxItem>(list).Any(row => row.DataContext.ToString() == "Folder 999") && Rows() < 90, "The end of the list is missing, or too many rows stayed.");
        list.ChosenId = "f500";
        window.Render();
        Check(Parts<ListBoxItem>(list).Any(row => row is { IsSelected: true } && row.DataContext.ToString() == "Folder 500"), "A chosen record should come into view.");
        var header = Parts<TextBlock>(list).First(text => text.Text == "Files");
        var cell = Parts<ListBoxItem>(list).First(row => row.IsVisible);
        var value = Parts<TextBlock>(cell).Last();
        Check(Math.Abs(header.TranslatePoint(new Point(), list).X - value.TranslatePoint(new Point(), list).X) < 1, "The names of the columns are not above their values.");
        list.SetItems(Folders(3));
        window.Render();
        Check(Parts<ScrollBar>(scroll).All(bar => !bar.IsVisible), "The scroll bar stayed.");
        value = Parts<TextBlock>(Parts<ListBoxItem>(list).First()).Last();
        Check(Math.Abs(header.TranslatePoint(new Point(), list).X - value.TranslatePoint(new Point(), list).X) < 1, "Without a scroll bar the columns are not in line.");
    }

    private static void ListKeys()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddText("Name", folder => folder.Name);
        list.AddColumn("", _ => new Button { Content = "Open" }, (_, _) => { }).FitTo(new Button { Content = "Open" });
        list.AddMenu(folder => "More for " + folder.Name, folder => [MenuButton.Item("copy", "Copy", () => { })]);
        list.SetItems(Folders(40));
        var chosen = new List<string>();
        var entered = new List<string>();
        int ticks = 0;
        list.Chosen += folder => chosen.Add(folder.Id);
        list.Activated += folder => entered.Add(folder.Id);
        list.TickedChanged += () => ticks++;
        using var window = new Fixture(list);
        ListBoxItem Row(string name) => Parts<ListBoxItem>(list).First(row => row.DataContext.ToString() == name);
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(Keyboard.FocusedElement is CheckBox, "Tab should lead to the box for all rows first, not to " + Keyboard.FocusedElement + ".");
        window.Press(Key.Tab);
        Equal("Folder 000", FocusedRow(), "Tab should lead to the first row.");
        Check(HasOutline(Row("Folder 000")), "The row has the keyboard without showing it.");
        window.Press(Key.Down);
        window.Press(Key.Down);
        Equal("f1,f2", string.Join(',', chosen), "The arrow keys should choose each row once.");
        window.Press(Key.Tab);
        Check(Keyboard.FocusedElement is Button { Content: "Open" } open && Row("Folder 002").IsAncestorOf(open), "Tab should lead to the button in the row.");
        window.Press(Key.Tab);
        Check(Keyboard.FocusedElement is MenuButton dots && Row("Folder 002").IsAncestorOf(dots), "Tab should lead to the menu of the row.");
        window.Press(Key.Down);
        Check(Keyboard.FocusedElement is MenuItem, "The down arrow should open the menu and not move to the next row.");
        window.Press(Key.Escape);
        window.Press(Key.Tab);
        Check(window.After.IsKeyboardFocused, "Tab should leave the list after one row, not lead to " + Keyboard.FocusedElement + ".");
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        Equal("Folder 002", FocusedRow(), "Shift+Tab should come back to the same row.");

        window.Press(Key.Enter);
        Equal("f2", string.Join(',', entered), "Enter should open the row once.");
        window.Press(Key.Space);
        Equal("f2", string.Join(',', list.Ticked), "Space should tick the row.");
        window.Press(Key.Up);
        window.Press(Key.Space);
        Equal("f1,f2", string.Join(',', list.Ticked), "The ticks should come in the order of the list.");
        var all = Parts<CheckBox>(list).First();
        Check(all.IsChecked is null, "With some ticks the box for all rows should be mixed.");
        window.Press(Key.A, with: ModifierKeys.Control);
        Check(list.Ticked.Count == 40 && all.IsChecked == true, "Ctrl+A should tick every row, not only those in view.");
        Equal(3, ticks, "Each change should be reported once.");
        window.Click(all);
        Check(list.Ticked.Count == 0 && all.IsChecked == false, "The box for all rows should clear them.");
        chosen.Clear();
        window.Click(Row("Folder 003"));
        // Longer than a double click.
        window.Wait(TimeSpan.FromSeconds(1));
        window.Click(Row("Folder 003"));
        Equal("f3,f3", string.Join(',', chosen), "Pressing the chosen row again should report it again.");
        window.Click(Row("Folder 004"), times: 2);
        Equal("f2,f4", string.Join(',', entered), "A double click should open the row once.");
        window.Click(Row("Folder 005"), new Point(5, 20));
        Check(list.Ticked is ["f5"] && list.ChosenId == "f4", "A press before the name should tick the row without choosing it.");
        window.Click(Parts<CheckBox>(Row("Folder 005")).Single());
        Check(list.Ticked.Count == 0, "A press on the box should count once.");

        // From its own button the keyboard comes to a row that nobody chose.
        window.Click(Parts<Button>(Row("Folder 002")).First(button => button.Content is "Open"));
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        Check(FocusedRow() == "Folder 002" && list.ChosenId == "f4", $"The way back from its button should lead to the row and choose nothing. The keyboard is on {FocusedRow()}, and {list.ChosenId} is chosen.");
        window.Press(Key.Enter);
        Check(list.ChosenId == "f2" && entered is [.., "f2"], $"Enter should choose the row with the keyboard and open it. {list.ChosenId} is chosen, and {string.Join(',', entered)} were opened.");
    }

    private static void NarrowNames()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddText("Files", folder => folder.Files.ToString()).HideBelow = 500;
        list.AddMenu(folder => "More for " + folder.Name, _ => [MenuButton.Item("copy", "Copy", () => { })]);
        list.SetItems(Folders(3));
        using var window = new Fixture(list);
        // The line of names is made again when a column or the tick boxes change.
        bool Named() => Parts<TextBlock>(list).First(text => text.Text == "Name").IsVisible;
        double First() => Parts<ListBoxItem>(list).First().TranslatePoint(new Point(), list).Y;
        double wide = First();
        Check(Named() && wide >= 28, "The names of the columns are missing.");
        window.Window.Width = 420;
        window.Render();
        Check(!Named() && First() == 1, $"One column should show no name, only the line above its rows. They begin at {First()}.");
        window.Window.Width = 760;
        window.Render();
        Check(Named() && First() == wide, "The names of the columns did not come back.");
        list.CanTick = true;
        window.Window.Width = 420;
        window.Render();
        Check(Named(), "The box for all rows needs the line of names.");
    }

    /// <summary>Amounts end at one edge with the name above them, so 1 GB and 80.3 GB can be compared at a glance.</summary>
    private static void NumbersInColumns()
    {
        Folder[] folders = [new("a", "Invoices", 1), new("b", "Photos", 80_300), new("c", "Music", 26)];
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Folder", folder => new RecordTitle("folder", folder.Name));
        var plain = list.AddNumber("Pictures", folder => folder.Files.ToString("N0"), muted: true);
        plain.FitTo("999,999,999");
        list.AddNumber("Files", folder => folder.Files.ToString("N0")).SortBy(folder => folder.Files, largestFirst: true);
        list.AddText("Note", _ => "Words");
        list.SetItems(folders);
        using var window = new Fixture(list, 900);
        double End(FrameworkElement part) => part.TranslatePoint(new Point(part.ActualWidth, 0), list).X;
        // The block is as wide as its column. Where its words end follows from their width.
        double Words(TextBlock text) => End(text) - (text.TextAlignment == TextAlignment.Right ? 0 : text.ActualWidth - new FormattedText(text.Text, Lang.Culture, FlowDirection.LeftToRight, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black, 1).Width);
        // The cells of a row in their order: the name, two amounts and the note.
        TextBlock Cell(ListBoxItem row, int column) => Parts<TextBlock>(row).Where(text => text.IsVisible && text.Text.Length > 0).ElementAt(column);
        double[] Ends(int column) => [.. Rows().Select(row => Words(Cell(row, column)))];
        ListBoxItem[] Rows() => [.. Parts<ListBoxItem>(list).Where(row => row.IsVisible)];
        TextBlock Name(string words) => Parts<TextBlock>(list).Single(text => text.IsVisible && text.Text == words);
        foreach (var (column, name) in ((int, string)[])[(1, "Pictures"), (2, "Files")])
        {
            var ends = Ends(column);
            Check(ends.Length == 3 && ends.All(end => Near(end, ends[0])) && Near(Words(Name(name)), ends[0]), $"The amounts of {name} end at {string.Join(", ", ends)} and their name at {Words(Name(name))}.");
        }
        double before = Words(Name("Files"));
        window.Click(Name("Files"));
        window.Render();
        var arrow = Parts<Symbol>(list).Single(symbol => symbol.IsVisible && symbol.Glyph is "arrowUp" or "arrowDown");
        Check(Near(Words(Name("Files")), before) && End(arrow) < Name("Files").TranslatePoint(default, list).X, "The arrow of the order should stand before the name and not move it.");
        Equal("80,300", Cell(Rows()[0], 2).Text, "The largest amount should stand first.");
        double note = Name("Note").TranslatePoint(default, list).X;
        Check(Near(note - before, 24), $"Between an amount and the next column should be 24, not {note - before}.");
        list.SetItems([folders[0] with { Files = 7 }, .. folders[1..]]);
        window.Render();
        Check(Parts<TextBlock>(list).Any(text => text.IsVisible && text.Text == "7"), "The amount did not follow its record.");
        Check(window.Find("Invoices · 7 · 7 · Words") is not null, "The row is not read with its amounts.");
    }

    /// <summary>A name is what the person knows a thing by. It goes on in the next line and is never cut. Only a path gets shorter, in its middle.</summary>
    private static void WholeNames()
    {
        const string name = "Drawings and models for the new studio building", path = @"D:\Work\Studio\Building\2026\Drawings and models";
        var details = new Dictionary<string, string>
        {
            ["a"] = path, ["b"] = @"\\server\projects\studio\building\2026\Plans", ["c"] = "/srv/studio/projects/building/2026/site", ["d"] = "~/projects/studio/building/2026/site/public",
            ["e"] = "Kingston DataTraveler, last connected three days ago", ["f"] = @"C:\ThisIsOneFolderWithAnExtremelyLongNameAndNoSpaceAnywhereInIt"
        };
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Folder", _ => new RecordTitle("folder"), (cell, folder) => (cell.Title, cell.Detail) = (folder.Name, details[folder.Id]));
        list.AddText("Copy", folder => details[folder.Id]);
        list.SetItems([.. details.Keys.Select(id => new Folder(id, id == "a" ? name : "Short " + id))]);
        // The width of the list in a window that is wide enough for all of them.
        var frame = new Border { Child = list, Width = 1100, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(frame, 1200);
        ListBoxItem Row(string id) => Parts<ListBoxItem>(list).Where(row => row.IsVisible).ElementAt(details.Keys.ToList().IndexOf(id));
        TextBlock[] Lines(string id) => [.. Parts<TextBlock>(Row(id)).Where(text => text.IsVisible && text.Text.Length > 0)];
        string Shown(string id) => Lines(id)[1].Text;
        double tall = Row("b").ActualHeight;
        var second = Lines("a")[1];
        Check(details.All(pair => Lines(pair.Key) is [_, var below, var copy] && below.Text == pair.Value && copy.Text == pair.Value) && Near(Row("a").ActualHeight, tall), "With enough room everything stands whole in one line.");
        foreach (int width in (int[])[560, 420, 360])
        {
            frame.Width = width;
            window.Render();
            string all = string.Join(" | ", details.Keys.Select(id => string.Join(", ", Lines(id).Select(text => text.Text))));
            Check(Lines("a")[0].Text == name && Row("a").ActualHeight > tall + 10, $"At {width} the name should stand whole, in two lines.");
            double above = Lines("a")[0].TranslatePoint(default, Row("a")).Y, below = Row("a").ActualHeight - second.TranslatePoint(new Point(0, second.ActualHeight), Row("a")).Y;
            Check(above >= 3 && below >= 3, $"At {width} the higher row leaves {above} above and {below} below its words.");
            Check(Lines("e")[1].Text == details["e"], $"At {width} a detail that is no path should stand whole.");
            foreach (var (id, root, last) in ((string, string, string)[])[("a", @"D:\…", "and models"), ("b", @"\\", @"\Plans"), ("c", "/…/", "site"), ("d", "~/…/", "public"), ("f", @"C:\…", "InIt")])
            {
                string shown = Shown(id);
                Check(shown == details[id] || shown.StartsWith(root) && shown.EndsWith(last), $"At {width} the path {details[id]} became {shown}.");
                Check(Lines(id)[1].ActualHeight < 25, $"At {width} the path {shown} takes more than one line.");
                Equal(details[id], AutomationProperties.GetName(Lines(id)[1]), "A screen reader should get the whole path.");
            }
            Check(Parts<ListBoxItem>(list).SelectMany(row => Parts<TextBlock>(row)).All(text => text.TextTrimming == TextTrimming.None && System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(text) is null), $"At {width} words are cut: {all}");
        }
        Check(Shown("a").Contains('…') && Shown("a").Length < path.Length, "The narrow path should be shorter.");
        // Whole folders go first. Only when the last name alone has no room, its beginning goes too.
        frame.Width = 620;
        window.Render();
        Check(Shown("a").StartsWith(@"D:\…\") && Shown("a").EndsWith(@"\Drawings and models"), $"With room for whole names the path became {Shown("a")}.");
        Check(Shown("b") == details["b"] || Shown("b").StartsWith(@"\\server\projects\…\"), $"With room for it the computer should stay, not {Shown("b")}.");
        window.Point(Lines("a")[1]);
        Equal(path, Lines("a")[1].ToolTip as string, "The pointer should show the whole path.");
        Check(window.Find($"{name} · {path} · {path}") is not null, "The row should be read with its whole path.");
        frame.Width = 1100;
        window.Render();
        Check(Shown("a") == path && Near(Row("a").ActualHeight, tall), "With room again the path should be whole.");
        // A link in front of other words gives way in the same manner and stays the same link.
        var linked = Parts<RecordTitle>(Row("b")).Single();
        linked.SetLink(path, () => { }, "Open the folder");
        linked.Detail = "on Studio";
        frame.Width = 420;
        window.Render();
        var line = Lines2(linked);
        // What stands in the parts of the line. A range that begins at a link leaves the link out.
        string words = string.Concat(line.Inlines.Select(part => part is System.Windows.Documents.Hyperlink link ? ((System.Windows.Documents.Run)link.Inlines.FirstInline).Text : ((System.Windows.Documents.Run)part).Text));
        Check(words.StartsWith(@"D:\…") && words.EndsWith("and models on Studio") && AutomationProperties.GetName(line) == path + " on Studio", $"The path with a link became {words}.");
        static TextBlock Lines2(RecordTitle title) => Parts<TextBlock>(title).Single(text => text.IsVisible && text.Inlines.FirstInline is System.Windows.Documents.Hyperlink);
    }

    private static void ListChanges()
    {
        int made = 0;
        string note = "";
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddColumn("Name", folder => { made++; return new RecordTitle("folder", folder.Name); });
        list.AddText("Files", folder => folder.Files.ToString()).HideBelow = 500;
        var state = list.AddColumn("State", _ => new RowState { StopText = "Stop" }, (cell, folder) => (cell.Label, cell.IsRunning, cell.Percent, cell.Detail) = (folder.Percent is null ? "Saved" : "Saving", folder.Percent is not null, folder.Percent, note));
        list.AddMenu(folder => "More for " + folder.Name, folder => [MenuButton.Item("copy", folder.Files.ToString(), () => { })]);
        var folders = Folders(200).ToList();
        list.SetItems(folders);
        int ticks = 0;
        list.TickedChanged += () => ticks++;
        using var window = new Fixture(list);
        var scroll = Parts<ScrollViewer>(list).First();
        ListBoxItem? Row(string id) => Parts<ListBoxItem>(list).FirstOrDefault(row => row.DataContext.ToString() == folders.Find(folder => folder.Id == id)?.Name);
        list.ChosenId = "f50";
        window.Render();
        Check(Row("f50")!.Focus(), "The row cannot take the keyboard.");
        window.Render();
        list.SetTicked(["f50", "f52"]);
        var (row, offset) = (Row("f50")!, scroll.VerticalOffset);
        Check(offset > 1000, "The list did not scroll to the chosen row.");
        made = 0;
        void Same(string step)
        {
            window.Render();
            Check(ReferenceEquals(row, Row("f50")) && row.IsKeyboardFocusWithin, step + " lost the row or the keyboard, which is on " + Keyboard.FocusedElement + ".");
            Check(row.IsSelected && list.ChosenId == "f50", step + " lost the chosen row.");
            Check(list.Ticked.Contains("f50"), step + " lost the tick.");
        }
        for (int i = 0; i < 20; i++)
        {
            folders[50] = folders[50] with { Percent = i * 5 };
            list.SetItems(folders);
        }
        Same("Progress");
        // A row can show more than its record. An equal record draws it again, and only Update makes the other cells anew.
        note = "Checked by hand";
        list.SetItems(folders);
        window.Render();
        Check(Parts<RowState>(row).Single().Detail == note && made == 20, $"The row should show what is true now, not {Parts<RowState>(row).Single().Detail}. {made} cells were made.");
        note = "";
        list.Update(folders[50]);
        window.Render();
        Check(Parts<RowState>(row).Single().Detail == "" && made-- == 21, "Update should draw the whole row again.");
        Equal(offset, scroll.VerticalOffset, "Progress moved the list.");
        Equal(20, made, "Only the changed cell should be made again.");
        var stop = Parts<BusyButton>(row).Single();
        Check(stop.Focus(), "The stop button cannot take the keyboard.");
        folders[50] = folders[50] with { Percent = null };
        Check(list.Update(folders[50]), "The record was not found.");
        window.Render();
        Check(row.IsKeyboardFocused, "The row should take the keyboard from the stop button, not " + Keyboard.FocusedElement + ".");

        var dots = Parts<MenuButton>(row).Single();
        dots.Focus();
        window.Press(Key.Enter);
        for (int i = 0; i < 5; i++) list.Update(folders[50] = folders[50] with { Files = 1000 + i });
        window.Render();
        Check(dots.IsOpen, "A change closed the open menu.");
        window.Press(Key.Escape);
        window.Press(Key.Enter);
        Equal("1004", OpenMenu()!.Items.OfType<MenuItem>().First().Header, "A new menu should show the record as it is now.");
        window.Press(Key.Escape);
        row.Focus();

        folders.RemoveAt(0);
        folders.Insert(49, new Folder("new", "New folder"));
        list.SetItems(folders);
        Same("Adding and removing other rows");
        folders.Reverse();
        list.SetItems(folders);
        window.Render();
        Check(FocusedRow() == "Folder 050" && list.ChosenId == "f50" && list.Ticked is ["f52", "f50"], "Another order lost the keyboard, the chosen row or the ticks. The keyboard is on " + FocusedRow() + ".");
        ticks = 0;
        list.SetItems(folders.Where(folder => folder.Id != "f52"));
        Check(list.Ticked is ["f50"] && ticks == 1, "A record that left the list should lose its tick once.");
        list.SetItems(folders);
        Check(list.Ticked is ["f50"], "A record that came back should not be ticked.");
        int place = folders.FindIndex(folder => folder.Id == "f50");
        string next = folders[place + 1].Name;
        folders.RemoveAt(place);
        list.SetItems(folders);
        window.Render();
        Equal(next, FocusedRow(), "After a removed row the next one should have the keyboard.");
        Check(list.ChosenId is null, $"Without its record no row should be chosen, not {list.ChosenId}.");

        Throws<ArgumentException>(() => list.SetItems([folders[0], folders[0]]), "The same record was accepted twice.");
        Check(!list.Update(new Folder("missing", "Missing")), "An unknown record was changed.");
        var files = Parts<TextBlock>(list).First(text => text.Text == "Files");
        Check(files.IsVisible, "The column is missing.");
        window.Window.Width = 480;
        window.Render();
        Check(!files.IsVisible && Parts<ListBoxItem>(list).All(item => Parts<TextBlock>(item).Count(text => text.IsVisible) == 2), "A narrow list should leave the column out in every row.");

        var clear = new Button { Content = "Clear the search" };
        list.Empty = clear;
        list.SetItems([]);
        window.Render();
        Check(clear is { IsVisible: true, IsKeyboardFocused: true }, "An empty list should show its message and give it the keyboard, not " + Keyboard.FocusedElement + ".");
        list.SetItems(folders);
        window.Render();
        Check(!clear.IsVisible && Parts<ListBoxItem>(list).Any(), "The list did not come back.");
    }

    private static void ListReading()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true, TickAllText = "Select all folders" };
        list.AddColumn("Name", folder => new RecordTitle("folder", folder.Name, "On drive D"));
        list.AddColumn("State", _ => new RowState { Label = "Saved", State = State.Active });
        list.AddMenu(folder => "More for " + folder.Name, _ => [MenuButton.Item("copy", "Copy", () => { })]);
        string entered = "";
        list.Activated += folder => entered += folder.Id;
        list.SetItems(Folders(3));
        using var window = new Fixture(list);
        Equal("List", window.Find("Folders")?.Type, "The list has no name.");
        Equal("CheckBox", window.Find("Select all folders")?.Type, "The box for all rows has no name.");
        const string name = "Folder 001 · On drive D · Saved";
        Equal("ListItem", window.Find(name)?.Type, "A row should be read as the words of its cells.");
        Check(window.Find(name)!.Children.Contains("More for Folder 001"), "The menu of the row cannot be found.");
        ToggleState Tick() => window.Ask(name, node => ((TogglePattern)node.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState);
        Equal(ToggleState.Off, Tick(), "The row says that it is ticked.");
        window.Toggle(name);
        Check(list.Ticked is ["f1"] && Tick() == ToggleState.On, "A screen reader cannot tick the row.");
        window.Toggle("Select all folders");
        Check(list.Ticked.Count == 3 && Parts<CheckBox>(list).All(box => box.IsChecked == true), "A screen reader cannot tick all rows.");
        window.Toggle("Select all folders");
        Check(list.Ticked.Count == 0 && Parts<CheckBox>(list).All(box => box.IsChecked == false), "A screen reader cannot clear all rows.");
        window.Ask(name, node => { ((SelectionItemPattern)node.GetCurrentPattern(SelectionItemPattern.Pattern)).Select(); return true; });
        window.Render();
        Equal("f1", list.ChosenId, "A screen reader cannot choose the row.");
        window.Invoke(name);
        window.Render();
        Equal("f1", entered, "A screen reader cannot open the row.");
    }
}
