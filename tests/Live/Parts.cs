using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Steps of a task, fields, output, empty pages and the smaller additions to lists and panels.</summary>
internal static partial class LiveChecks
{
    private static void KeyboardOutline()
    {
        var first = new Button { Content = "First" };
        var next = new Button { Content = "Next" };
        next.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
        var choice = new ComboBox { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0 };
        using var window = new Fixture(new StackPanel { Children = { first, next, choice } });
        window.Click(first);
        Check(first.IsKeyboardFocused && !HasOutline(first), "A click should not draw the outline of the keyboard.");
        foreach (var part in (Control[])[next, choice])
        {
            window.Press(Key.Tab);
            Check(part.IsKeyboardFocused && HasOutline(part), "The outline is missing on " + part + ".");
        }
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        Check(next.IsKeyboardFocused && HasOutline(next) && !HasOutline(choice), "Only one part should have the outline.");
    }

    private static void Step()
    {
        var step = new ProgressStep("Copy files", StepState.Waiting);
        using var window = new Fixture(new StackPanel { Children = { step } });
        var parts = Parts<FrameworkElement>(step).Where(part => part is TextBlock or ProgressBar or Symbol).ToArray();
        var (bar, sign) = (Parts<ProgressBar>(step).Single(), Parts<Symbol>(step).First());
        bool Says(string words) => Parts<TextBlock>(step).Any(text => text.Text == words && text.IsVisible);
        Check(sign is { IsVisible: true, Glyph: "pending" } && !bar.IsVisible, "A waiting step should show an hourglass and no bar.");
        double plain = step.ActualHeight;

        step.State = StepState.Running;
        Equal("Copy files · In progress", string.Join('|', window.Heard()), "Starting should be announced once.");
        Check(!sign.IsVisible && !bar.IsVisible && step.ActualHeight == plain, "Unknown work should turn without a bar and without another height.");
        for (int i = 1; i <= 60; i++) (step.Percent, step.Message) = (i, $"File {i} of 100");
        Equal(0, window.Heard().Length, "A running step announced every message.");
        Check(bar is { IsVisible: true, Value: 60 } && Says("60\u00a0%") && Says("File 60 of 100"), "The step did not follow its progress.");
        Equal("Group", window.Find("Copy files · In progress 60\u00a0% · File 60 of 100")?.Type, "The step cannot be read.");
        Check(parts.All(Parts<FrameworkElement>(step).Contains), "The step replaced its elements.");
        step.State = StepState.Stopping;
        window.Render();
        Check(Says("Stopping") && bar.IsVisible, "Stopping is not visible.");
        window.Heard();

        (step.State, step.Message, step.Note) = (StepState.Failed, "The disk is full.", "24 s");
        Equal("Copy files · Failed · The disk is full. · 24 s", string.Join('|', window.Heard()), "A failure should be announced once with its reason.");
        Check(sign is { IsVisible: true, Glyph: "error" } && sign.Foreground == Colour("negative") && !bar.IsVisible && Says("24 s"), "The failure is shown wrongly.");
        step.State = StepState.Cancelled;
        window.Render();
        Check(sign.Glyph == "pause" && !Says("60\u00a0%"), "The stopped state is wrong.");
        (step.State, step.Message, step.Note) = (StepState.Complete, "", "");
        window.Render();
        Check(sign.Glyph == "check" && sign.Foreground == Colour("positive"), "The finished state is wrong.");
        Equal(plain, step.ActualHeight, "A step without a message should return to its plain height.");
        Throws<ArgumentException>(() => step.Percent = 101, "A percentage above 100 was accepted.");
        Throws<ArgumentOutOfRangeException>(() => _ = new ProgressStep("Copy", StepState.Running, -1), "A negative percentage was accepted.");
        try
        {
            Lang.Use("ro");
            step.State = StepState.Waiting;
            Equal("Group", window.Find("Copy files · Așteaptă")?.Type, "The state is not in the language of the application.");
        }
        finally { Lang.Use("en"); }
        InEveryTheme(window, mode => Check(sign.Foreground == Colour("text-muted"), $"The step ignores {mode}."));
    }

