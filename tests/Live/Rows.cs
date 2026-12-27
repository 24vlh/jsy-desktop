using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>The next step in a row and the words that come with a row.</summary>
internal static partial class LiveChecks
{
    private sealed record Certificate(string Name, string State);

    private static (RecordList<Certificate> List, List<string> Done, Func<TaskCompletionSource?> Work) Certificates(int count = 6)
    {
        List<string> done = [];
        TaskCompletionSource? work = null;
        var list = new RecordList<Certificate>("Certificates", one => one.Name, one => one.Name);
        list.AddText("Name", one => one.Name);
        list.AddStep(one => one.State switch
        {
            "ends" => new NextStep("Renew", async () => { work = new(); await work.Task; done.Add("renew " + one.Name + " " + one.State); }) { Look = one.Name == list.ChosenId ? Jsy.Desktop.Look.Main : Jsy.Desktop.Look.Usual },
            "ordered" => new NextStep("Add the answer", () => done.Add("answer " + one.Name)),
            "locked" => new NextStep("Renew", () => done.Add("never"), "The vault is locked."),
            "used" => NextStep.None("Git uses it"),
            _ => null
        }, "Renew", "Add the answer", "Git uses it").HideBelow = 480;
        list.AddMenu(one => "More for " + one.Name, one => [new Command("Details", () => done.Add("details " + one.Name)), new Command("Renew", () => { }) { IsHidden = one.State != "ends" }]);
        string[] states = ["ends", "ordered", "locked", "used", "fine"];
        list.SetItems([.. Enumerable.Range(0, count).Select(i => new Certificate($"site {i:000}", states[i % states.Length]))]);
        return (list, done, () => work);
    }

    private static BusyButton? StepOf(RecordList<Certificate> list, string name) => Parts<BusyButton>(list).FirstOrDefault(button => button.IsVisible && AutomationProperties.GetName(button).EndsWith("· " + name, StringComparison.Ordinal));

    private static void StepsInRows()
    {
        var (list, done, work) = Certificates();
        int chosen = 0;
        list.Chosen += _ => chosen++;
        using var window = new Fixture(list);
        Equal("Renew · site 000", StepOf(list, "site 000") is { } step ? AutomationProperties.GetName(step) : "no step that names its record", "A screen reader can't tell the steps apart.");
        Check(StepOf(list, "site 003") is null && Parts<TextBlock>(list).Any(text => text is { IsVisible: true, Text: "Git uses it" }) && StepOf(list, "site 004") is null, "Words or nothing should stand where there is no step.");
        var widths = Parts<BusyButton>(list).Where(button => button.IsVisible).Select(button => button.ActualWidth).Distinct().ToArray();
        Check(widths.Length == 1 && Parts<TextBlock>(list).Where(text => text.IsVisible && text.Text == "Add the answer").All(text => text.ActualHeight < 30), "All steps should be equally wide and in one line.");
        Check(StepOf(list, "site 002") is { IsEnabled: false, ToolTip: "The vault is locked." }, "A step that is not possible should say why.");

        window.Click(StepOf(list, "site 001")!);
        window.Render();
        Equal("answer site 001", string.Join(',', done), "The step did not run.");
        Check(chosen == 0 && list.ChosenId is null, "The button of a row should not choose it.");

        var button = StepOf(list, "site 000")!;
        var row = Up<ListBoxItem>(button)!;
        (double height, double left) = (row.ActualHeight, Left(button, list));
        window.Click(button);
        window.Render();
        Check(button.IsBusy && row.ActualHeight == height && Left(button, list) == left && button.ActualWidth == widths[0], "The row moves while its work runs.");
        window.Click(button);
        list.Update(new Certificate("site 000", "ends"));
        Check(StepOf(list, "site 000") is { IsBusy: true }, "A refreshed row should still show the work.");
        work()!.SetResult();
        window.Until(() => !StepOf(list, "site 000")!.IsBusy, "The work did not end.");
        Equal("answer site 001,renew site 000 ends", string.Join(',', done), "A second press while the work runs should do nothing.");

        list.ChosenId = "site 000";
        list.Update(new Certificate("site 000", "ends"));
        window.Render();
        Check(ReferenceEquals(StepOf(list, "site 000")!.Style, Application.Current.FindResource("Primary")), "The step of the chosen row should be the main one.");
        list.Update(new Certificate("site 000", "fine"));
        window.Render();
        Check(StepOf(list, "site 000") is null, "A record in order has nothing to do.");
        Check(list.Step(new Certificate("site 000", "")) is { IsHidden: true } && list.Step(new Certificate("nobody", "")) is null, "The command of a record should know that there is nothing to do.");

        // The button has the keyboard and goes when its work is done. The row takes the keyboard, and nobody chose the row by that.
        list.ChosenId = null;
        chosen = 0;
        var pressed = StepOf(list, "site 005")!;
        pressed.Focus();
        window.Press(Key.Space);
        window.Render();
        Check(pressed.IsBusy, "Space does not press the step.");
        work()!.SetResult();
        window.Until(() => !pressed.IsBusy, "The work did not end.");
        list.Update(new Certificate("site 005", "fine"));
        window.Render();
        Check(FocusedRow() == "site 005", $"The keyboard should be on the row of the step, and is on {FocusedRow()}.");
        Check(chosen == 0 && list.ChosenId is null, $"The row was chosen because its button went away: {list.ChosenId}.");

        // A record can have no name yet.
        var nameless = new RecordList<Folder>("New folders", folder => folder.Id, _ => "");
        nameless.AddText("Files", folder => folder.Files.ToString());
        nameless.AddStep(folder => folder.Id == "f0" ? new NextStep("Give it a name", () => { }) : null, "Give it a name");
        nameless.SetItems(Folders(3));
        using var second = new Fixture(nameless);
        Equal("Give it a name", string.Join('|', Parts<BusyButton>(nameless).Where(button => button.IsVisible).Select(AutomationProperties.GetName)), "Only the first folder has a step.");
    }

