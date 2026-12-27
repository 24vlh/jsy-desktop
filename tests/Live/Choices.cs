using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>What follows from a tick or a switch happens whoever makes it: the pointer, the keyboard or a screen reader.</summary>
internal static partial class LiveChecks
{
    private static void ChoicesAreHeard()
    {
        List<bool> heard = [];
        var tick = Choice.Tick("Bring it back", "", heard.Add);
        var turn = Choice.Switch("Ask first", "", heard.Add);
        using var window = new Fixture(new Stack(tick, turn));
        window.Toggle("Bring it back");
        Equal("True", string.Join(',', heard), "A screen reader ticked the box, and nothing followed.");
        window.Click(tick);
        window.Render();
        Equal("True,False", string.Join(',', heard), "A click was not heard once.");
        turn.Focus();
        window.Press(Key.Space);
        Equal("True,False,True", string.Join(',', heard), "Space was not heard once.");
        (tick.IsChecked, turn.IsChecked) = (true, false);
        window.Render();
        Equal(3, heard.Count, "Code that sets a tick is no wish of the person.");
    }

    private static void ChoicesShowWhatCounts()
    {
        bool kept = false;
        List<bool> asked = [];
        TaskCompletionSource? answer = null;
        var turn = Choice.Switch("Connect it again after a restart", "Windows does it at the sign-in.", () => kept, async on =>
        {
            asked.Add(on);
            answer = new();
            await answer.Task;
            kept = on;
        });
        using var window = new Fixture(new Stack(turn));
        string Below() => string.Join('|', Parts<TextBlock>(turn).Where(text => text.IsVisible).Skip(2).Select(text => text.Text));
        window.Heard();

        window.Toggle("Connect it again after a restart");
        Check(turn.IsChecked == true, "While the change runs the switch should show the wish.");
        Equal("", Below(), "A short wait needs no word, and the lines below would jump.");
        window.Until(() => Below() == "Busy", "After a moment the switch should say that it is still working.");
        Equal("Busy", window.Ask("Connect it again after a restart", part => part.Current.ItemStatus), "A screen reader doesn't learn that the change still runs.");
        window.Toggle("Connect it again after a restart");
        Check(turn.IsChecked == true && asked.Count == 1, "A second wish has to wait for the answer to the first.");
        answer!.SetResult();
        window.Until(() => Below() == "", "The word stayed after the change was done.");
        Check(turn.IsChecked == true && kept, "The change was done, and the switch doesn't show it.");

        window.Toggle("Connect it again after a restart");
        answer.SetException(new InvalidOperationException("Windows did not allow it."));
        window.Until(() => Below().Length > 0, "A refusal needs its reason.");
        Equal("Not changed: Windows did not allow it.", Below(), "The reason is not the one that was given.");
        Check(turn.IsChecked == true, "The switch shows a change that was refused.");
        Check(window.Heard().Contains("Not changed: Windows did not allow it."), "A screen reader doesn't hear the reason.");

        window.Toggle("Connect it again after a restart");
        answer.SetException(new OperationCanceledException());
        window.Until(() => turn.IsChecked == true, "After a cancelled change the switch should go back.");
        Equal("", Below(), "The person cancelled it, so there is nothing to explain, and the old reason is over.");

        kept = false;
        Choice.Refresh(turn);
        Check(turn.IsChecked == false && asked.Count == 3, "After a change from elsewhere the switch should show it and ask for nothing.");

        // Changed elsewhere, and nobody told the switch. It shows Off, so the person means On, and that counts already.
        kept = true;
        window.Toggle("Connect it again after a restart");
        Check(turn.IsChecked == true && asked.Count == 3, $"The switch should turn round what the person sees. It asked {asked.Count - 3} times and shows {turn.IsChecked}.");
        AwayAndBack(window, () => kept = false);
        window.Until(() => turn.IsChecked == false, "The person changed it in another program and comes back to the old answer.");
        Equal(3, asked.Count, "To look again should change nothing.");

        bool lost = false;
        var blind = Choice.Switch("Keep a copy", "", () => lost ? throw new InvalidOperationException("The drive is gone.") : false, _ => lost = true);
        using var second = new Fixture(new Stack(blind));
        second.Toggle("Keep a copy");
        second.Until(() => Parts<TextBlock>(blind).Any(text => text.IsVisible && text.Text == "Couldn't read how things are now: The drive is gone."), "After the change nobody knows what counts, and the switch should say so.");
        lost = false;
    }

    /// <summary>The person goes to another window and comes back.</summary>
    private static void AwayAndBack(Fixture window, Action meanwhile)
    {
        var other = new System.Windows.Window { Width = 240, Height = 160, ShowInTaskbar = false };
        other.Show();
        other.Activate();
        window.Render();
        meanwhile();
        other.Close();
        window.Window.Activate();
        window.Render();
    }

    private static void DeafChoices()
    {
        var deaf = Choice.Tick("Only the click");
        deaf.Click += (_, _) => { };
        var good = Choice.Tick("Checked and the click");
        good.Click += (_, _) => { };
        good.Checked += (_, _) => { };
        using var window = new Fixture(new Stack(deaf, good, Choice.Tick("Read later"), Choice.Switch("With its change", "", _ => { }), new Button { Content = "A button" }));
        string[] found = Pictures.Deaf(window.Window);
        Check(found.Length == 1 && found[0].Contains("Only the click"), "The one choice that a screen reader can't use should be found, and no other. Found: " + string.Join('|', found));
    }
}
