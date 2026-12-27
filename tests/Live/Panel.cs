using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jsy.Desktop;
using Ellipse = System.Windows.Shapes.Ellipse;

/// <summary>What stands inside a panel or around a list: facts, lines, choices, and the pages that give them their places.</summary>
internal static partial class LiveChecks
{
    private static double Left(FrameworkElement part, UIElement root) => part.TranslatePoint(new Point(), root).X;
    private static double Right(FrameworkElement part, UIElement root) => part.TranslatePoint(new Point(part.ActualWidth, 0), root).X;
    private static double Top(FrameworkElement part, UIElement root) => part.TranslatePoint(new Point(), root).Y;
    private static double Bottom(FrameworkElement part, UIElement root) => part.TranslatePoint(new Point(0, part.ActualHeight), root).Y;
    private static bool Near(double one, double other) => Math.Abs(one - other) < 1.01;
    /// <summary>The turning ring is not public, so it is found by its name.</summary>
    private static Control? Ring(DependencyObject root) => Parts<Control>(root).SingleOrDefault(part => part.GetType().Name == "Spinner");
    private static TextBlock Line(DependencyObject root, string text) => Parts<TextBlock>(root).First(line => line.Text == text);

    private static void PanelFocus()
    {
        var (_, layout, _, add) = Page();
        var name = new TextBox();
        var keep = new CheckBox { Content = "Keep it" };
        var form = new SidePanel { Title = "New key", Body = new StackPanel { Children = { name, keep } } };
        int pressed = 0;
        var next = new Button { Content = "Next" };
        var done = new Button { Content = "Done" };
        var second = new TextBox();
        next.Click += (_, _) =>
        {
            form.Body = second;
            form.SetButtons(new Button { Content = "Cancel" }, done);
        };
        done.Click += (_, _) =>
        {
            pressed++;
            form.Body = Text("The key was made.");
            form.SetButtons(new Button { Content = "Close" });
        };
        form.SetButtons(new Button { Content = "Cancel" }, next);
        using var window = new Fixture(layout, 1200, 640);
        add.Focus();
        layout.Open(form);
        keep.Focus();
        layout.Close();
        layout.Open(form);
        Check(keep.IsKeyboardFocused, "A kept form should go on at its tick box, not on " + Keyboard.FocusedElement + ".");
        next.Focus();
        window.Press(Key.Enter);
        Check(second.IsKeyboardFocused, "After a step the keyboard should be in the first field, not on " + Keyboard.FocusedElement + ".");
        done.Focus();
        window.Press(Key.Enter);
        Check(form.IsKeyboardFocused && HasOutline(form), "Without a field the panel should have the keyboard and show it, not " + Keyboard.FocusedElement + ".");
        window.Press(Key.Enter);
        Check(pressed == 1 && layout.Panel == form, "Another Enter pressed a button that the person did not choose.");
        window.Press(Key.Tab);
        Check(Keyboard.FocusedElement is Button inside && form.IsAncestorOf(inside), "Tab should go on inside the panel, not to " + Keyboard.FocusedElement + ".");
        done.Focus();
        form.Body = Text("Other words");
        form.SetButtons(done);
        window.Press(Key.Escape);
        Check(layout.Panel is null && add.IsKeyboardFocused, "Escape should still close the panel after its content changed. The keyboard is on " + Keyboard.FocusedElement + ".");
    }

    private static void Stacks()
    {
        var first = new TextBox { Margin = new Thickness(50) };
        var second = new TextBox();
        var heading = Words.Section("A key");
        var (one, two) = (new Fact("Type", "Ed25519"), new Fact("A rather long name", "Value"));
        var (above, below) = (Words.Body("Words"), Words.Small("More words"));
        var button = new Button { Content = "Save" };
        var hidden = new TextBox { Visibility = Visibility.Collapsed };
        var stack = new Stack(first, second, hidden, heading, one, two, above, below, button);
        using var window = new Fixture(new StackPanel { Children = { stack } });
        double Room(FrameworkElement upper, FrameworkElement lower) => Math.Round(Top(lower, stack) - Bottom(upper, stack), 1);
        Check(Near(Top(first, stack), 0) && Near(Left(first, stack), 0) && Near(first.ActualWidth, stack.ActualWidth), "The margin of a part should not count.");
        Equal(14d, Room(first, second), "The usual room is wrong.");
        Equal(32d, Room(second, heading), "A heading should have more room above it, and a hidden part none.");
        Equal(8d, Room(heading, one), "A fact should stand close below its heading.");
        Equal(10d, Room(one, two), "The room between two facts is wrong.");
        Equal(4d, Room(above, below), "Small text should stay with the text above it.");
        Check(button.ActualWidth < 120 && Near(Left(button, stack), 0), "A button should keep its own width.");
        Check(Near(Left(Line(one, "Ed25519"), stack), 0) && Near(Top(Line(one, "Ed25519"), one), Bottom(Line(one, "Type"), one)), "The value of a fact should stand below its name.");
        hidden.Visibility = Visibility.Visible;
        window.Render();
        Equal(14d, Room(second, hidden), "A part that appears should get its room.");
        stack.Gap = Gap.Wide;
        window.Render();
        Equal(32d, Room(first, second), "The wide room is wrong.");
        Equal("Text", window.Find("A key")?.Type, "The heading cannot be read.");
        Equal(AutomationHeadingLevel.Level3, AutomationProperties.GetHeadingLevel(heading), "The heading is none for a screen reader.");
    }

    private static void RowEnds()
    {
        var search = new TextBox();
        var add = new Button { Content = "Add a disk" };
        var ends = new Ends(search, add);
        var words = Words.Body("A line of words that is long enough to need more than one line in a narrow place.");
        var wide = new Button { Content = "A button with many words on it" };
        var broken = new Ends(words, wide);
        var cluster = new Cluster(new Button { Content = "First" }, new Button { Content = "Second" }, new Button { Content = "Third" });
        var host = new StackPanel { Width = 700, Children = { ends, broken, cluster } };
        using var window = new Fixture(host, 800);
        Check(Near(Right(add, ends), 700) && Near(Right(search, ends), Left(add, ends) - 12), "The two ends are not at the ends.");
        Check(Near(Right(wide, broken), 700), "A long button has room in a wide place.");
        // Words that change in place get the room that they need now, not the room of the words before.
        var changing = new TextBlock { Text = "Add a disk" };
        add.Content = changing;
        window.Render();
        double narrow = add.ActualWidth;
        foreach (string text in (string[])["Add a disk that is much larger", "Add"])
        {
            changing.Text = text;
            window.Render();
            Check(LayoutInformation.GetLayoutClip(add) is null && LayoutInformation.GetLayoutClip(changing) is null && Near(Right(add, ends), 700) && Near(Right(search, ends), Left(add, ends) - 12) && add.ActualWidth > narrow == text.Length > 10, $"The button with \"{text}\" is {add.ActualWidth} wide.");
        }
        changing.Text = "Add a disk";
        var buttons = cluster.Children.Cast<Button>().ToArray();
        Check(Near(Left(buttons[1], cluster) - Right(buttons[0], cluster), 8) && Near(Top(buttons[2], cluster), 0), "The buttons are not beside each other.");
        host.Width = 200;
        window.Render();
        Check(Near(Right(add, ends), 200) && Top(add, ends) < 4, "A short button should keep its place.");
        Check(Near(Left(wide, broken), 0) && Near(Top(wide, broken), Bottom(words, broken) + 8), "A long button should go below the words.");
        Check(Near(Left(buttons[2], cluster), 0) && Near(Top(buttons[2], cluster), Bottom(buttons[0], cluster) + 8), "What does not fit should go to the next line.");
    }

