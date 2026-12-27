using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Jsy.Desktop;

/// <summary>Order, groups, ranges, the menu of a row and the small form of a list.</summary>
internal static partial class LiveChecks
{
    private static string Names(RecordList<Folder> list) => string.Join(',', list.Items.Select(folder => folder.Name));
    private static ListBoxItem RowOf(RecordList<Folder> list, string name) => Parts<ListBoxItem>(list).First(row => row.DataContext.ToString() == name);

    private static void ListOrder()
    {
        var list = new RecordList<Folder>("Disks", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddText("Name", folder => folder.Name).SortBy(folder => folder.Name);
        list.AddText("Files", folder => folder.Files.ToString()).SortBy(folder => folder.Files, largestFirst: true).Key = "files";
        list.AddText("Note", _ => "Words");
        int sorted = 0;
        list.Sorted += () => sorted++;
        Folder[] disks = [new("a", "disk 10", 1), new("b", "Disk 2", 5), new("c", "disk 1", 5), new("d", "", 3)];
        list.SetItems(disks);
        using var window = new Fixture(list);
        Equal("disk 10,Disk 2,disk 1,", Names(list), "Without an order the list keeps that of the application.");
        ButtonBase Head(string name) => Parts<Button>(list).First(button => button.IsVisible && AutomationProperties.GetName(button).StartsWith(name));
        Check(Parts<Button>(list).Count(button => button.IsVisible) == 2, "Only columns with SortBy should be buttons.");
        window.Click(Head("Name"));
        Equal("disk 1,Disk 2,disk 10,", Names(list), "Names should follow the numbers in them, and one without a name comes last.");
        Equal("Button", window.Find("Name, sorted ascending")?.Type, "The order cannot be read.");
        window.Press(Key.Enter);
        Equal("disk 10,Disk 2,disk 1,", Names(list), "Enter should turn the order, and one without a name stays last.");
        window.Press(Key.Right);
        window.Press(Key.Enter);
        Equal("Disk 2,disk 1,,disk 10", Names(list), "The largest should come first, and equal ones as they were given.");
        Check(sorted == 3 && list.Sort == new RecordSort("files", true), $"The order should be told each time and can be saved, not {list.Sort}.");
        window.Press(Key.Down);
        Check(Keyboard.FocusedElement is ListBoxItem, "The down arrow should lead from the names into the rows, not to " + Keyboard.FocusedElement + ".");
        list.ChosenId = "a";
        RowOf(list, "disk 10").Focus();
        list.SetTicked(["a"]);
        list.Update(disks[0] with { Files = 9 });
        Equal("Disk 2,disk 1,,disk 10", Names(list), "A changed row should keep its place.");
        list.SetItems(disks.Select(disk => disk.Id == "a" ? disk with { Files = 9 } : disk));
        window.Render();
        Equal("disk 10,Disk 2,disk 1,", Names(list), "New records should be in order.");
        Check(list.ChosenId == "a" && list.Ticked is ["a"] && FocusedRow() == "disk 10", "The order lost the chosen row, the tick or the keyboard, which is on " + FocusedRow() + ".");
        list.Sort = new RecordSort("gone");
        Equal(new RecordSort("files", true), list.Sort, "An order that does not exist should change nothing.");
        list.Sort = null;
        Check(Names(list) == "disk 10,Disk 2,disk 1," && sorted == 3, "The order of the application should come back without an event.");
        InEveryTheme(window, mode => Check(Head("Name").Foreground == Colour("text-muted"), $"The names of the columns ignore {mode}."));
    }

    private static void ListGroups()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddText("Name", folder => folder.Name).SortBy(folder => folder.Name);
        list.GroupBy(folder => folder.Files % 2 == 0 ? "Even" : "Odd", (one, other) => (other.Files % 2).CompareTo(one.Files % 2));
        list.SetItems(Folders(400));
        var chosen = new List<string>();
        list.Chosen += folder => chosen.Add(folder.Id);
        using var window = new Fixture(list);
        Check(list.Items.Count == 400 && list.Items[0].Id == "f1", "The groups should have their own order, and Items only records.");
        Check(Parts<TextBlock>(list).Any(text => text.Text == "Odd") && Parts<TextBlock>(list).Any(text => text.Text == "200"), "The heading or its number is missing.");
        Check(Parts<ListBoxItem>(list).Count() < 60, "With groups the list should still make only the visible rows.");
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Tab);
        Equal("Folder 001", FocusedRow(), "Tab should lead past the heading.");
        window.Press(Key.Up);
        Equal("Folder 001", FocusedRow(), "There is nothing above the first record.");
        window.Press(Key.End);
        Equal("Folder 398", FocusedRow(), "End should lead to the last record.");
        list.ChosenId = "f399";
        window.Render();
        RowOf(list, "Folder 399").Focus();
        chosen.Clear();
        window.Press(Key.Down);
        window.Render();
        Check(FocusedRow() == "Folder 000" && chosen is ["f0"], "The arrow should pass over the heading, not lead to " + FocusedRow() + ".");
        window.Click(Parts<ListBoxItem>(list).First(row => !row.Focusable && row.IsVisible && Parts<TextBlock>(row).Any(text => text.Text == "Even")));
        Check(list.ChosenId == "f0" && chosen.Count == 1, "A heading cannot be chosen.");
        window.Press(Key.A, with: ModifierKeys.Control);
        Check(list.Ticked.Count == 400 && Parts<CheckBox>(list).First().IsChecked == true, "All records should be ticked, without the headings.");
        Equal("Text", window.Find("Even, 200 items")?.Type, "The heading cannot be read.");
        list.Update(new Folder("f0", "Folder 000", 1));
        window.Render();
        Check(list.Items.Take(201).Any(folder => folder.Id == "f0") && FocusedRow() == "Folder 000", "A record of another group should move there with the keyboard.");
        list.GroupBy(null);
        window.Render();
        Check(list.Items[0].Id == "f0" && Parts<ListBoxItem>(list).All(row => row.Focusable), "The headings stayed.");
    }

    private static void ListRanges()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(10));
        int chosen = 0, ticks = 0;
        list.Chosen += _ => chosen++;
        list.TickedChanged += () => ticks++;
        using var window = new Fixture(list);
        RowOf(list, "Folder 002").Focus();
        chosen = 0;
        window.Press(Key.Space);
        window.Press(Key.Down, with: ModifierKeys.Shift);
        window.Press(Key.Down, with: ModifierKeys.Shift);
        Equal("f2,f3,f4", string.Join(',', list.Ticked), "Shift with the arrow should tick the rows on the way.");
        window.Press(Key.Up, with: ModifierKeys.Shift);
        Equal("f2,f3", string.Join(',', list.Ticked), "Back on the way the tick should go again.");
        Check(chosen == 0 && ticks == 4 && FocusedRow() == "Folder 003", $"Ticking should not choose a row. The keyboard is on {FocusedRow()}, with {ticks} changes and {chosen} chosen.");
        window.Press(Key.End, with: ModifierKeys.Shift);
        Equal(8, list.Ticked.Count, "Shift+End should tick the rest.");
        list.SetTicked([]);
        RowOf(list, "Folder 001").Focus();
        window.Press(Key.Space);
        RowOf(list, "Folder 004").Focus();
        window.Press(Key.Space, with: ModifierKeys.Shift);
        Equal("f1,f2,f3,f4", string.Join(',', list.Ticked), "Shift with Space should tick every row from the last one to here.");
        list.SetTicked([]);
        RowOf(list, "Folder 001").Focus();
        window.Render();
        chosen = 0;
        // A real key, because the clicks are real too.
        keybd_event(0x11, 0, 0, 0);
        try
        {
            foreach (string name in (string[])["Folder 005", "Folder 007"])
            {
                // On a low screen a person scrolls to it first.
                RowOf(list, name).BringIntoView();
                window.Render();
                window.Click(RowOf(list, name));
            }
        }
        finally
        {
            keybd_event(0x11, 0, 2, 0);
        }
        Check(list.Ticked is ["f5", "f7"] && chosen == 0, "Ctrl should tick single rows without choosing them, not " + string.Join(',', list.Ticked) + ".");
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);

    private static void ListMenus()
    {
        var run = new List<string>();
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddText("Files", folder => folder.Files.ToString());
        list.AddMenu(folder => "More for " + folder.Name, folder =>
        [
            new Command("Rename", () => run.Add("rename " + folder.Id), "edit", "F2"), null, new Command("Remove", () => run.Add("remove " + folder.Id), "delete", "Delete") { IsDanger = true }
        ]);
        list.SetItems(Folders(5));
        int chosen = 0;
        list.Chosen += _ => chosen++;
        using var window = new Fixture(list);
        var row = RowOf(list, "Folder 002");
        row.Focus();
        window.Press(Key.F2);
        window.Press(Key.Delete);
        Equal("rename f2,remove f2", string.Join(',', run), "The shortcuts of the commands should work on the row.");
        row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonDownEvent });
        Check(chosen == 0 && list.ChosenId is null, "A right click should not choose the row.");
        window.Press(Key.F10, with: ModifierKeys.Shift);
        window.Render();
        Check(Parts<MenuButton>(row).Single().IsOpen, "Shift+F10 should open the menu of the row.");
        window.Press(Key.Escape);
        row.Focus();
        window.Press(Key.C, with: ModifierKeys.Control);
        Equal("Folder 002\t2", Clipboard.GetText(), "Ctrl+C should copy the words of the row.");
        list.CanTick = true;
        list.SetTicked(["f1", "f3"]);
        window.Render();
        RowOf(list, "Folder 002").Focus();
        window.Press(Key.C, with: ModifierKeys.Control);
        Equal("Folder 001\t1\r\nFolder 003\t3", Clipboard.GetText(), "Ctrl+C should copy the ticked rows.");
    }

    private static void SmallLists()
    {
        var list = new RecordList<Folder>("Keys", folder => folder.Id, folder => folder.Name) { IsSmall = true, MaxRows = 4 };
        list.AddColumn("", folder => new PanelLine("key", folder.Name, "ED25519", folder.Files + " files"), (line, folder) => line.Title = folder.Name);
        list.SetItems(Folders(2));
        var above = new PanelLine("folder", "Above", "Words");
        using var window = new Fixture(new ScrollViewer { Content = new Stack(above, list, new Border { Height = 900 }) }, 400);
        double line = above.ActualHeight, two = list.ActualHeight;
        Check(Math.Abs(two - 2 * line) < 2, $"Two rows should be as high as two lines of a panel, {2 * line}, not {two}.");
        double Left(DependencyObject part) => Parts<TextBlock>(part).First(text => text.IsVisible).TranslatePoint(new Point(), window.Window).X;
        Check(Math.Abs(Left(above) - Left(list)) < 1, $"The words should stand in line with the panel, {Left(above)}, not {Left(list)}.");
        list.SetItems(Folders(1000));
        window.Render();
        Check(Math.Abs(list.ActualHeight - 4.5 * line) < 3, $"More rows should scroll after four, at {4.5 * line}, not {list.ActualHeight}.");
        Check(Parts<ListBoxItem>(list).Count() < 60, $"The small list made {Parts<ListBoxItem>(list).Count()} rows.");
        Equal("ListItem", window.Find("Folder 000 · ED25519 · 0 files")?.Type, "A line in the list cannot be read.");
    }
}
