using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>A screen that is smaller than the window: a small laptop, or a large scale in the display settings of Windows.</summary>
internal static partial class LiveChecks
{
    private static bool IsInside(Window window) => SystemParameters.WorkArea is var room && window.Left >= room.Left - 1 && window.Top >= room.Top - 1
        && window.Left + window.ActualWidth <= room.Right + 1 && window.Top + window.ActualHeight <= room.Bottom + 1;

    private static string Stands(Window window) => $"{window.Left:0} {window.Top:0}, {window.ActualWidth:0} by {window.ActualHeight:0}, and the screen has {SystemParameters.WorkArea}";

    /// <summary>WPF puts a window into the middle without a look at its size. Then the header is above the edge, with everything that moves and closes the window.</summary>
    private static void LargerThanTheScreen()
    {
        var room = SystemParameters.WorkArea;
        foreach (var (wide, high) in ((double, double)[])[(300, 200), (-200, 200), (300, -200)])
        {
            var (shell, _) = TestShell();
            (shell.Width, shell.Height) = (room.Width + wide, room.Height + high);
            using var window = Show(shell);
            Check(IsInside(shell), $"A window of {room.Width + wide:0} by {room.Height + high:0} opened at {Stands(shell)}.");
            // No window gets smaller than the least size of its kind, and that is never more than the screen has.
            Check(wide > 0 || Near(shell.ActualWidth, Math.Max(Math.Min(480, room.Width), room.Width + wide)), $"The width fits and changed to {shell.ActualWidth:0}.");
            Check(high > 0 || Near(shell.ActualHeight, Math.Max(Math.Min(400, room.Height), room.Height + high)), $"The height fits and changed to {shell.ActualHeight:0}.");
        }
        var (usual, _) = TestShell();
        // On a low screen the least height is all that the screen has.
        (usual.Width, usual.Height) = (Math.Min(1000, room.Width - 40), Math.Max(Math.Min(400, room.Height), Math.Min(700, room.Height - 40)));
        var size = new Size(usual.Width, usual.Height);
        using var middle = Show(usual);
        Check(Near(usual.ActualWidth, size.Width) && Near(usual.ActualHeight, size.Height), $"A window that fits changed its size: {Stands(usual)}.");
        Check(Math.Abs(usual.Left - room.Left - (room.Right - usual.Left - usual.ActualWidth)) < 3, $"A window that fits is not in the middle: {Stands(usual)}.");
    }