    private static void Facts()
    {
        var fact = new Fact("Fingerprint", "SHA256:uW1x0mVd3Yb8q5nJp7Zr2sTk9LcAeHf4GiQoBvCwXyU") { CanCopy = true };
        var state = new RowState { State = State.Caution, Label = "None" };
        var own = new Fact("Passphrase", state);
        var stack = new Stack(fact, own) { Width = 360 };
        using var window = new Fixture(new StackPanel { Children = { stack } });
        var copy = Parts<CopyButton>(fact).Single();
        var value = Line(fact, fact.Value);
        Equal("Group", window.Find("Fingerprint", ControlType.Group)?.Type, "The fact has no name.");
        Check(value.ActualHeight > 40 && Near(Right(copy, fact), 360), "A long value should wrap beside the button.");
        Equal("Button", window.Find("Copy Fingerprint")?.Type, "The button has no name.");
        double width = copy.ActualWidth;
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(copy.IsKeyboardFocused && HasOutline(copy), "The button cannot be reached.");
        window.Press(Key.Enter);
        Equal(fact.Value, Clipboard.GetText(), "The value was not copied.");
        Check(Line(copy, "Copied").IsVisible && !Line(copy, "Copy").IsVisible && copy.ActualWidth == width && copy.IsKeyboardFocused, "The button should say so in its place.");
        Equal("Copied", string.Join('|', window.Heard()), "The result should be announced once.");
        window.Wait(TimeSpan.FromSeconds(2.2));
        Check(Line(copy, "Copy").IsVisible, "The button should offer to copy again.");
        fact.Value = "";
        window.Render();
        Check(!copy.IsVisible && fact.IsKeyboardFocused, "Without a value there is nothing to copy. The keyboard is on " + Keyboard.FocusedElement + ".");
        var show = new Button { Content = "Show" };
        fact.Value = "Short";
        fact.SetButtons(show);
        window.Render();
        Check(copy.IsVisible && Left(show, fact) > Right(copy, fact) && show.Foreground == Colour("accent") && show.FontSize == 14, "Another small button should stand after the first.");
        fact.State = State.Error;
        Check(Line(fact, "Short").Foreground == Colour("negative") && state.IsVisible, "The state or the own element does not show.");
        Check(Near(Left(Line(fact, "Short"), fact), 0) && Near(Top(Line(fact, "Short"), fact), Bottom(Line(fact, "Fingerprint"), fact)) && Line(fact, "Fingerprint").FontSize == 14, "The value should stand below its small name.");
        InEveryTheme(window, mode => Check(Line(fact, "Fingerprint").Foreground == Colour("text-muted"), $"The fact ignores {mode}."));
    }

    private static void PanelLines()
    {
        var unload = new Button { Content = "Unload" };
        unload.SetResourceReference(FrameworkElement.StyleProperty, "Link");
        var line = new PanelLine("server", "Build server", "builds.example", unload);
        var plain = new PanelLine("", "No symbol", end: "Ready");
        var tick = Choice.Tick("Documents", "1,284 files");
        var ticked = new PanelLine(tick, "2.1 GB");
        var open = new LineButton("restore", "Earlier versions", "Every change keeps a copy.", "3 files");
        int pressed = 0;
        open.Click += (_, _) => pressed++;
        var stack = new Stack(line, plain, ticked, open) { Width = 380 };
        using var window = new Fixture(new StackPanel { Children = { stack } });
        Equal("Group", window.Find("Build server", ControlType.Group)?.Type, "The line has no name.");
        Check(Near(Right(unload, line), 380) && Near(Left(Line(line, "Build server"), line), 30) && Line(line, "builds.example").Foreground == Colour("text-muted"), "The line is drawn wrongly.");
        Check(Near(Left(Line(plain, "No symbol"), plain), 0) && Near(Right(Line(plain, "Ready"), plain), 380), "Without a symbol the words should start at the edge.");
        Check(Near(Bottom(line, stack), Top(plain, stack)) && Near(Left(tick, ticked), 0), "The lines should stand directly below each other.");
        var sign = Parts<Symbol>(line).First();
        line.State = State.Caution;
        Check(sign.Foreground == Colour("warning"), "The symbol did not follow the state.");
        unload.Focus();
        line.End = new Button { Content = "Compare both keys and choose one of them" };
        window.Render();
        Check(line.IsKeyboardFocused, "The line should keep the keyboard when its button goes away, not " + Keyboard.FocusedElement + ".");
        var compare = (Button)line.End;
        Check(Near(Left(compare, line), 30) && Top(compare, line) > Bottom(Line(line, "builds.example"), line), "A long button should stand below the words.");

        Check(Near(open.ActualWidth, 380) && Parts<Symbol>(open).Last().Glyph == "arrowRight", "The line that can be pressed is drawn wrongly.");
        Equal("Button", window.Find("Earlier versions · 3 files")?.Type, "The line that can be pressed is not read with the words at its end.");
        var checking = new RowState { Label = "Checking" };
        open.End = checking;
        window.Render();
        checking.Label = "Checked";
        window.Render();
        Equal("Button", window.Find("Earlier versions · Checked")?.Type, "The state at the end is not read as it is now.");
        AutomationProperties.SetName(open, "Older copies");
        Equal("Button", window.Find("Older copies")?.Type, "The name of the application should win.");
        AutomationProperties.SetName(open, open.Title);
        open.End = null;
        window.Render();
        Equal("Button", window.Find("Earlier versions")?.Type, "Without an end the title is the name.");
        Equal("Every change keeps a copy.", AutomationProperties.GetHelpText(open), "The second line is not read.");
        open.Focus();
        window.Press(Key.Enter);
        window.Click(open, new Point(200, 12));
        Equal(2, pressed, "The line should answer over its whole width.");
        open.IsEnabled = false;
        InEveryTheme(window, mode => Check(Line(open, "Earlier versions").Foreground == Colour("disabled") && Line(line, "Build server").Foreground == Colour("text"), $"The lines ignore {mode}."));
        Throws<ArgumentException>(() => line.End = 5, "A number was accepted as an element.");
    }