    private static void StopStep()
    {
        var step = new ProgressStep("Copy files", StepState.Running, 40) { CanCancel = true, CancelText = "Stop copying" };
        int requests = 0;
        step.CancelRequested += (_, _) =>
        {
            Equal(StepState.Stopping, step.State, "The step should show Stopping before the host is told.");
            requests++;
        };
        using var window = new Fixture(new StackPanel { Children = { step } });
        var stop = Parts<BusyButton>(step).Single();
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(stop.IsKeyboardFocused, "Tab does not reach the button.");
        window.Press(Key.Enter);
        window.Press(Key.Enter);
        window.Invoke("Stop copying Copy files");
        window.Render();
        Equal(1, requests, "Stopping was requested more than once.");
        Check(stop is { IsKeyboardFocused: true, IsEnabled: true, IsVisible: true }, "The keyboard should stay on the button while the work stops.");
        Equal("Copy files · Stopping 40\u00a0%", string.Join('|', window.Heard()), "Stopping should be announced.");
        (step.State, step.Message) = (StepState.Cancelled, "Nothing changed.");
        window.Render();
        Check(!stop.IsVisible && step.IsKeyboardFocused, "The keyboard should rest on the step after its button goes away, not on " + Keyboard.FocusedElement + ".");
        Check(HasOutline(step), "The step has the keyboard without showing it.");
        window.Press(Key.Tab);
        Check(window.After.IsKeyboardFocused, "Tab should continue after the step.");
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(window.After.IsKeyboardFocused, "A finished step should not be a tab stop.");
    }

    private static void Steps()
    {
        var steps = new StepList();
        var read = steps.Add("read", "Read");
        var copy = steps.Add("copy", "Copy");
        steps.Add("check", "Check");
        using var window = new Fixture(steps);
        Check(steps.Steps.Count == 3 && steps["copy"] == copy && steps.Steps.All(step => step.State == StepState.Waiting), "The steps are wrong.");
        read.State = StepState.Complete;
        (copy.State, copy.Percent) = (StepState.Running, 5);
        window.Render();
        Equal(1, Parts<ProgressBar>(steps).Count(bar => bar.IsVisible), "Only the running step should have a bar.");
        Throws<ArgumentException>(() => steps.Add("copy", "Again"), "A key was accepted twice.");
        Throws<KeyNotFoundException>(() => _ = steps["missing"], "A missing step went unnoticed.");
        var own = new ProgressStep("Clean up", StepState.Complete);
        steps.Children.Add(own);
        window.Render();
        Check(steps.Steps.Count == 4 && steps.Steps[3] == own && own.IsVisible && Math.Abs(own.ActualWidth - copy.ActualWidth) < 1, "A step of your own is no step of the list.");
        steps.Clear();
        Check(steps.Steps.Count == 0 && steps.Add("copy", "Copy") != copy, "The list was not cleared.");
    }

    private static void Fields()
    {
        var input = new TextBox();
        var field = new Field("_Name of the disk", input, "Letters and numbers.");
        var second = new Field("Second", new TextBox());
        using var window = new Fixture(new StackPanel { Children = { field, second } });
        TextBlock Line() => Parts<TextBlock>(field).Last(text => text.FontSize == 14);
        Check(window.Find("Name of the disk", ControlType.Edit) is not null, "The input has no name.");
        Check(Line() is { IsVisible: true, Text: "Letters and numbers." } && Line().Foreground == Colour("text-muted"), "The help is missing.");
        double height = field.ActualHeight;
        window.Press(Key.N, with: ModifierKeys.Alt);
        Check(input.IsKeyboardFocused, "Alt and the marked letter do not lead to the input, but to " + Keyboard.FocusedElement + ".");
        window.Heard();
        field.Error = "Enter a name.";
        Equal("Enter a name.", string.Join('|', window.Heard()), "The error should be announced once.");
        Check(Line().Text == "Enter a name." && Line().Foreground == Colour("negative") && Parts<Symbol>(field).Any(sign => sign is { IsVisible: true, Glyph: "error" }), "The error does not show.");
        Check(Theme.GetIsInvalid(input) && Part<Border>(input, "Outline").BorderBrush == Colour("negative"), "The input is not drawn as wrong.");
        Equal("Enter a name.", AutomationProperties.GetHelpText(input), "The error is not read with the input.");
        Equal(height, field.ActualHeight, "An error in one line should not move the page.");
        field.Error = "";
        window.Render();
        Check(Line().Text == "Letters and numbers." && !Theme.GetIsInvalid(input) && AutomationProperties.GetHelpText(input) == "Letters and numbers.", "The help did not come back.");
        Check(second.ActualHeight < height, "A field without help should not leave room for it.");
        InEveryTheme(window, mode => Check(Line().Foreground == Colour("text-muted"), $"The help ignores {mode}."));
    }