    /// <summary>The files of a backup in a panel, in a window that is too low for the path, the search and three lines. Once the list got no height at all there, so nobody could choose a file.</summary>
    private static void FilesOnALowScreen()
    {
        var faults = new List<string>();
        try
        {
            foreach (int count in (int[])[400, 9])
            foreach (double text in (double[])[1, 1.5])
                foreach (var (wide, high) in ((double, double)[])[(1000, 700), (640, 400), (480, 400)])
                {
                    Theme.TextSize = text;
                    string where = $"{count} files, {wide:0} by {high:0} at {text:P0}";
                    var picker = new ContentPicker("Backup", "", (_, _) => Task.FromResult<IReadOnlyList<ContentEntry>>([.. Enumerable.Range(1, count).Select(i => new ContentEntry(i.ToString(), $"file {i:000}.txt", false, 1))]));
                    var panel = new SidePanel { Title = "Get files back", Detail = "Backup of today", IsWide = true, FillsHeight = true, Body = picker };
                    panel.SetCommands(new Command("Restore…", () => { }));
                    var (shell, _) = TestShell();
                    (shell.Width, shell.Height) = (wide, high);
                    using var window = Show(shell);
                    shell.Open(panel);
                    window.Until(() => Parts<ListBoxItem>(picker).Any(), "The files were not read.");
                    window.Render();
                    var outer = Parts<ScrollViewer>(picker).First();
                    var list = Parts<ListBox>(picker).First();
                    ListBoxItem Row(int number) => Parts<ListBoxItem>(list).First(row => Parts<RecordTitle>(row).FirstOrDefault()?.Title == $"file {number:000}.txt");
                    if (shell.ActualHeight >= 690 && text == 1 && outer.ScrollableHeight > .5) faults.Add(where + ": all of it scrolls although there is room");
                    if (list.ActualHeight < 130) faults.Add($"{where}: the list is {list.ActualHeight:0} high");
                    var search = Parts<SearchField>(picker).First();
                    if (Left(search, outer) < 3 || Right(search, outer) > outer.ActualWidth - 3) faults.Add($"{where}: the ring of the search is cut off, from {Left(search, outer):0} to {Right(search, outer):0} of {outer.ActualWidth:0}");
                    Row(1).Focus();
                    window.Press(Key.Space);
                    window.Press(Key.Down);
                    window.Render();
                    if (AwayFromKeyboard() is { Length: > 0 } away) faults.Add($"{where}: the file with the keyboard {away}");
                    if (picker.Ticked is not [{ Path: "1" }]) faults.Add($"{where}: {picker.Ticked.Count} files are ticked");
                    var clear = Parts<Button>(picker).First(button => button.IsVisible && button.Content as string == Lang.Say("list.clear"));
                    clear.Focus();
                    window.Render();
                    if (Hidden(clear) is { Length: > 0 } gone) faults.Add($"{where}: the button that takes the ticks back {gone}");
                }
        }
        finally
        {
            Theme.TextSize = 0;
        }
        Equal("", string.Join(" | ", faults), "The files of a backup:");
    }

    /// <summary>The same with a choice below the list, up to the largest text of Windows. Docked below the picker it left no line of the list, and the last choice stood below the edge where nobody reached it.</summary>
    private static void ChoiceBelowFiles()
    {
        var faults = new List<string>();
        try
        {
            foreach (double text in (double[])[1, 1.5, 2.25])
                foreach (var (wide, high) in ((double, double)[])[(1000, 720), (640, 480), (480, 400)])
                {
                    Theme.TextSize = text;
                    string where = $"{wide:0} by {high:0} at {text:P0}";
                    var first = Choice.Pick("place", "Into Ubuntu", "A new folder in your home folder. Nothing that is there is replaced.");
                    var last = Choice.Pick("place", "To Windows", "A new folder on a drive of this PC. Names that Windows does not allow are changed.");
                    first.IsChecked = true;
                    var picker = new ContentPicker("Backup", "", (_, _) => Task.FromResult<IReadOnlyList<ContentEntry>>([.. Enumerable.Range(1, 400).Select(i => new ContentEntry(i.ToString(), $"file {i:000}.txt", false, 1))]))
                    {
                        CanTick = true, Below = new Stack(Choice.Group("Where to", first, last), Words.Body("The backup was checked today."))
                    };
                    var panel = new SidePanel { Title = "Get files back", Detail = "Backup of today", IsWide = true, FillsHeight = true, Body = picker };
                    panel.SetCommands(new Command("Restore…", () => { }));
                    var (shell, _) = TestShell();
                    (shell.Width, shell.Height) = (wide, high);
                    using var window = Show(shell);
                    shell.Open(panel);
                    window.Until(() => Parts<ListBoxItem>(picker).Any(), "The files were not read.");
                    window.Render();
                    var list = Parts<ListBox>(picker).First();
                    if (list.ActualHeight < 130) faults.Add($"{where}: the list is {list.ActualHeight:0} high");
                    if (Parts<ListBoxItem>(picker).Count() > 100) faults.Add($"{where}: the list made {Parts<ListBoxItem>(picker).Count()} lines at once");
                    foreach (var choice in (RadioButton[])[last, first])
                    {
                        choice.Focus();
                        window.Render();
                        if (Hidden(choice) is { Length: > 0 } gone) faults.Add($"{where}: \"{choice.Content}\" {gone}");
                    }
                    Parts<ListBoxItem>(list).First().Focus();
                    window.Render();
                    if (AwayFromKeyboard() is { Length: > 0 } away) faults.Add($"{where}: the file with the keyboard {away}");
                }
        }
        finally
        {
            Theme.TextSize = 0;
        }
        Equal("", string.Join(" | ", faults), "A choice below the files:");
    }