    private static void ChosenLines()
    {
        var tick = Choice.Tick("id_rsa_lab", "RSA 4096");
        var word = new TextBox();
        var state = new RowState { Label = "In the vault" };
        var found = new PanelLine(tick, state, word);
        var next = new PanelLine("", "Next");
        var other = new Button { Content = "Other vaults" };
        var box = new PanelLine("vault", "Personal keys", @"D:\Vaults\Personal keys.vault", other);
        var field = new TextBox();
        var stack = new Stack(found, next, box, field) { Width = 400 };
        using var window = new Fixture(new StackPanel { Children = { stack } });
        Check(!word.IsVisible && Near(Right(state, found), 400), "The field of a line without a tick should not show, and its state stands at the right.");
        tick.IsChecked = true;
        window.Render();
        Check(word.IsVisible && Near(Left(word, found), 32) && Near(Right(word, found), 400) && Top(word, found) >= Bottom(tick, found) + 6, $"The field should stand below the words of its line, not at {Left(word, found)}, {Top(word, found)} to {Right(word, found)} below {Bottom(tick, found)}.");
        Check(Near(Bottom(found, stack), Top(next, stack)), "The next line should follow at once.");
        word.Focus();
        tick.IsChecked = false;
        window.Render();
        Check(!word.IsVisible && tick.IsKeyboardFocused, "The keyboard should stay at the tick box when the field goes away, not on " + Keyboard.FocusedElement + ".");

        Check(Near(Bottom(next, stack), Top(box, stack)), "Without a box it is a line like the others.");
        box.IsBoxed = true;
        window.Render();
        Check(Near(Top(box, stack), Bottom(next, stack) + 14) && Near(Top(field, stack), Bottom(box, stack) + 14), "The box should stand apart from the lines and fields.");
        Check(box.CornerRadius.TopLeft == 12 && box.BorderThickness == new Thickness(1) && Near(Right(other, box), 400 - 12) && Near(Left(Line(box, "Personal keys"), box), 51), "The box is drawn wrongly.");
        Check(Parts<Symbol>(box).First().Foreground == Colour("accent") && Line(box, "Personal keys").FontWeight == FontWeights.SemiBold, "The symbol or the title of the box is too quiet.");
        Equal("Group", window.Find("Personal keys", ControlType.Group)?.Type, "The box has no name.");
        InEveryTheme(window, mode => Check(box.Background == Colour("surface-soft") && box.BorderBrush == Colour("quiet-line"), $"The box ignores {mode}."));
        box.State = State.Caution;
        Check(Parts<Symbol>(box).First().Foreground == Colour("warning"), "The symbol in the box did not follow the state.");
        (box.State, box.IsBoxed) = (State.Normal, false);
        window.Render();
        Check(Near(Bottom(next, stack), Top(box, stack)) && box.Background is null && Parts<Symbol>(box).First().Foreground == Colour("text-muted"), "The box did not become a line again.");
    }

    private static void ChoiceWords()
    {
        var folder = new TextBox();
        var near = Choice.Pick("place", "Next to it", "Fast.");
        var other = Choice.Pick("place", "Another folder");
        var tick = Choice.Tick("Check the copy", "Reads every file again.");
        var like = new CheckBox { Content = "Plain" };
        var stack = new Stack(Choice.Group("Place", near, Choice.With(other, folder)), tick, like) { Width = 400 };
        near.IsChecked = true;
        using var window = new Fixture(new StackPanel { Children = { stack } });
        Equal("Group", window.Find("Place", ControlType.Group)?.Type, "The choices have no common name.");
        Equal("RadioButton", window.Find("Next to it", ControlType.RadioButton)?.Type, "A choice has no name.");
        Equal("Reads every file again.", window.Ask("Check the copy", node => node.Current.HelpText), "The explanation is not read.");
        Check(!folder.IsVisible, "The field of another choice should not show.");
        window.Click(other);
        Check(other.IsChecked == true && near.IsChecked == false && folder.IsVisible && Near(Left(folder, other), 32), "The field should appear below the words of its choice.");
        folder.Focus();
        near.IsChecked = true;
        window.Render();
        Check(!folder.IsVisible && other.IsKeyboardFocused, "The keyboard should stay at the choice when its field goes away, not on " + Keyboard.FocusedElement + ".");
        var second = Line(tick, "Reads every file again.");
        window.Click(tick, new Point(60, tick.ActualHeight - 8));
        Check(tick.IsChecked == true, "A press on the explanation should tick the box.");
        Check(Near(Left(Line(tick, "Check the copy"), tick), 32) && Near(Left(second, tick), 32), "Both lines should begin at the same place.");
        Choice.Explain(tick, "");
        window.Render();
        Check(!second.IsVisible && AutomationProperties.GetHelpText(tick) == "" && Near(tick.ActualHeight, like.ActualHeight), "Without an explanation it should look like any other tick box.");
        Throws<ArgumentException>(() => Choice.Explain(like, "Words"), "A box that was made in another way was accepted.");
        Choice.Explain(tick, "Reads every file again.");
        InEveryTheme(window, mode => Check(second.Foreground == Colour("text-muted"), $"The explanation ignores {mode}."));
        tick.IsEnabled = false;
        window.Render();
        Check(second.Foreground == Colour("disabled"), "A choice that is off should look so.");
    }

    private static void Switches()
    {
        var on = Choice.Switch("Keep deleted files", "For 30 days.");
        var off = Choice.Switch("Copy hidden files");
        var stack = new Stack(on, off) { Width = 400 };
        using var window = new Fixture(new StackPanel { Children = { stack } });
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(on.IsKeyboardFocused && HasOutline(on), "The switch does not show the keyboard.");
        window.Press(Key.Space);
        Check(on.IsChecked == true, "Space does not switch it on.");
        Equal("CheckBox", window.Find("Keep deleted files", ControlType.CheckBox)?.Type, "The switch has no name.");
        Equal("For 30 days.", window.Ask("Keep deleted files", node => node.Current.HelpText), "The explanation is not read.");
        Equal(new Size(40, 22), Part<Border>(on, "Track").RenderSize, "The switch has the wrong size.");
        Equal(target(), off.ActualHeight + off.Margin.Top + off.Margin.Bottom, "The switch is not as high as other controls.");
        double Knob(CheckBox box) => Part<Ellipse>(box, "Knob") is var knob ? knob.TranslatePoint(new Point(knob.ActualWidth / 2, 0), Part<Border>(box, "Track")).X : 0;
        Check(Near(Knob(on), 29) && Near(Knob(off), 11), "The knob is not on the side of its state.");
        Check(Near(Left(Line(on, "Keep deleted files"), on), 52), "The words should begin 12 after the switch.");
        InEveryTheme(window, mode =>
        {
            Check(Part<Border>(on, "Track").Background == Colour("accent") && Part<Ellipse>(on, "Knob").Fill == Colour("on-accent"), $"The switch that is on ignores {mode}.");
            Check(Part<Border>(off, "Track").Background == Colour("raised") && Part<Ellipse>(off, "Knob").Fill == Colour("border-strong"), $"The switch that is off ignores {mode}.");
        });
        on.IsEnabled = false;
        window.Click(off, new Point(60, off.ActualHeight / 2));
        Check(off.IsChecked == true, "A press on the words should switch it on.");
        Check(Part<Ellipse>(on, "Knob").Fill == Colour("disabled"), "A switch that cannot be used should look so.");

        static double target() => (double)Application.Current.FindResource("target");
    }