    private static void Paths()
    {
        var input = new TextBox { Text = "first" };
        string? answer = null;
        int asked = 0;
        var path = new PathField("Report folder", input, _ => { asked++; return answer; }) { Help = "A folder on this computer." };
        using var window = new Fixture(new StackPanel { Children = { path } });
        input.Focus();
        window.Press(Key.F4);
        Check(asked == 1 && input.Text == "first" && input.IsKeyboardFocused, "A cancelled choice should change nothing.");
        answer = "second";
        Check(path.Browse.ToolTip is ToolTip, "The button to browse lost its hint.");
        window.Click(path.Browse);
        Check(asked == 2 && input.Text == "second", "The chosen path is missing.");
        path.Error = "This folder is read-only.";
        window.Render();
        Check(Parts<TextBlock>(path).Any(text => text is { IsVisible: true, Text: "This folder is read-only." }) && Theme.GetIsInvalid(input), "The error does not show.");
    }

    private static void Searches()
    {
        var search = new SearchField("Search disks") { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, ClearText = "Clear the words" };
        var like = new TextBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var form = new SidePanel { Title = "Form", Body = new StackPanel { Children = { search, like } } };
        var layout = new PanelLayout(new Button { Content = "Open" });
        using var window = new Fixture(layout, 1200);
        layout.Open(form);
        window.Render();
        var clear = Part<Button>(search, "PART_Clear");
        var hint = Part<TextBlock>(search, "Hint");
        Equal(like.ActualHeight, search.ActualHeight, "The search field has another height than a text field.");
        Check(search.IsKeyboardFocused && hint.IsVisible && !clear.IsVisible, "An empty search should show its hint and no cross.");
        Equal("Edit", window.Find("Search disks")?.Type, "The search has no name.");
        Check(Math.Abs(hint.TranslatePoint(new Point(), search).X - search.GetRectFromCharacterIndex(0).X) < 2.5, "The hint does not stand where the words will be.");
        double height = search.ActualHeight;
        search.Text = "Photos";
        window.Render();
        Check(!hint.IsVisible && clear.IsVisible && search.ActualHeight == height, "With words there should be a cross, no hint and the same height.");
        Equal("Button", window.Find("Clear the words")?.Type, "A screen reader cannot find the cross.");
        window.Press(Key.Tab);
        Check(clear.IsKeyboardFocused && HasOutline(clear) && !Part<Border>(search, "Ring").IsVisible, "Tab should lead to the cross, not to " + Keyboard.FocusedElement + ".");
        window.Press(Key.Enter);
        Check(search is { Text: "", IsKeyboardFocused: true }, "The cross should clear the words and give the keyboard back.");
        window.Press(Key.Tab);
        Check(like.IsKeyboardFocused, "Without a cross Tab should leave the field.");
        search.Text = "Photos";
        window.Render();
        window.Click(clear);
        Check(search is { Text: "", IsKeyboardFocused: true }, "A click on the cross should clear the words.");
        search.Text = "Music";
        window.Press(Key.Escape, up: false);
        window.Press(Key.Escape, up: false);
        Check(search.Text == "" && layout.Panel == form, "A held Escape should only clear the words.");
        window.Press(Key.Escape, down: false);
        window.Press(Key.Escape);
        Check(layout.Panel is null, "The next Escape should close the panel.");
        layout.Open(form);
        InEveryTheme(window, mode => Check(hint.Foreground == Colour("text-muted") && search.Background == like.Background, $"The search ignores {mode}."));
    }