    private static void LongQuestion()
    {
        string lines = string.Join("\n", Enumerable.Range(1, 200).Select(i => $"Server {i}"));
        using var window = new Fixture(new StackPanel());
        var answer = new Question("Trust these servers?", lines, "Deny", "Trust them").Ask();
        var question = Asked(window);
        window.Wait(TimeSpan.FromMilliseconds(700));
        Check(IsInside(question), $"The question opened at {Stands(question)}.");
        var room = new Rect(question.PointToScreen(default), question.PointToScreen(new Point(question.ActualWidth, question.ActualHeight)));
        foreach (string words in (string[])["Deny", "Trust them"])
        {
            var button = Offered(question, words);
            Check(button.IsVisible && room.Contains(button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight))), $"The answer \"{words}\" is out of sight.");
        }
        var moving = Parts<ScrollViewer>(question).Single(view => view.ScrollableHeight > 0);
        Check(Offered(question, "Deny").IsKeyboardFocused, "The safe answer should have the keyboard.");
        window.Press(Key.PageDown);
        window.Render();
        Check(moving.VerticalOffset > 0, "The words below cannot be reached with the keyboard.");
        window.Press(Key.PageUp);
        window.Render();
        Equal(0d, moving.VerticalOffset, "The words above cannot be reached again.");
        window.Click(Offered(question, "Trust them"));
        window.Until(() => answer.IsCompleted, "The answer did not arrive.");
        Equal(1, answer.Result, "Another answer arrived.");
    }

    /// <summary>In a panel or on a page with nothing but words no control inside can have the keyboard.</summary>
    private static void OnlyWords()
    {
        UIElement Long() => new Stack([.. Enumerable.Range(1, 80).Select(i => new TextBlock { Text = $"Sentence {i}" })]);
        var shell = new AppShell("Test") { Width = 1000, Height = 560 };
        shell.AddPage("Words", () => new ContentPage(Long()));
        shell.AddPage("Other", () => new StackPanel());
        using var window = Show(shell);
        ScrollViewer Moving(DependencyObject part) => Parts<ScrollViewer>(part).First(view => view is { IsVisible: true, ScrollableHeight: > 0 });
        void Moves(DependencyObject part, string where)
        {
            var moving = Moving(part);
            window.Press(Key.PageDown);
            window.Render();
            double once = moving.VerticalOffset;
            window.Press(Key.PageDown);
            window.Render();
            Check(once > 0 && moving.VerticalOffset > once, $"The words cannot be reached with the keyboard {where}.");
            window.Press(Key.PageUp);
            window.Press(Key.PageUp);
            window.Render();
            Equal(0d, moving.VerticalOffset, $"The way back up does not work {where}.");
        }
        Parts<TabItem>(shell).First().Focus();
        Moves(shell.Page!.Content!, "on a page");

        var page = Moving(shell.Page.Content!);
        var panel = new SidePanel { Title = "Details", Body = Long() };
        shell.Open(panel);
        window.Render();
        Parts<Button>(panel).First(button => button.IsVisible).Focus();
        Moves(panel, "in a panel");
        Equal(0d, page.VerticalOffset, "The page behind the panel moved too.");
        shell.ClosePanel();

        shell.Front = new TaskPage(Long());
        window.Render();
        Parts<Button>(shell.Header).FirstOrDefault(button => button is { IsVisible: true, Focusable: true })?.Focus();
        Moves(shell.Front, "on a task page");
    }
}