    /// <summary>A place that is narrower than the words, such as the second column of a page or a panel with large text.</summary>
    private static void LongWords()
    {
        const string words = "Compare both keys and choose one of them";
        Button Styled(string style)
        {
            var button = new BusyButton { Content = words, HorizontalAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(FrameworkElement.StyleProperty, style.Length > 0 ? style : typeof(Button));
            return button;
        }
        var buttons = new[] { "", "Primary", "Danger", "Quiet", "Link" }.Select(Styled).ToArray();
        ButtonBase[] choices = [new CheckBox { Content = words }, new CheckBox { Content = "_" + words }, new RadioButton { Content = words }, Choice.Tick(words), Choice.Switch(words)];
        var line = new PanelLine("warning", "Old server", "It answers with another key than before.", Styled("Link"));
        var place = new Stack([.. buttons, .. choices, line]) { Width = 240 };
        using var window = new Fixture(new StackPanel { Children = { place } }, height: 1000);
        Equal("", string.Join(" | ", Jsy.Desktop.Testing.Pictures.Cut(window.Window)), "Words are cut in a narrow place:");
        double two = buttons[0].ActualHeight, link = buttons[^1].ActualHeight;
        foreach (var button in buttons.Cast<BusyButton>()) button.IsBusy = true;
        window.Render();
        Equal("", string.Join(" | ", Jsy.Desktop.Testing.Pictures.Cut(window.Window)), "Words are cut beside the ring:");
        foreach (var button in buttons.Cast<BusyButton>()) button.IsBusy = false;
        place.Width = 600;
        window.Render();
        Check(buttons[0].ActualHeight < two - 15 && buttons[^1].ActualHeight < link - 15 && buttons[0].ActualWidth < 400, "With room the words should stand in one line, and the button should be as wide as they are.");
    }

    /// <summary>With large text the first words of a panel can fill it, so its first field is further down.</summary>
    private static void PanelOpensAtTop()
    {
        var (shell, _) = TestShell();
        using var window = new Fixture(shell);
        SidePanel Asking(int sentences)
        {
            var words = Enumerable.Range(1, sentences).Select(i => (UIElement)Words.Body($"Sentence {i} explains what this is for and what happens with the answer."));
            return new SidePanel { Title = "New key", Body = new Stack([.. words, new Field("Name", new TextBox()), new Field("Place", new TextBox())]) };
        }
        var small = Asking(1);
        shell.Open(small);
        window.Render();
        Check(Parts<TextBox>(small).First().IsKeyboardFocused, "A first field in view should have the keyboard.");
        shell.ClosePanel();
        window.Render();
        var tall = Asking(24);
        shell.Open(tall);
        window.Render();
        var view = Parts<ScrollViewer>(tall).First(part => part.ScrollableHeight > 0);
        Check(view.VerticalOffset == 0 && tall.IsKeyboardFocused, $"The panel should open at its top with the keyboard on itself, not at {view.VerticalOffset:0}.");
        for (int i = 0; i < 6 && !Parts<TextBox>(tall).First().IsKeyboardFocused; i++) window.Press(Key.Tab);
        window.Render();
        Check(Parts<TextBox>(tall).First().IsKeyboardFocused && view.VerticalOffset > 0, "Tab should lead to the first field and bring it into view.");
    }

    /// <summary>A window has one main button. While a panel is open, that is the one of the panel.</summary>
    private static void OneMainButton()
    {
        Button Main(string words)
        {
            var button = new BusyButton { Content = words };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            return button;
        }
        Button page = Main("New key"), save = Main("Save"), off = Main("Renew");
        off.IsEnabled = false;
        var layout = new PanelLayout(new Stack(page, off));
        using var window = new Fixture(layout, 1100);
        Check(page.Background == Colour("accent"), "The main button of a page should have the colour of the application.");
        var panel = new SidePanel { Title = "Key", Body = new TextBox() };
        panel.SetButtons(save);
        layout.Open(panel);
        window.Render();
        InEveryTheme(window, mode => Check(page.Background == Colour("button") && page.Foreground == Colour("text") && save.Background == Colour("accent") && off.Foreground == Colour("disabled"), $"Behind a panel the main button of the page should look like a second one, in {mode}."));
        ((BusyButton)page).IsBusy = true;
        window.Render();
        ((BusyButton)page).IsBusy = false;
        layout.Close();
        window.Render();
        Check(page.Background == Colour("accent") && page.Foreground == Colour("on-accent"), "Without the panel it should be the main button again.");
    }

    /// <summary>A scroll bar comes and goes, for example when a search leaves three rows. Nothing at the right edge may move then.</summary>
    private static void BarTakesNoRoom()
    {
        var (shell, _) = TestShell();
        shell.Page = shell.Pages[0];
        using var window = new Fixture(shell);
        var list = Parts<RecordList<Folder>>(shell).First();
        foreach (int width in (int[])[1000, 520])
        {
            shell.Width = width;
            list.SetItems(Folders(60));
            window.Render();
            var scroll = Parts<ScrollViewer>(list).First(part => part.IsVisible);
            var bar = Parts<ScrollBar>(scroll).Single(part => part.Orientation == Orientation.Vertical);
            Check(bar.IsVisible, "The long list should have a scroll bar.");
            double row = Right(Parts<ListBoxItem>(list).First(), shell), edge = Right(bar, shell);
            Check(Left(bar, shell) >= row - 1 && edge <= shell.ActualWidth, $"At {width} the bar stands over the rows: rows end at {row:0}, the bar begins at {Left(bar, shell):0}.");
            list.SetItems(Folders(3));
            window.Render();
            Check(!bar.IsVisible && Near(Right(Parts<ListBoxItem>(list).First(), shell), row), $"At {width} the rows moved when the bar went.");
            Check(Near(Right(Parts<SearchField>(shell).First(field => field.IsVisible), shell), row) || Right(Parts<SearchField>(shell).First(field => field.IsVisible), shell) < row, "The search reaches further than the rows.");
        }
        shell.Width = 1000;
        list.SetItems(Folders(60));
        window.Render();
        // The bar works where it stands now.
        var view = Parts<ScrollViewer>(list).First(part => part.IsVisible);
        var grip = Parts<ScrollBar>(view).Single(part => part.Orientation == Orientation.Vertical);
        window.Click(grip, new Point(7, grip.ActualHeight - 30));
        window.Render();
        Check(view.VerticalOffset > 0, "A press on the bar should scroll the list.");
        TextBlock end = Words.Body("A sentence at the right edge.");
        end.HorizontalAlignment = HorizontalAlignment.Right;
        var filler = new Border { Height = 2000 };
        var panel = new SidePanel { Title = "Long", Body = new StackPanel { Children = { end, filler } } };
        shell.Open(panel);
        window.Render();
        double place = Right(end, shell);
        var side = Parts<ScrollViewer>(panel).First(part => part.ScrollableHeight > 0);
        var its = Parts<ScrollBar>(side).Single(part => part.Orientation == Orientation.Vertical);
        Check(its.IsVisible && Left(its, shell) >= place - 1, "The bar of a panel stands over its words.");
        filler.Height = 10;
        window.Render();
        Check(!its.IsVisible, "A panel with one sentence still has a scroll bar.");
        Check(Near(Right(end, shell), place), $"The words of a panel moved when the bar went: from {place:0.0} to {Right(end, shell):0.0}.");
    }

    /// <summary>A panel slides in. Whoever measures it on the way gets another place each time, so the test window waits until it has arrived.</summary>
    private static void PanelHasArrived()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        for (int round = 0; round < 5; round++)
        {
            var words = Words.Body("A sentence.");
            var panel = new SidePanel { Title = "Short", Body = words };
            shell.Open(panel);
            Equal(Motion.IsOn, panel.CacheMode is not null, "A new panel should move only when Windows shows animations.");
            window.Render();
            double place = Left(words, shell);
            Check(panel.CacheMode is null && panel.Opacity == 1, $"The test window did not wait for the panel. Its words are at {place:0.0}.");
            window.Wait(TimeSpan.FromMilliseconds(300));
            Check(Near(Left(words, shell), place), $"The words were measured at {place:0.0} and stand at {Left(words, shell):0.0}.");
            shell.ClosePanel();
            window.Render();
        }
    }