    private static void Output()
    {
        var output = new OutputText { Height = 200 };
        using var window = new Fixture(new StackPanel { Children = { output } });
        output.AddLine("One");
        output.AddLine("Two");
        window.Render();
        Equal("One|Two", string.Join('|', output.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)), "The lines are wrong.");
        Equal(20d, output.GetRectFromCharacterIndex(output.GetCharacterIndexFromLineIndex(1)).Y - output.GetRectFromCharacterIndex(0).Y, "The lines are not 20 apart.");
        bool AtEnd() => output.VerticalOffset + output.ViewportHeight >= output.ExtentHeight - 1;
        for (int i = 0; i < 100; i++) output.AddLine("Line " + i);
        window.Render();
        Check(output.ExtentHeight > output.ViewportHeight && AtEnd(), "New lines are not in view.");
        output.ScrollToVerticalOffset(100);
        window.Render();
        output.AddLine("More");
        window.Render();
        Equal(100d, output.VerticalOffset, "The output moved although the person was reading.");
        output.ScrollToEnd();
        window.Render();
        output.AddLine("Last");
        window.Render();
        Check(AtEnd(), "Back at the end new lines should be in view again.");
        output.Select(0, 3);
        double before = output.VerticalOffset;
        output.AddLine("After a selection");
        window.Render();
        Check(output.SelectedText == "One" && output.VerticalOffset == before, "New lines disturbed the selection.");
        output.Clear();
        window.Render();
        output.Text = string.Join('\n', Enumerable.Range(0, 100));
        window.Render();
        Equal(0d, output.VerticalOffset, "A whole text should show its beginning.");
        output.Clear();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 10000; i++) output.AddLine($"{i:00000} /data/projects/drawing.svg");
        window.Render();
        Check(output.LineCount >= 10000 && AtEnd(), "10,000 lines did not arrive.");
        Check(watch.Elapsed < TimeSpan.FromSeconds(2), $"10,000 lines took {watch.ElapsedMilliseconds} ms.");
        output.Focus();
        window.Press(Key.X);
        Check(output.IsReadOnly && output.LineCount >= 10000, "The output can be changed.");
    }

    private static void EmptyPages()
    {
        int done = 0;
        var add = new Button { Content = "Add a disk" };
        add.Click += (_, _) => done++;
        var page = new EmptyPage("physicalDrive", "No disks yet", "Attach one to start.", add);
        using var window = new Fixture(page);
        Equal("Text", window.Find("No disks yet")?.Type, "The heading cannot be read.");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Enter);
        Equal(1, done, "The button of the page cannot be reached.");
        page.IsRunning = true;
        window.Render();
        Check(Ring(page) is { IsVisible: true } && !Parts<Symbol>(page).First().IsVisible, "While it looks for something the page should show a turning ring.");
        page.IsRunning = false;
        page.Text = "";
        window.Render();
        Check(Parts<Symbol>(page).First().IsVisible && !Parts<TextBlock>(page).Any(text => text is { IsVisible: true, Text: "" }), "An empty sentence takes room.");
        InEveryTheme(window, mode => Check(Parts<Border>(page).First().Background == Colour("accent-soft") && Parts<Border>(page).First().BorderBrush == Colour("outline"), $"The page ignores {mode}."));
    }

    private static void Titles()
    {
        var state = new RowState { Label = "Never copied", State = State.Inactive };
        var both = new RecordTitle("key", "GitHub with a name that is much too long for this narrow place", state) { Detail = "Work laptop", Mark = "Default" };
        var plain = new RecordTitle("key", "GitLab");
        using var window = new Fixture(new StackPanel { Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Children = { both, plain } });
        TextBlock Words(string text) => Parts<TextBlock>(both).First(block => block.Text == text);
        double Left(FrameworkElement part) => part.TranslatePoint(new Point(), both).X;
        double Top(FrameworkElement part) => part.TranslatePoint(new Point(), both).Y;
        var (name, mark, detail) = (Parts<TextBlock>(both).First(block => block.Text.StartsWith("GitHub")), Words("Default"), Words("Work laptop"));
        Check(mark.IsVisible && Left(mark) + mark.ActualWidth <= both.ActualWidth && Left(name) + name.ActualWidth < Left(mark), "The mark should stay beside a name that is cut.");
        Check(detail.IsVisible && Left(state) > Left(detail) + detail.ActualWidth && Math.Abs(Top(state) - Top(detail)) < 6, "The text and the state should be in one line.");
        // Where the longest word of the name has no room beside the mark, the mark goes under it. No word is parted.
        (both.Title, both.Width) = ("GitHub", 118);
        window.Render();
        var whole = Parts<TextBlock>(both).First(block => block.Text == "GitHub");
        Check(Top(mark) >= Top(whole) + whole.ActualHeight - 1 && whole.ActualHeight <= whole.FontSize * 2, "The mark should go under a name that has no room beside it.");
        (both.Title, both.Width) = ("GitHub with a name that is much too long for this narrow place", double.NaN);
        window.Render();
        both.Detail = both.Mark = "";
        window.Render();
        Check(!mark.IsVisible && Math.Abs(Left(state) - Left(name)) < 1, "Without a text the state should start below the name.");
        Check(Parts<TextBlock>(plain).Count(text => text.IsVisible) == 1, "A title without a second line leaves room for it.");
        InEveryTheme(window, mode => Check(detail.Foreground == Colour("text-muted") && ((Border)mark.Parent) is { Background: null } line && line.BorderBrush == Colour("border"), $"The title ignores {mode}."));
    }

    private static void HeldKey()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(40));
        var chosen = new List<string>();
        list.Chosen += folder => chosen.Add(folder.Id);
        list.Activated += folder => chosen.Add("open " + folder.Id);
        using var window = new Fixture(list);
        window.Before.Focus();
        window.Press(Key.Tab);
        for (int i = 0; i < 6; i++) window.Press(Key.Down, up: false);
        Equal("Folder 006", FocusedRow(), "The held key did not move through the rows.");
        Equal("f1", string.Join(',', chosen), "A held key should not report the rows it passes.");
        window.Press(Key.Down, down: false);
        Equal("f1,f6", string.Join(',', chosen), "The row where the key was let go should be reported once.");
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal("f1,f6", string.Join(',', chosen), "The row was reported again.");
        for (int i = 0; i < 3; i++) window.Press(Key.Down, up: false);
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal("f1,f6,f7,f9", string.Join(',', chosen), "A pause should report the row although the key is still down.");
        window.Press(Key.Down, up: false);
        list.ChosenId = "f2";
        window.Press(Key.Down, down: false);
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal("f1,f6,f7,f9", string.Join(',', chosen), "A row chosen by the application was reported.");
        Equal("Folder 002", FocusedRow(), "The keyboard should move along to the row that the application chose.");
        window.Press(Key.Enter);
        Equal("open f2", chosen[^1], "Enter opens the wrong row.");
        window.Before.Focus();
        list.ChosenId = "f4";
        Check(window.Before.IsKeyboardFocused, "Choosing a row took the keyboard from another place.");
    }

    private static void WidePanels()
    {
        var (_, layout, _, _) = Page();
        var body = new TextBox { Text = "Words" };
        var save = new Button { Content = "Save" };
        var form = new SidePanel { Title = "Copy a key", IsWide = true, Body = body };
        form.SetButtons(new Button { Content = "Cancel" }, save);
        using var window = new Fixture(layout, 1300, 640);
        layout.Open(form);
        window.Render();
        double Right(FrameworkElement part) => part.TranslatePoint(new Point(part.ActualWidth, 0), form).X;
        Check(form.ActualWidth > 1100, "The panel should cover the list.");
        // WPF may round a width up to the next pixel.
        Check(body.ActualWidth is > 700 and <= 761, $"The content is {body.ActualWidth} wide.");
        Check(Math.Abs(Right(save) - Right(body)) < 1, "The buttons do not end where the content ends.");
        Check(form.Body == body, "The panel changed its content.");
        form.ContentWidth = 1000;
        window.Render();
        Check(body.ActualWidth is > 900 and <= 1001, $"A wider content is {body.ActualWidth} wide.");
        form.IsWide = false;
        window.Render();
        Check(body.ActualWidth is > 300 and < 400, "Beside the list the content should fill the panel.");
        Throws<ArgumentOutOfRangeException>(() => form.ContentWidth = 0, "A width of nothing was accepted.");
    }

    private static void PanelsAndTabs()
    {
        RecordList<Folder> List(string name)
        {
            var list = new RecordList<Folder>(name, folder => folder.Id, folder => folder.Name) { Height = 260 };
            list.AddText("Name", folder => folder.Name);
            list.SetItems(Folders(5));
            return list;
        }
        var (keys, servers) = (List("Keys"), List("Servers"));
        var tabs = new TabControl { Items = { new TabItem { Header = "Keys", Content = keys }, new TabItem { Header = "Servers", Content = servers } } };
        var layout = new PanelLayout(tabs);
        var details = new SidePanel { Title = "Details", Body = new TextBox() };
        using var window = new Fixture(layout, 1200, 640);
        window.Click(Parts<ListBoxItem>(keys).ElementAt(2));
        layout.Open(details);
        window.Press(Key.Escape);
        Check(FocusedRow() == "Folder 002" && Parts<ListBoxItem>(keys).ElementAt(2).IsKeyboardFocused, "Closing should lead back to the row, not to " + Keyboard.FocusedElement + ".");
        layout.Open(details);
        servers.ChosenId = "f3";
        tabs.SelectedIndex = 1;
        window.Render();
        details.Body!.Focus();
        layout.Close();
        window.Render();
        Check(tabs.SelectedIndex == 1 && servers.IsKeyboardFocusWithin && FocusedRow() == "Folder 003", "After another tab was chosen, closing should lead to its list, not to " + Keyboard.FocusedElement + ".");
        layout.Open(details);
        details.Body = new Button { Content = "Next" };
        window.Render();
        Check(details.IsKeyboardFocused, "Without a field the panel itself should keep the keyboard, not " + Keyboard.FocusedElement + ".");
        details.Body = new TextBox();
        window.Render();
        Check(details.Body.IsKeyboardFocused, "New content should take the keyboard, not " + Keyboard.FocusedElement + ".");
        servers.SetItems(Folders(2));
        layout.Close();
        window.Render();
        Check(servers.IsKeyboardFocusWithin, "Without the row the list should have the keyboard, not " + Keyboard.FocusedElement + ".");
    }
}