    private static void StepsStayWithTheirRecord()
    {
        var (list, done, work) = Certificates(400);
        list.Activated += one => _ = list.Step(one)?.Run();
        using var window = new Fixture(list);
        window.Click(StepOf(list, "site 000")!);
        window.Render();
        Check(work() is not null && StepOf(list, "site 000") is { IsBusy: true }, "The press did not reach the step.");
        // WPF keeps the row that has the keyboard. Every other one goes when it is out of view.
        window.Before.Focus();
        // WPF takes rows out of the list when nothing else waits, and only while more than two pages of them are left over. So the person passes several pages.
        foreach (string far in (string[])["site 100", "site 200", "site 300", "site 399"])
        {
            list.ChosenId = far;
            window.Render();
        }
        for (int i = 0; i < 50 && StepOf(list, "site 000") is not null; i++) window.Wait(TimeSpan.FromMilliseconds(100));
        Check(StepOf(list, "site 000") is null, $"The row should be gone, or this shows nothing about one that comes back. The keyboard is on {Keyboard.FocusedElement}, and {Parts<ListBoxItem>(list).Count()} rows are there.");
        Throws<InvalidOperationException>(() => window.Click(Parts<ListBoxItem>(list).First()), "The test pressed a row that is scrolled out of view.", "is scrolled out of view");
        list.ChosenId = "site 000";
        window.Render();
        Check(StepOf(list, "site 000") is { IsBusy: true }, "The row forgot its work when it came back.");
        work()!.SetResult();
        window.Until(() => !StepOf(list, "site 000")!.IsBusy, "The work did not end.");
        // Enter on a row does the same.
        list.ChosenId = "site 001";
        window.Render();
        Check(Parts<ListBoxItem>(list).First(row => row.IsSelected).Focus(), "The chosen row does not take the keyboard.");
        window.Press(Key.Enter);
        window.Render();
        Equal("answer site 001", done[^1], "Enter should do the step of the row.");

        // A ticked record that the search hides is copied with the others. Its row was never made.
        list.CanTick = true;
        list.SetItems([.. list.Items], one => one.Name != "site 398");
        list.SetTicked(["site 398", "site 001"]);
        window.Render();
        Parts<ListBoxItem>(list).First(row => row.DataContext.ToString() == "site 001").Focus();
        window.Press(Key.C, with: ModifierKeys.Control);
        string[] copied = Clipboard.GetText().Split("\r\n");
        Check(copied.Length == 2 && copied[0].StartsWith("site 001", StringComparison.Ordinal) && copied[1].StartsWith("site 398", StringComparison.Ordinal), "Both ticked records should be copied, not " + string.Join('|', copied));
    }

    private static void StepsInANarrowList()
    {
        var (list, done, _) = Certificates();
        using var window = new Fixture(list, width: 440);
        Check(StepOf(list, "site 001") is null, "A narrow list should leave the button out.");
        MenuButton menu = Parts<MenuButton>(list).ElementAt(1);
        window.Click(menu);
        window.Render();
        var first = window.Find("Add the answer");
        Check(first is { Type: "MenuItem", Enabled: true }, "The menu should have the step that has no room.");
        window.Invoke("Add the answer");
        window.Render();
        Equal("answer site 001", string.Join(',', done), "The step in the menu did not run.");
        window.Click(Parts<MenuButton>(list).ElementAt(0));
        window.Render();
        Equal("Details|Renew", string.Join('|', OpenMenu()!.Items.OfType<MenuItem>().Select(item => item.Header)), "A command that the menu has already should not stand in it twice.");
        window.Press(Key.Escape);
        menu = Parts<MenuButton>(list).ElementAt(4);
        window.Click(menu);
        window.Render();
        Check(window.Find("Details") is not null && window.Find("Renew") is null, "A record in order should have only its usual menu.");
        window.Press(Key.Escape);
    }

    private static void RowsExplain()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(3));
        string? words = "It came with the last backup.";
        list.Hint = folder => folder.Id == Folders(1)[0].Id ? words : null;
        using var window = new Fixture(list);
        ListBoxItem[] Rows() => [.. Parts<ListBoxItem>(list)];
        Check(Rows()[0].ToolTip is ToolTip && AutomationProperties.GetHelpText(Rows()[0]) == words && ToolTipService.GetShowsToolTipOnKeyboardFocus(Rows()[0]) == true, "The words of a row do not come with the pointer, the keyboard and a screen reader.");
        Check(Rows()[1].ToolTip is null, "A row without words should show none.");
        words = "";
        list.Update(Folders(1)[0]);
        Check(Rows()[0].ToolTip is null && AutomationProperties.GetHelpText(Rows()[0]) == "", "Words that are gone should not show.");
        list.Hint = _ => "Everyone";
        Check(Rows().All(row => AutomationProperties.GetHelpText(row) == "Everyone"), "A new explanation should reach the rows that are there.");
    }

    private static T? Up<T>(DependencyObject? part) where T : DependencyObject
    {
        while (part is not (null or T)) part = System.Windows.Media.VisualTreeHelper.GetParent(part);
        return part as T;
    }
}