    /// <summary>A list without records in a low place, for example with the largest text.</summary>
    private static void EmptyListScrolls()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { Height = 180 };
        list.AddText("Name", folder => folder.Name);
        var page = new EmptyPage("search", "No folder has this name", "Search looks at names and places. Clear the search to see all folders again.", new Button { Content = "Clear search" });
        list.Empty = page;
        using var window = new Fixture(new StackPanel { Children = { list } });
        Check(ReferenceEquals(list.Empty, page), "The list should give back what it got.");
        var view = Parts<ScrollViewer>(list).First(part => part.IsVisible && part.IsAncestorOf(page));
        Check(view.ScrollableHeight > 0, "The empty page should scroll.");
        var clear = Parts<Button>(page).Single();
        clear.Focus();
        window.Render();
        Check(clear.TranslatePoint(new Point(0, clear.ActualHeight), list).Y <= 181, "The button should come into view with the keyboard.");
        list.Empty = null;
        list.Empty = page;
        list.SetItems(Folders(3));
        window.Render();
        Check(!page.IsVisible, "With records the list should show again.");
    }

    /// <summary>The steps that lead to a picture lead to a check too.</summary>
    private static void StepsInACheck()
    {
        var (shell, _) = TestShell();
        using var window = new Fixture(shell);
        window.Steps.Page("Second").Row(2);
        Check(shell.Page?.Name == "Second" && Parts<ListBoxItem>(shell).Count(row => row.IsSelected) >= 1, "The steps did not choose the row.");
        RadioButton day = new() { Content = "Every day" }, week = new() { Content = "Every week" };
        shell.Open(new SidePanel { Title = "Plan", Body = new Stack(day, week) });
        window.Steps.Press("Every week");
        Check(week.IsChecked == true && day.IsChecked != true, "Press should choose an option.");
    }

    private static void Links()
    {
        var link = new Button { Content = "Read more" };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Link");
        var busy = new BusyButton { Content = "Search again" };
        busy.SetResourceReference(FrameworkElement.StyleProperty, "Link");
        var words = Words.Body("Words");
        using var window = new Fixture(new Stack(words, link, busy));
        Check(Near(Left(Line(link, "Read more"), link), 0) && link.ActualHeight >= 28, "The words of a link should begin where other text begins.");
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(link.IsKeyboardFocused && HasOutline(link), "The link does not show the keyboard.");
        busy.IsBusy = true;
        window.Render();
        Check(Ring(busy) is { IsVisible: true }, "A link can be busy too.");
        InEveryTheme(window, mode => Check(link.Foreground == Colour("accent"), $"The link ignores {mode}."));
        link.IsEnabled = false;
        window.Render();
        Check(link.Foreground == Colour("disabled"), "A link that is off should look so.");
    }

    private static void Disclosures()
    {
        var log = new TextBox();
        var more = new Disclosure("Show the log", "Hide the log", log);
        using var window = new Fixture(new Stack(more));
        var head = Parts<ToggleButton>(more).Single();
        Check(!log.IsVisible && Parts<Symbol>(more).First().Glyph == "chevronDown", "The content should be hidden first.");
        ExpandCollapseState Now(string name) => window.Ask(name, node => ((ExpandCollapsePattern)node.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Current.ExpandCollapseState);
        Equal(ExpandCollapseState.Collapsed, Now("Show the log"), "A screen reader hears the wrong state.");
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(head.IsKeyboardFocused && HasOutline(head), "The words cannot be reached with Tab, but " + Keyboard.FocusedElement + ".");
        window.Press(Key.Space);
        Check(log.IsVisible && head.IsKeyboardFocused && Line(head, "Hide the log").IsVisible && Parts<Symbol>(more).First().Glyph == "chevronUp", "The content should show, and the words should offer to hide it.");
        Check(Near(Top(log, more), Bottom(head, more) + 8), "The content stands at the wrong place.");
        Equal(ExpandCollapseState.Expanded, Now("Hide the log"), "A screen reader hears the wrong state afterwards.");
        window.Click(head);
        Check(!log.IsVisible, "A click should hide the content again.");
        InEveryTheme(window, mode => Check(head.Foreground == Colour("accent"), $"The words ignore {mode}."));
    }

    private static void Headers()
    {
        var header = new AppHeader("SSH Manager for tests");
        var vault = new MenuButton("Vault", () => [MenuButton.Item("vault", "Another", () => { })]) { Content = new SymbolText("vaultOpen", "Personal keys") };
        Button settings = new() { Content = new SymbolText("adjustments", "Settings") }, help = new() { Content = new SymbolText("help", "Help") }, gone = new() { Content = "Gone", Visibility = Visibility.Collapsed };
        ContextHelp.Set(help, "Opens the guide.");
        object own = help.ToolTip;
        header.Context = vault;
        header.SetButtons(settings, gone, help);
        using var window = new Fixture(header, 900);
        header.VerticalAlignment = VerticalAlignment.Top;
        window.Render();
        TextBlock Of(FrameworkElement part, string text) => Line(part, text);
        var name = Of(header, "SSH Manager for tests");
        Equal(56d, header.ActualHeight, "The header has the wrong height.");
        Check(name.IsVisible && Of(settings, "Settings").IsVisible && Of(help, "Help").IsVisible && Near(Right(help, header), header.ActualWidth - 8) && Near(Left(help, header) - Right(settings, header), 4), $"The wide header ends at {Right(help, header)} of {header.ActualWidth}.");
        Check(Of(vault, "Personal keys").IsVisible && Parts<Symbol>(vault).Last() is { IsVisible: true, Glyph: "chevronDown" }, "The button for what is open should have an arrow.");
        Check(help.ToolTip == own, "A button with a symbol lost its own hint.");
        double wide = settings.ActualWidth;
        var opened = (SymbolText)vault.Content;
        double before = vault.ActualWidth;
        opened.Text = "Personal keys and those of the studio";
        window.Render();
        Check(vault.ActualWidth > before + 60 && LayoutInformation.GetLayoutClip(vault) is null && Of(vault, opened.Text).ActualWidth > 200 && Of(settings, "Settings").IsVisible, "A longer name of what is open should get its room.");
        opened.Text = "Personal keys";
        window.Render();
        Check(vault.ActualWidth == before, "A shorter name should give its room back.");
        window.Window.Width = 460;
        window.Render();
        Check(Top(vault, header) > 40 && Near(Left(Parts<Symbol>(vault).First(), header), Left(Parts<Image>(header).FirstOrDefault(image => image.IsVisible) ?? (FrameworkElement)name, header)) && LayoutInformation.GetLayoutClip(vault) is null, "Without room beside the name, what is open should stand whole in a row of its own, below the mark.");
        Check(name.IsVisible && LayoutInformation.GetLayoutClip(name) is null && Near(Right(help, header), header.ActualWidth - 8), "The parts of the narrow header overlap.");
        window.Window.Width = 370;
        window.Render();
        Check(!Of(settings, "Settings").IsVisible && !Of(help, "Help").IsVisible && settings.ActualWidth < wide && settings.ActualWidth >= 36, "In a narrow window the buttons should keep only their symbols.");
        Equal("Button", window.Find("Settings")?.Type, "A button without words lost its name.");
        Equal("Settings", settings.ToolTip as string, "A button without words should show its name to the pointer.");
        ((SymbolText)help.Content).Text = "Guide";
        Equal("Guide", help.ToolTip as string, "Without words the name should stand in place of the own hint.");
        ((SymbolText)help.Content).Text = "Help";
        window.Window.Width = 900;
        window.Render();
        Check(Of(settings, "Settings").IsVisible && settings.ActualWidth == wide && settings.ToolTip is null, "The words should come back.");
        Check(help.ToolTip == own && AutomationProperties.GetHelpText(help) == "Opens the guide.", "The own hint should come back with the words.");
        var warning = (SymbolText)help.Content;
        warning.State = State.Caution;
        Check(Of(help, "Help").Foreground == Colour("warning") && Parts<Symbol>(help).First().Foreground == Colour("warning"), "The state does not show in the header.");
        help.IsEnabled = false;
        Check(Of(help, "Help").Foreground == Colour("disabled") && Parts<Symbol>(help).First().Foreground == Colour("disabled"), "A button that is off should not keep the colour of its state.");
        (help.IsEnabled, warning.State) = (true, State.Normal);
        Check(Of(help, "Help").Foreground == help.Foreground && Parts<Symbol>(help).First().Foreground == help.Foreground, "Without a state it should have the colour of its button.");
        settings.Focus();
        header.SetButtons(help);
        window.Render();
        Check(header.IsKeyboardFocused, "The header should keep the keyboard when its button goes away, not " + Keyboard.FocusedElement + ".");
        vault.Focus();
        header.Context = null;
        window.Render();
        Check(header.IsKeyboardFocused, "The header should keep the keyboard when nothing is open any more, not " + Keyboard.FocusedElement + ".");
        Check(!vault.IsVisible && Near(Right(help, header), header.ActualWidth - 8), "Without anything open the header is drawn wrongly.");
        InEveryTheme(window, mode => Check(header.Background == Colour("surface-soft"), $"The header ignores {mode}."));
        Button bound = new() { Content = new SymbolText("info", "About this program"), Tag = "Bound" };
        bound.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Tag") { RelativeSource = RelativeSource.Self });
        header.SetButtons(bound);
        window.Window.Width = 300;
        window.Render();
        Check(!Of(bound, "About this program").IsVisible && bound.ToolTip as string == "Bound", "A bound hint should stay as it is.");
    }

    /// <summary>What is open can be read at every width, on one row or several, and so can the name of the application. Its button stays the same one with the same menu.</summary>
    private static void OpenStaysReadable()
    {
        const string file = "Contract_de_inchiriere_apartament_strada_Lalelelor_2026_semnat_de_ambele_parti.pdf";
        var shell = new AppShell("WSL Disk Manager") { Width = 1280, MinWidth = 0, Height = 500, Left = 0, WindowStartupLocation = WindowStartupLocation.Manual };
        shell.AddPage("Answer", () => new ContentPage(new Stack(Words.Section("The answer"), new TextBox())));
        shell.AddPage("Details", () => new ContentPage(new Stack(Words.Section("Details"))));
        int closed = 0, copied = 0;
        var open = new MenuButton("Document", () => new Command?[] { new("Close it", () => closed++) }) { Content = file };
        shell.Header.Context = open;
        Command find = new("Search", () => { }, "search"), copy = new("Copy", () => copied++, "copy", "Ctrl+J"), help = new("Help", () => { }, "help");
        shell.Header.SetCommands(find, copy, help);
        shell.Header.Keys = new KeyButton(new KeyTime(), new Command("Unlock", () => { }));
        using var window = new Fixture(shell);
        var header = shell.Header;
        MenuItem Entry(string text) => OpenMenu()!.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetName(item) == text);
        void Choose(string text)
        {
            Entry(text).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.Render();
        }
        shell.MinWidth = 0;
        TextBlock name = Line(header, "WSL Disk Manager"), words = Line(open, file);
        bool Whole(TextBlock text) => text.IsVisible && LayoutInformation.GetLayoutClip(text) is null && (text.TextWrapping != TextWrapping.NoWrap || text.ActualWidth >= Wanted(text) - 1);
        double Wanted(TextBlock text)
        {
            var one = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
            one.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return one.DesiredSize.Width;
        }
        foreach (string opened in (string[])[file, "Personal keys"])
        {
            open.Content = opened;
            window.Render();
            words = Line(open, opened);
            Equal("", string.Join(" | ", Widths(shell, width => shell.Width = width, 480, 1440, 4)), opened + ":");
            int rows = 0;
            bool? below = null;
            for (int width = 1440; width >= 480; width -= 20)
            {
                shell.Width = width;
                window.Render();
                bool now = Top(open, header) > 40;
                if (now != below) (rows, below) = (rows + 1, now);
                Check(Whole(name), $"At {width} the name of the application is cut: {name.ActualWidth:0} of {Wanted(name):0}.");
                Check(Whole(words) && Right(open, header) <= header.ActualWidth + 1 && (now ? Bottom(open, header) <= header.ActualHeight : Near(header.ActualHeight, 56)), $"At {width} what is open cannot be read whole.");
                Button[] row = [.. Parts<Button>(header).Where(button => button.IsVisible && button != open)];
                Check(row.Zip(row.Skip(1)).All(two => Right(two.First, header) <= Left(two.Second, header)) && Right(name, header) <= Left(now ? row[0] : open, header) && (now || Right(open, header) <= Left(row[0], header)), $"At {width} parts of the header overlap.");
                Check(Parts<KeyButton>(header).Single().IsVisible, $"At {width} nobody sees whether the keys are open.");
            }
            Check(rows == 2 && below == true, $"What is open should change its place once and stand below in a narrow window. It changed {rows - 1} times.");
        }

        // Least of all: the name, the padlock and a menu with what has no room.
        shell.Width = 480;
        shell.Header.SetCommands(find, copy, help, new Command("Print", () => { }, "print"));
        window.Render();
        var more = Parts<MenuButton>(header).Single(button => button != open && button.IsVisible);
        Check(Whole(name) && Parts<BusyButton>(header).Count(button => button.IsVisible) is > 0 and < 4, "At 480 some commands should be in a menu.");
        Check(window.Find("Print", ControlType.Button) is null && window.Find("More commands", ControlType.Button) is not null, "A screen reader should find the menu and not the button behind it.");
        var stops = new List<object?>();
        Parts<TabItem>(shell).First().Focus();
        for (int i = 0; i < 12 && !stops.Contains(Keyboard.FocusedElement); i++)
        {
            stops.Add(Keyboard.FocusedElement);
            window.Press(Key.Tab);
        }
        int at = stops.IndexOf(more), then = stops.IndexOf(open);
        Check(at >= 0 && then == at + 1, $"Tab should go through the buttons, the menu and then to what is open: {string.Join(", ", stops)}.");
        more.Focus();
        window.Press(Key.Enter);
        window.Until(() => more.IsOpen, "The menu does not open.");
        Choose("Print");
        more.Close();
        window.Render();
        shell.Header.SetCommands(find, help, copy);
        shell.Header.Title = "The WSL Disk Manager";
        window.Render();
        var hidden = Parts<BusyButton>(header).Last();
        Check(!hidden.IsVisible, "A longer name should send another command into the menu.");
        copy.Off = "Nothing is chosen.";
        more = Parts<MenuButton>(header).Single(button => button != open && button.IsVisible);
        more.Open();
        window.Until(() => more.IsOpen, "The menu does not open.");
        Check(!Entry("Copy").IsEnabled && Parts<TextBlock>(Entry("Copy")).Any(text => text.Text == "Nothing is chosen."), "A command that is off should be off in the menu too, and say why.");
        more.Close();
        copy.Off = null;
        window.Render();
        more.Open();
        window.Until(() => more.IsOpen, "The menu does not open again.");
        Choose("Copy");
        window.Until(() => copied == 1, "The command did nothing from the menu.");
        more.Close();
        window.Render();

        // The keyboard stays where it was, on the same button, and goes along when a button moves into the menu.
        shell.Header.Title = "WSL Disk Manager";
        shell.Width = 1300;
        window.Render();
        open.Focus();
        shell.Width = 480;
        window.Render();
        Check(open.IsKeyboardFocused && Top(open, header) > 40, "What is open lost the keyboard on its way to the second row.");
        open.Open();
        window.Until(() => open.IsOpen, "The menu of what is open does not open.");
        Choose("Close it");
        window.Until(() => closed == 1, "The menu of what is open does nothing in the second row.");
        shell.Width = 1300;
        window.Render();
        hidden.Focus();
        shell.Header.Title = "The WSL Disk Manager for tests";
        shell.Width = 480;
        window.Render();
        window.Until(() => Parts<MenuButton>(header).Any(button => button != open && button.IsKeyboardFocused), $"The keyboard should go to the menu together with the button, not to {Keyboard.FocusedElement}.");
        shell.Width = 1300;
        window.Render();
        window.Until(() => header.IsKeyboardFocusWithin && Keyboard.FocusedElement is BusyButton { IsVisible: true }, $"The keyboard should come back to a button, not to {Keyboard.FocusedElement}.");
        shell.Header.Context = null;
        shell.Width = 480;
        window.Render();
        Near56(header);

        static void Near56(AppHeader header) => Equal(56d, header.ActualHeight, "Without anything open there should be no second row.");
    }

    private static void ListPages()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(1000));
        var search = new SearchField("Find a folder");
        var add = new Button { Content = "Add" };
        var tools = new Ends(search, add);
        var notice = new Notice { Message = "Added.", Visibility = Visibility.Collapsed };
        var all = new Button { Content = "Show all" };
        var page = new ListPage(list) { Tools = tools };
        page.Notices.Add(notice);
        using var window = new Fixture(page, 900, 600);
        Check(Near(Left(search, page), 24) && Near(Left(list, page), 24) && Near(Right(add, page), page.ActualWidth - 24) && Near(Right(list, page), page.ActualWidth - 24), "The parts do not begin and end at the same place.");
        Equal(360d, search.ActualWidth, "The search has the wrong width.");
        Check(Near(Top(list, page), Bottom(tools, page) + 12) && Near(Bottom(list, page), page.ActualHeight), "A hidden notice or an empty foot takes room.");
        Check(Parts<ListBoxItem>(list).Count() < 60, "The page made every row of the list.");
        notice.Visibility = Visibility.Visible;
        page.Foot = "1,000 folders";
        page.FootAction = all;
        window.Render();
        Check(Near(Top(list, page), Bottom(notice, page) + 8) && Near(Left(Line(page, "1,000 folders"), page), 24) && Near(Right(all, page), page.ActualWidth - 24), "The notice or the foot stands at the wrong place.");
        window.Window.Width = 400;
        window.Render();
        Check(Near(Right(search, page) + 12, Left(add, page)) && Near(Top(search, page), Top(add, page)), "In a narrow window the search should give way to the button.");
        add.Focus();
        page.Tools = null;
        notice.Visibility = Visibility.Collapsed;
        window.Render();
        Check(page.IsKeyboardFocused, "The page should keep the keyboard when its tools go away, not " + Keyboard.FocusedElement + ".");
        all.Focus();
        page.FootAction = null;
        window.Render();
        Check(page.IsKeyboardFocused, "The page should keep the keyboard when the button at the foot goes away, not " + Keyboard.FocusedElement + ".");
        Check(Near(Top(list, page), 16), "Without tools the list should begin at the top.");
        list.Children.OfType<ListBox>().First().Focus();
        page.Content = new EmptyPage("folder", "No folders yet", "Add one.", new Button { Content = "Add a folder" });
        window.Render();
        Check(!list.IsVisible && page.IsKeyboardFocusWithin, "Another content lost the keyboard to " + Keyboard.FocusedElement + ".");
        var long_ = new Stack(new Border { Height = 900 }, new TextBox());
        page.Content = long_;
        window.Render();
        Check(Near(Left(long_, page), 24) && Parts<ScrollViewer>(page).First(view => view.ScrollableHeight > 0) is { ComputedVerticalScrollBarVisibility: Visibility.Visible, Focusable: false }, "A long page should scroll.");
    }

    private static void TaskPages()
    {
        var password = new TextBox();
        var form = new Stack(Words.Title("Open your keys"), new Field("Password", password), new Button { Content = "Open" });
        var page = new TaskPage(form);
        using var window = new Fixture(page, 1000, 640);
        Check(Near(form.ActualWidth, 480) && Near(Left(form, page), page.ActualWidth - Right(form, page)), $"The task is {form.ActualWidth} wide or not in the middle.");
        Check(Math.Abs(Top(form, page) + 12 - (page.ActualHeight - Bottom(form, page))) < 2, "The task should stand a little above the middle.");
        password.Focus();
        var next = new TextBox();
        page.Content = new Stack(next);
        window.Render();
        Check(next.IsKeyboardFocused, "The next task should have the keyboard in its field, not " + Keyboard.FocusedElement + ".");
        page.Content = Words.Body("Done.");
        window.Render();
        Check(page.IsKeyboardFocused, "Without a field the page should keep the keyboard, not " + Keyboard.FocusedElement + ".");
        page.Content = new Stack(new Border { Height = 900 });
        window.Window.Width = 400;
        window.Render();
        Check(Parts<ScrollViewer>(page).First().ComputedVerticalScrollBarVisibility == Visibility.Visible, "What does not fit should scroll.");
    }

    private static void PageTitles()
    {
        var title = new PageTitle("Open your keys");
        var field = new TextBox();
        var stack = new Stack(title, field) { Width = 480 };
        using var window = new Fixture(new StackPanel { Children = { stack } });
        var words = Line(title, "Open your keys");
        Check(Near(Left(words, title), 0) && Near(Top(field, stack), Bottom(title, stack) + 16), "Without an icon the title should begin at the edge.");
        Equal(1, Parts<TextBlock>(title).Count(text => text.IsVisible), "Without a sentence there should be no empty line.");
        Equal("Text", window.Find("Open your keys")?.Type, "The title cannot be read.");
        title.Icon = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
        window.Render();
        var icon = Parts<Image>(title).Single();
        Check(icon.IsVisible && icon.ActualWidth == 44 && Near(Left(words, title), 56) && Near(Top(words, title) + words.ActualHeight / 2, 22), "The icon should stand beside the title.");
        title.Lead = "Every key stays in one encrypted file, and you can get the original files back on any computer.";
        window.Render();
        var lead = Line(title, title.Lead);
        Check(lead.IsVisible && lead.Foreground == Colour("text-muted") && Near(Left(lead, title), 56) && Near(Top(lead, title), Bottom(words, title)) && Top(icon, title) < 1, "The sentence stands at the wrong place.");
        Check(Near(Right(title, stack), 480) && Right(lead, title) <= title.ActualWidth + .5, "The sentence should wrap.");
    }

    private static void Meters()
    {
        var meter = new Meter(.42, "26.9 of 64 GB");
        using var window = new Fixture(new Stack(meter));
        var bar = Parts<ProgressBar>(meter).Single();
        var node = window.Find("26.9 of 64 GB, 42 % full");
        Check(node is { Type: "Text", Children.Length: 0 }, "A screen reader should read one text and no progress.");
        Check(bar.Foreground == Colour("accent"), "The bar has the wrong colour.");
        meter.Share = .95;
        Check(bar.Foreground == Colour("warning"), "A nearly full disk should have the colour of a warning.");
        meter.WarnAt = 1;
        Check(bar.Foreground == Colour("accent"), "The limit of the application is ignored.");
        meter.Text = "";
        Check(window.Find("95 % full") is not null, "Without words the share should be read.");
        Throws<ArgumentOutOfRangeException>(() => meter.Share = 42, "A percentage was taken for a share.");
    }

    /// <summary>Short content begins below the title. One part that scrolls itself can have the whole height.</summary>
    private static void PanelContent()
    {
        var fact = new Fact("Note", "From 2019 until today");
        var panel = new SidePanel { Title = "Letters", Body = fact };
        var layout = new PanelLayout(new Border());
        using var window = new Fixture(layout, 1000);
        layout.Open(panel);
        window.Wait(TimeSpan.FromMilliseconds(400));
        double Top(FrameworkElement part) => part.TranslatePoint(default, panel).Y;
        double title = Top(Line(panel, "Letters")), note = Top(Line(panel, "Note"));
        Check(note > title && note - title < 70, $"The title stands at {title} and the content at {note}.");
        var log = new LogView();
        (panel.FillsHeight, panel.Body) = (true, log);
        window.Render();
        Check(log.ActualHeight > panel.ActualHeight - 140, $"The log has {log.ActualHeight} of {panel.ActualHeight}.");
        (panel.FillsHeight, panel.Body) = (false, fact);
        window.Render();
        Check(Near(Top(Line(panel, "Note")), note), "Back to usual content, it should begin at the top again.");
    }

    private static void RowDetails()
    {
        int opened = 0;
        var chosen = new List<string>();
        var list = new RecordList<Folder>("Disks", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Disk", _ => new RecordTitle("disk"), (cell, folder) =>
        {
            (cell.Title, cell.Detail) = (folder.Name, folder.Files == 0 ? "not connected" : "in Ubuntu-24.04");
            cell.SetLink(folder.Files == 0 ? "" : "/data/projects", () => opened++, "Open /data/projects");
        });
        list.AddColumn("Backup", _ => new RowState { State = State.Active, Label = "Saved" }, (cell, folder) => (cell.Detail, cell.DetailState) = (folder.Files == 0 ? "" : "12 days ago", State.Caution));
        list.Chosen += folder => chosen.Add(folder.Id);
        Folder[] disks = [new("a", "Projects", 1), new("b", "Archive", 0)];
        list.SetItems(disks);
        using var window = new Fixture(list);
        var row = Parts<ListBoxItem>(list).First();
        var title = Parts<RecordTitle>(row).Single();
        var second = Parts<TextBlock>(title).First(text => AutomationProperties.GetName(text) == "/data/projects in Ubuntu-24.04");
        var link = (Hyperlink)second.Inlines.FirstInline;
        Check(second.IsVisible && second.FontSize == 14 && window.Find("Projects · /data/projects in Ubuntu-24.04 · Saved · 12 days ago")?.Type == "ListItem", "The row is not read with its link and its second line.");
        Equal("Hyperlink", window.Find("Open /data/projects")?.Type, "A screen reader cannot find the link.");
        window.Click(second, new Point(10, second.ActualHeight / 2));
        Equal("1, 0", $"{opened}, {chosen.Count}", "A press on the link should open it and not choose the row. The pointer is over " + Mouse.DirectlyOver + ".");
        var late = Line(row, "12 days ago");
        Check(late.Foreground == Colour("warning") && Line(row, "Saved").Foreground == Colour("text"), "Only the second line should have the colour.");
        Check(Parts<TextBlock>(Parts<RowState>(list).Last()).All(text => text.Text.Length > 0 || !text.IsVisible), "Without a detail there should be no second line.");
        link.Focus();
        list.SetItems([disks[0] with { Name = "Projects 2" }, disks[1]]);
        window.Render();
        Check(link.IsKeyboardFocused && second.Inlines.FirstInline == link, "The link should stay when its record changes. The keyboard is on " + Keyboard.FocusedElement + ".");
        window.Press(Key.Enter);
        Equal(2, opened, "Enter should open the link.");
        list.SetItems([disks[0] with { Files = 0 }, disks[1]]);
        window.Render();
        Check(row.IsKeyboardFocused && second.Text == "not connected", "Without the link the row should have the keyboard, not " + Keyboard.FocusedElement + ".");
    }

    private static void FittedColumns()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        var size = list.AddText("Size", folder => folder.Files + " GB");
        size.FitTo("1,024.5 GB");
        var open = list.AddColumn("", _ => new Button { Content = "Open the folder" }, (_, _) => { });
        open.FitTo(new Button { Content = "Open the folder" });
        list.SetItems(Folders(20));
        using var window = new Fixture(list, 900);
        var row = Parts<ListBoxItem>(list).First(item => item.DataContext is not null && item.IsVisible);
        var button = Parts<Button>(row).Single();
        var alone = new Button { Content = "Open the folder" };
        alone.Measure(new Size(1000, 1000));
        Check(button.ActualWidth + 1 >= alone.DesiredSize.Width - alone.Margin.Left - alone.Margin.Right, "The words of the button do not fit.");
        // The line of names is made again when a column changes.
        TextBlock Header() => Parts<TextBlock>(list).Last(text => text.Text == "Size" && text.IsVisible);
        var cell = Parts<TextBlock>(row).First(text => text.Text.EndsWith(" GB"));
        Check(Near(Left(Header(), list), Left(cell, list)), "The name of a fitted column is not above its values.");
        double before = Left(cell, list);
        size.FitTo("1,024.5 GB of 2,048.0 GB");
        window.Render();
        Check(before - Left(cell, list) > 60 && Near(Left(Header(), list), Left(cell, list)), "A longer sample should make the column wider.");
        Check(window.Find("1,024.5 GB of 2,048.0 GB") is null, "A screen reader finds the sample.");
    }

    private static void ButtonCells()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Wide", _ => new Button { Content = "Go" }, (_, _) => { });
        list.AddColumn("Fitted", _ => new Button { Content = "Open the folder" }, (_, _) => { }).FitTo(new Button { Content = "Open the folder" });
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(3));
        using var window = new Fixture(list, 900);
        var row = Parts<ListBoxItem>(list).First(item => item.DataContext is not null && item.IsVisible);
        var buttons = Parts<Button>(row).ToArray();
        TextBlock Header(string name) => Parts<TextBlock>(list).Last(text => text.Text == name && text.IsVisible);
        Check(buttons[0].ActualWidth < 100 && Near(Left(buttons[0], list), Left(Header("Wide"), list)), "A button should keep its own width and begin below the name of its column.");
        Check(buttons.All(button => Near(Top(button, row) + button.ActualHeight / 2, row.ActualHeight / 2)), "The margin of a button should not move it in its row.");
        double room = Left(Header("Name"), list) - Right(buttons[1], list);
        Check(room is >= 10.5 and <= 14.5, $"A column that fits a button should be as wide as the button, not leave {room}.");
    }
}
