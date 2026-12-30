using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Forms: when a field is checked, secrets, lists of values, numbers and dates.</summary>
internal static partial class LiveChecks
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(120);

    private static void FormLeaving()
    {
        var name = new TextBox();
        var other = new TextBox();
        var field = new Field("_Name", name, "How the list shows it.");
        var form = new Form(field, new Field("_Note", other));
        form.Check(field, () => name.Text.Length == 0 ? "Enter a name." : name.Text.Contains('/') ? "A name has no slash." : null);
        using var window = new Fixture(form);
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Tab);
        window.Wait(Soon);
        Check(other.IsKeyboardFocused && field.Error.Length == 0, "A field that was only passed says something.");
        name.Focus();
        name.Text = "a/b";
        Equal("", field.Error, "A field is checked while the person types.");
        window.Heard();
        other.Focus();
        window.Wait(Soon);
        Equal("A name has no slash.", field.Error, "A field is not checked when it is left.");
        Check(Theme.GetIsInvalid(name), "The wrong field is not marked.");
        Equal("A name has no slash.", string.Join('|', window.Heard()), "The error is not read out once.");
        name.Focus();
        name.Text = "ab";
        Equal("", field.Error, "The error stays after the correction.");
        Check(form.IsChanged, "The form does not know that something was typed.");
        name.Text = "";
        Check(!form.IsChanged, "The value at the start counts as a change.");
    }

    private static void FormSubmit()
    {
        TextBox first = new(), second = new() { Text = "x" };
        Field one = new("_First", first), two = new("_Second", second);
        var hidden = new Field("_Third", new TextBox()) { Visibility = Visibility.Collapsed };
        int done = 0;
        var form = new Form(hidden, one, two);
        form.Check(two, () => second.Text.Length == 0 ? "Second is empty." : null);
        form.Check(one, () => first.Text.Length == 0 ? "First is empty." : null);
        form.Check(hidden, () => "Never shown.");
        var add = form.Submit("Add", () =>
        {
            done++;
            if (first.Text == "taken") one.Error = "This name exists already.";
        });
        using var window = new Fixture(new StackPanel { Children = { form, add.Button(Jsy.Desktop.Look.Main) } });
        second.Focus();
        second.Text = "";
        window.Press(Key.Enter);
        Check(done == 0 && first.IsKeyboardFocused, "The keyboard is not at the first wrong field in the order of the form.");
        Check(one.Error.Length > 0 && two.Error.Length > 0, "Not every wrong field says why.");
        first.Text = "taken";
        second.Text = "y";
        window.Invoke("Add");
        window.Wait(Soon);
        Check(done == 1 && first.IsKeyboardFocused && form.IsChanged, "An error from the work does not lead back to its field.");
        window.Invoke("Add");
        window.Wait(Soon);
        Equal(2, done, "The error from the work before holds the button back.");
        first.Text = "free";
        window.Invoke("Add");
        window.Wait(Soon);
        Check(done == 3 && !form.IsChanged && one.Error.Length == 0, "The form is not done after the work.");
    }

    private static void FormSlowCheck()
    {
        TextBox server = new(), note = new();
        var field = new Field("_Server", server, "A name.");
        var asked = new List<(string Text, TaskCompletionSource<string?> Answer, CancellationToken Stop)>();
        int done = 0;
        var form = new Form(field, new Field("_Note", note));
        form.CheckLater(field, stop =>
        {
            asked.Add((server.Text, new(), stop));
            return asked[^1].Answer.Task;
        }, () => $"{server.Text} answers");
        var add = form.Submit("Add", () => { done++; });
        using var window = new Fixture(new StackPanel { Children = { form, add.Button() } });
        server.Focus();
        server.Text = "one";
        note.Focus();
        // The ring comes from another thread. The first time, when Windows still loads and scans what that needs, it came after 0.9 seconds.
        window.Until(() => asked.Count == 1 && Reads(field, "Checking…"), "The slow check does not show.");
        Check(note.IsKeyboardFocused, "The slow check stops the person.");
        server.Text = "two";
        Check(asked[0].Stop.IsCancellationRequested, "The old check goes on.");
        asked[0].Answer.SetResult("Old answer.");
        window.Wait(Soon);
        Equal("", field.Error, "The old answer won.");
        window.Invoke("Add");
        window.Wait(Soon);
        Check(asked.Count == 2 && done == 0 && add.IsBusy, "The main button does not wait for the check.");
        asked[1].Answer.SetResult(null);
        window.Wait(Soon);
        Check(done == 1 && field.Good == "two answers", "A good answer does not lead on.");
        server.Text = "three";
        Equal("", field.Good, "The good answer stays after a change.");
        window.Invoke("Add");
        note.Text = "typed meanwhile";
        asked[^1].Answer.TrySetResult(null);
        window.Wait(Soon);
        Check(done == 1 && form.Error.Length > 0, "The work ran with values that changed during the check.");
        window.Invoke("Add");
        window.Wait(Soon);
        asked[^1].Answer.SetException(new IOException("No network."));
        window.Wait(Soon);
        Check(done == 1 && field.Error.Contains("No network."), "A check that failed is not shown.");
    }

    /// <summary>Whether a server answers already is good to know. Nobody has to wait for it.</summary>
    private static void FormTells()
    {
        TextBox server = new(), note = new();
        var field = new Field("_Server", server, "A name.");
        var asked = new List<(string Text, TaskCompletionSource<string?> Answer, CancellationToken Stop)>();
        int done = 0;
        var form = new Form(field, new Field("_Note", note));
        bool taken = false;
        form.Check(field, () => server.Text.Length == 0 ? "Enter a name." : taken ? "Another server has this name." : null);
        form.TellLater(field, stop =>
        {
            asked.Add((server.Text, new(), stop));
            return asked[^1].Answer.Task;
        });
        var add = form.Submit("Add", () => { done++; });
        using var window = new Fixture(new StackPanel { Children = { form, add.Button() } });
        server.Focus();
        server.Text = "one";
        note.Focus();
        window.Until(() => asked.Count == 1 && Reads(field, "Checking…"), "The look does not show.");
        window.Invoke("Add");
        window.Wait(Soon);
        Check(done == 1 && !asked[0].Stop.IsCancellationRequested, "The main button waits for a look that only informs.");
        asked[0].Answer.SetResult("Nothing answers there yet.");
        window.Wait(Soon);
        Check(Reads(field, "Nothing answers there yet.") && field.Error.Length == 0 && field.Good.Length == 0 && !Reads(field, "A name."), "The words do not stand in place of the help.");
        Check(!Parts<Symbol>(field).Any(sign => sign.IsVisible), "What only informs should have no sign.");
        server.Focus();
        server.Text = "two";
        Check(Reads(field, "A name."), "The words are about the value before.");
        note.Focus();
        window.Wait(Soon);
        server.Focus();
        server.Text = "three";
        Check(asked.Count == 2 && asked[1].Stop.IsCancellationRequested, "The old look goes on.");
        asked[1].Answer.SetResult("Old answer.");
        note.Focus();
        window.Wait(Soon);
        asked[2].Answer.SetException(new InvalidOperationException("No network."));
        window.Wait(Soon);
        Check(!Reads(field, "Old answer.") && Reads(field, "This could not be checked. No network.") && field.Error.Length == 0, "A look that failed should say so and hold nothing back.");
        window.Invoke("Add");
        window.Wait(Soon);
        Equal(2, done, "A look that failed holds the main button back.");

        // What a check finds can change without a new value. The next look at this value takes the place of the one that still runs.
        server.Focus();
        server.Text = "four";
        note.Focus();
        window.Wait(Soon);
        Check(asked.Count == 4 && !asked[3].Stop.IsCancellationRequested, $"The new value should have its own look, and there were {asked.Count}.");
        taken = true;
        window.Invoke("Add");
        window.Wait(Soon);
        Check(done == 2 && field.Error == "Another server has this name.", "The main button took a value that another server has.");
        taken = false;
        note.Focus();
        window.Wait(Soon);
        Check(asked.Count == 5 && asked[3].Stop.IsCancellationRequested, $"There were {asked.Count} looks, and the one before {(asked[3].Stop.IsCancellationRequested ? "ended" : "goes on")}.");
    }

    private static void FormUnfinished()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var name = new TextBox();
        var password = new SecretField("_Password");
        var form = new Form(new Field("_Name", name), password);
        var panel = new SidePanel { Title = "Add key", Body = form };
        bool fails = false;
        panel.SetCommands(form.Submit("Add key", () =>
        {
            password.Take().Dispose();
            shell.ClosePanel();
            if (fails) throw new IOException("The drive is full.");
        }));
        form.Keep(shell.Page!);
        shell.Open(panel);
        window.Render();
        window.Press(Key.Escape);
        Check(shell.Panel is null && window.Find("Continue") is null, "An empty form is kept.");
        shell.Open(panel);
        window.Render();
        name.Text = "Studio";
        ((PasswordBox)password.Input).Password = "synthetic";
        window.Press(Key.Escape);
        window.Render();
        Check(password.IsEmpty && name.Text == "Studio", "The secret stays, or the rest is lost.");
        window.Invoke("Continue");
        window.Render();
        Check(shell.Panel == panel && window.Find("Continue") is null, "Continue does not lead back.");
        window.Press(Key.Escape);
        window.Render();
        window.Invoke("Dismiss");
        window.Render();
        Check(name.Text.Length == 0 && window.Find("Continue") is null, "Dismiss keeps something.");
        shell.Open(panel);
        window.Render();
        (name.Text, ((PasswordBox)password.Input).Password, fails) = ("Studio", "synthetic", true);
        window.Invoke("Add key");
        window.Wait(Soon);
        Check(window.Find("Continue") is not null && name.Text == "Studio", "Work that failed after the panel closed loses the form.");
    }

    private static void FormPaths() => InFolder(folder =>
    {
        var target = new PathField("_Folder", PathMode.Folder, "test");
        var name = new TextBox();
        var field = new Field("_Name", name);
        int done = 0;
        var form = new Form(field, target);
        form.Check(field, () => name.Text.Length == 0 ? "Enter a name." : null);
        var save = form.Submit("Save", () => { done++; });
        using var window = new Fixture(new StackPanel { Children = { form, save.Button() } });
        window.Invoke("Save");
        window.Until(() => name.IsKeyboardFocused && target.Error.Length > 0, "The first wrong field does not come before the path, or the path says nothing.");
        name.Text = "Studio";
        window.Invoke("Save");
        window.Until(() => target.Editor.IsKeyboardFocused, "A missing path does not get the keyboard.");
        target.Editor.Text = folder;
        window.Invoke("Save");
        window.Until(() => done == 1, "A good path does not lead on.");
    });

    private static void SecretFields()
    {
        var first = new SecretField("_New password", SecretMode.New);
        var again = new SecretField("_Repeat password", SecretMode.Repeat) { Of = first };
        var form = new Form(first, again);
        using var window = new Fixture(form);
        PasswordBox one = (PasswordBox)first.Input, two = (PasswordBox)again.Input;
        one.Focus();
        one.Password = "correct horse battery staple";
        Equal(SecretStrength.Good, first.Strength, "The strength is wrong.");
        two.Focus();
        two.Password = "correct horsf";
        Equal("", again.Error, "“Differs” comes while the person types.");
        window.After.Focus();
        window.Wait(Soon);
        Check(again.Error.Length > 0, "The difference goes unnoticed.");
        two.Password = "correct horse";
        Equal("", again.Error, "The beginning of the right answer is still wrong.");
        two.Password = one.Password;
        Check(again.Good.Length > 0, "Both are the same and nothing says so.");
        one.Password = "short";
        Equal("", again.Good, "The first entry changed and both are still the same.");
        window.Invoke("Make a good one");
        window.Wait(Soon);
        Check(first.Strength == SecretStrength.Strong && first.Length == 24 && two.Password == one.Password, "The new password is not in both fields.");
        Check(Parts<TextBox>(one).Any(text => text.IsVisible && text.Text == one.Password), "The person cannot see the new password.");
        window.Invoke("Copy New password");
        window.Wait(Soon);
        Equal(one.Password, Clipboard.GetText(), "The password was not copied.");
        Check(Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing") && Clipboard.GetData("CanIncludeInClipboardHistory") is MemoryStream { Length: >= 4 }, "Windows may keep the password.");
        using (var secret = first.Take()) Equal(24, secret.Length, "The secret is not complete.");
        Check(first.IsEmpty && again.IsEmpty, "The secret stays in its field.");
        SafeClipboard.TakeBack();
        Check(!Clipboard.ContainsText(), "The secret stays in the clipboard.");
        SafeClipboard.Copy("synthetic", TimeSpan.FromMilliseconds(200));
        Clipboard.SetText("from somebody else");
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal("from somebody else", Clipboard.GetText(), "What another program copied was cleared.");
        SafeClipboard.Copy("synthetic", TimeSpan.FromMilliseconds(200));
        window.Wait(TimeSpan.FromMilliseconds(400));
        Check(!Clipboard.ContainsText(), "The time does not clear the secret.");
    }

    private static void SecretTries()
    {
        var keys = new KeyTime();
        var password = new SecretField("_Master password") { Keys = keys };
        int asked = 0;
        var form = new Form(new Field("_Name", new TextBox { Text = "Studio" }), password);
        var open = form.Submit("Open", () =>
        {
            if (keys.IsOpen) return;
            asked++;
            using var given = password.Take();
            using var right = new Secret("synthetic");
            if (given.Is(right)) keys.Open(TimeSpan.FromSeconds(1));
            else password.Wrong();
        });
        using var window = new Fixture(new StackPanel { Children = { form, open.Button() } });
        var box = (PasswordBox)password.Input;
        window.Invoke("Open");
        window.Wait(Soon);
        Check(asked == 0 && box.IsKeyboardFocusWithin && password.Error.Length > 0, "An empty password was accepted.");
        for (int i = 0; i < 3; i++)
        {
            box.Password = "wrong";
            window.Invoke("Open");
            window.Wait(Soon);
        }
        Check(asked == 3 && password.IsEmpty && password.Error.Contains("5 seconds"), "The third wrong password brings no pause.");
        box.Password = "synthetic";
        window.Invoke("Open");
        window.Wait(Soon);
        Equal(3, asked, "The pause does not hold the button back.");
        window.Wait(TimeSpan.FromSeconds(5.2));
        window.Invoke("Open");
        window.Wait(Soon);
        Check(asked == 4 && keys.IsOpen && keys.Until is not null && !password.IsVisible, "The field is still there while the keys are open.");
        window.Invoke("Open");
        window.Wait(TimeSpan.FromSeconds(1.2));
        Check(asked == 4 && !keys.IsOpen && password.IsVisible, "The keys do not lock after their time.");
    }

    /// <summary>The program takes the password and needs a moment. The empty field is its own doing, so nothing is missing, and what it says afterwards stays until the person types.</summary>
    private static void TakenSecrets()
    {
        var password = new SecretField("_Password");
        TaskCompletionSource checkedIt = null!;
        var again = new Command("Continue", async () =>
        {
            using var given = password.Take();
            await checkedIt.Task;
            password.Wrong("This password does not fit.");
        }).Button();
        using var window = new Fixture(new StackPanel { Children = { password, again } });
        var box = (PasswordBox)password.Input;
        foreach (int time in Enumerable.Range(1, 2))
        {
            window.Click(box);
            box.Password = "wrong";
            checkedIt = new TaskCompletionSource();
            window.Click(again);
            window.Wait(TimeSpan.FromMilliseconds(350));
            Check(password.IsEmpty && !box.IsKeyboardFocusWithin && password.Error.Length == 0, $"While the program checks the password for the {time}. time, the field says \"{password.Error}\".");
            checkedIt.SetResult();
            window.Until(() => password.Error.Length > 0, "The answer of the program does not show.");
            window.Click(window.After);
            window.Wait(Soon);
            Equal("This password does not fit.", password.Error, "The person only left the field, and the answer became another one.");
        }
        window.Click(box);
        box.Password = "x";
        box.Password = "";
        window.Click(window.After);
        window.Wait(Soon);
        Check(password.Error.Length > 0 && password.Error != "This password does not fit.", "Who deletes the password and leaves should hear that it is empty.");

        // The form stays open after its work, for example for the next key. The program only read the password, and still nothing of it may stay.
        var secret = new SecretField("_Password of the key");
        int saved = 0;
        var form = new Form(secret);
        var save = form.Submit("Save", () => { using var read = secret.Read(); saved++; });
        using var second = new Fixture(new StackPanel { Children = { form, save.Button(Jsy.Desktop.Look.Main) } });
        ((PasswordBox)secret.Input).Password = "correct";
        second.Invoke("Save");
        second.Until(() => saved == 1, "The form did not do its work.");
        second.Render();
        Check(secret.IsEmpty && secret.Error.Length == 0 && !form.IsChanged, $"The work went well, and the password is {(secret.IsEmpty ? "gone" : "still there")}, the field says \"{secret.Error}\", and the form is {(form.IsChanged ? "" : "not ")}changed.");
    }

    private static void IdleLocks()
    {
        using var window = new Fixture(new TextBox());
        int locked = 0;
        using var idle = IdleLock.Watch(window.Window, TimeSpan.FromSeconds(1), () => locked++);
        window.Wait(TimeSpan.FromSeconds(1.3));
        Equal(1, locked, "Nobody used the window and it is still open.");
        window.Wait(TimeSpan.FromSeconds(1.3));
        Equal(1, locked, "It locks again although nobody was there.");
        window.Point(window.Before);
        window.Wait(TimeSpan.FromMilliseconds(500));
        window.Point(window.After);
        window.Wait(TimeSpan.FromMilliseconds(700));
        Equal(1, locked, "It locks while somebody uses it.");
        window.Wait(TimeSpan.FromSeconds(1));
        Equal(2, locked, "It does not lock a second time.");
        idle.Time = TimeSpan.Zero;
        window.Point(window.Before);
        window.Wait(TimeSpan.FromSeconds(1.2));
        Equal(2, locked, "It locks although the person switched that off.");
    }

    /// <summary>An application beside the clock: the person works in other programs, and its window may be hidden.</summary>
    private static void IdleElsewhere()
    {
        using var window = new Fixture(new TextBox());
        int locked = 0, paused = 0, back = 0;
        using var idle = IdleLock.Watch(window.Window, TimeSpan.FromSeconds(1), () => locked++);
        void Work()
        {
            for (int i = 0; i < 9; i++)
            {
                Fixture.Elsewhere();
                window.Wait(TimeSpan.FromMilliseconds(200));
            }
        }
        Work();
        Equal(1, locked, "At first only the application itself should count.");
        idle.Use = IdleUse.Computer;
        Work();
        Equal(1, locked, "It locks while the person works in another program.");
        window.Window.Hide();
        Work();
        Equal(1, locked, "It locks while the person works and its window is hidden.");
        window.Wait(TimeSpan.FromSeconds(1.5));
        Equal(2, locked, "It does not lock while its window is hidden.");
        window.Wait(TimeSpan.FromSeconds(1.5));
        Equal(2, locked, "It locks again although nobody was there.");
        Work();
        window.Wait(TimeSpan.FromSeconds(2.4));
        Equal(3, locked, "It does not lock a second time after the person came back.");
        window.Window.Show();

        idle.Time = TimeSpan.Zero;
        locked = 0;
        const int session = 0x2b1, power = 0x218;
        News(session, 7);
        window.Until(() => locked == 1, "Without another action a locked Windows should lock the application.");
        (idle.WindowsLocks, idle.WindowsUnlocks) = (() => paused++, () => back++);
        News(session, 7);
        window.Until(() => paused == 1, "The own action for a locked Windows does not come.");
        News(session, 8);
        window.Until(() => back == 1, "The person is back and nobody says so.");
        Equal(1, locked, "It locks although a locked Windows should only pause.");
        News(power, 4);
        window.Until(() => locked == 2, "It does not lock before the PC sleeps.");
        News(session, 2);
        window.Until(() => locked == 3, "It does not lock when another person signs in.");
        News(session, 6);
        window.Until(() => locked == 4 && paused == 1, "It does not lock when the person signs out.");
    }

    /// <summary>Send the news of Windows about the session and the power to the hidden window that listens for them in this program.</summary>
    private static void News(int message, nint what)
    {
        int sent = 0;
        EnumWindows((window, _) =>
        {
            var name = new System.Text.StringBuilder(200);
            GetClassName(window, name, name.Capacity);
            GetWindowThreadProcessId(window, out int process);
            if (process == Environment.ProcessId && name.ToString().StartsWith(".NET-BroadcastEventWindow") && PostMessage(window, message, what, 0)) sent++;
            return true;
        }, 0);
        Check(sent > 0, "Nothing listens to the news of Windows.");
    }

    private delegate bool Each(nint window, nint data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(Each each, nint data);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int length);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(nint window, out int process);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint key, nint data);

    private static void ListEditors()
    {
        var names = new ListEditor("_Names", name => name.Contains(' ') ? "A name has no spaces." : null) { Values = ["one"] };
        var form = new Form(names);
        using var window = new Fixture(form);
        var box = (TextBox)names.Input;
        box.Focus();
        box.Text = "two";
        window.Press(Key.Enter);
        Equal("one|two", string.Join('|', names.Values), "Enter does not add the value.");
        box.Text = "not good";
        window.Press(Key.Enter);
        Check(names.Values.Count == 2 && box.Text == "not good" && names.Error.Length > 0, "A wrong value was added or lost.");
        box.Text = "";
        Equal("", names.Error, "The error stays without its value.");
        Clipboard.SetText("three\r\nTWO; also bad\r\n\r\nfour");
        box.Paste();
        window.Render();
        Equal("one|two|three|also bad|four", string.Join('|', names.Values), "Several values were not pasted one by one.");
        Check(names.Good.Contains("3 added") && names.Good.Contains("1 was"), "The result of the paste is not said.");
        window.Before.Focus();
        window.Wait(Soon);
        Check(names.Error.Contains("1 entry"), "A wrong value in the list goes unnoticed.");
        window.Invoke("Change also bad");
        window.Render();
        var editor = (TextBox)Keyboard.FocusedElement;
        Equal("also bad", editor.Text, "The value cannot be changed in its place.");
        editor.Text = "good";
        window.Press(Key.Enter);
        Check(names.Values.Contains("good") && names.Error.Length == 0 && box.IsKeyboardFocused, "The corrected value is not taken.");
        window.Invoke("Remove one");
        window.Render();
        Check(!names.Values.Contains("one") && box.IsKeyboardFocused, "The value was not removed, or the keyboard is lost.");
        box.Text = "five";
        window.After.Focus();
        window.Wait(Soon);
        Check(names.Values.Contains("five"), "A value that was written but not added is lost.");
        form.Forget();
        Equal("one", string.Join('|', names.Values), "The values at the start did not come back.");
    }

    private static void KnownValues()
    {
        var use = new ListEditor("_Use for", [new KnownValue("sign", "Signature", "Signs documents."), new KnownValue("mail", "E-mail")]) { Values = ["mail", "1.2.3.4"] };
        var form = new Form(use);
        using var window = new Fixture(form);
        Equal("mail|1.2.3.4", string.Join('|', use.Values), "A value that is not known was lost.");
        Equal("Signs documents.", window.Ask("Signature", element => element.Current.HelpText), "The explanation cannot be read.");
        use.Values = [];
        int done = 0;
        _ = form.Submit("Save", () => { done++; }).Run();
        window.Render();
        Check(done == 0 && use.Error.Length > 0 && Keyboard.FocusedElement is CheckBox, "No choice at all was accepted.");
        window.Press(Key.Space);
        Check(use.Error.Length == 0 && use.Values.Count == 1, "The choice does not take the error back.");
    }

    private static void NumberFields()
    {
        var size = new NumberField("_Size", 1, 500, "GB") { Step = 10, Decimals = 1, Value = 37 };
        var days = new NumberField("_Days", 0, 30) { UnitFor = days => days == 1 ? "day" : "days", Value = 1 };
        using var window = new Fixture(new Form(size, days));
        var box = (TextBox)size.Input;
        Equal("From 1 to 500 GB.", size.Help, "The limits are not said.");
        Equal("Edit", window.Find("Size, GB", ControlType.Edit)?.Type, "The unit is not in the name.");
        box.Focus();
        window.Press(Key.Up);
        Equal(40m, size.Value, "The arrow key does not lead to a round number.");
        window.Press(Key.PageUp);
        window.Press(Key.PageDown);
        window.Press(Key.PageDown);
        Equal(1m, size.Value, "The Page keys pass the limit.");
        box.Text = "1,5";
        Equal(1.5m, size.Value, "The comma is not understood.");
        box.Text = "900";
        window.Before.Focus();
        window.Wait(Soon);
        Check(size.Value is null && size.Error.Contains("500 GB") && box.Text == "900", "A number outside the limits was changed or accepted.");
        Check(Parts<TextBlock>(days).Any(text => text.Text == "day"), "One day has the wrong word.");
        days.Value = 12;
        window.Render();
        Check(Parts<TextBlock>(days).Any(text => text.Text == "days"), "Twelve days have the wrong word.");
        window.Click(Parts<Button>(days).Last());
        Check(days.Value == 13 && days.Input.IsKeyboardFocused, "The button for the pointer does nothing.");
        double height = days.ActualHeight;
        days.Width = 112;
        window.Render();
        Check(Parts<Button>(days).All(arrow => !arrow.IsVisible) && Math.Abs(days.ActualHeight - height) < 30, "Without room the arrows should stay away, not stand below the field.");
        days.Width = double.NaN;
        window.Render();
        Check(Parts<Button>(days).All(arrow => arrow.IsVisible), "The arrows did not come back.");
    }

    private static void DateFields()
    {
        var until = new DateField("_Valid until") { Least = DateTime.Today, Most = DateTime.Today.AddYears(5) };
        until.OfferYears(1);
        using var window = new Fixture(new Form(until));
        var box = (TextBox)until.Input;
        window.Invoke("Valid until: 1 year");
        window.Render();
        Equal(DateTime.Today.AddYears(1), until.Value, "The offered date is wrong.");
        box.Focus();
        window.Press(Key.Down);
        window.Press(Key.PageUp);
        Equal(DateTime.Today.AddYears(1).AddDays(-1).AddMonths(1), until.Value, "The keys do not change the date.");
        box.Text = "someday";
        window.Before.Focus();
        window.Wait(Soon);
        Check(until.Value is null && box.Text == "someday" && until.Error.Length > 0, "What cannot be read was lost or accepted.");
        until.Value = DateTime.Today.AddDays(2);
        box.Focus();
        window.Press(Key.F4);
        window.Wait(Soon);
        Check(Keyboard.FocusedElement is CalendarDayButton, "The calendar does not take the keyboard.");
        window.Press(Key.Right);
        Equal(DateTime.Today.AddDays(2), until.Value, "The date changes before it is chosen.");
        window.Press(Key.Enter);
        window.Wait(Soon);
        Check(until.Value == DateTime.Today.AddDays(3) && box.IsKeyboardFocused, "The day from the calendar is not taken.");
        window.Press(Key.F4);
        window.Wait(Soon);
        window.Press(Key.Escape);
        window.Wait(Soon);
        Check(!Parts<Popup>(until).Any(popup => popup.IsOpen) && box.IsKeyboardFocused, "Escape does not close the calendar.");
        var opener = Parts<Button>(until).First(button => (button.Tag as string) == "calendar");
        for (int round = 1; round <= 6; round++)
        {
            window.Click(opener);
            Check(Parts<Popup>(until).Any(popup => popup.IsOpen), $"Round {round}: a click should open the calendar.");
            window.Click(opener);
            Check(!Parts<Popup>(until).Any(popup => popup.IsOpen), $"Round {round}: a second click should close the calendar.");
        }
        InEveryTheme(window, _ => Check(box.Foreground == Colour("text"), "The date has the wrong colour."));
    }

    /// <summary>Two short fields that are read together. When the room goes, they go below each other, and nothing that was typed or said is lost.</summary>
    private static void FieldPairs()
    {
        TextBox server = new() { Text = "camera.example.net" }, port = new() { Text = "22" };
        Field one = new("_Server", server), two = new("_Port", port, "A number.");
        var pair = new FieldPair(one, two, 420, 2);
        var next = new TextBlock { Text = "What comes next" };
        var page = new Stack(pair, next);
        using var window = new Fixture(page);
        double End(FrameworkElement part) => Top(part, pair) + part.ActualHeight;
        void Beside(string when)
        {
            Check(Near(Top(server, pair), Top(port, pair)) && Left(two, pair) > Left(one, pair) + one.ActualWidth, $"{when} both inputs should be on one line.");
            Check(Math.Abs(one.ActualWidth - 2 * two.ActualWidth) < 2 && Near(Left(two, pair) + two.ActualWidth, pair.ActualWidth), $"{when} the first should be twice as wide as the second, and both should fill the line.");
        }
        void Below(string when)
        {
            Check(Near(Left(one, pair), Left(two, pair)) && Top(two, pair) > End(one), $"{when} the second should stand below the first.");
            Check(Near(one.ActualWidth, pair.ActualWidth) && Near(two.ActualWidth, pair.ActualWidth), $"{when} each should have the whole line.");
            Check(Top(next, pair) >= End(two), $"{when} the second covers what comes next.");
        }
        Beside("With room");
        double line = Top(port, pair), after = Top(next, pair);
        two.Error = "This port belongs to another program on this computer. Choose another number, or end that program first.";
        window.Render();
        Beside("With an error");
        Check(Near(Top(server, pair), line) && Near(Top(port, pair), line) && Top(next, pair) > after, "An error below one field should move neither of them, only what comes next.");
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(server.IsKeyboardFocused, "The keyboard should come to the first field first.");
        window.Press(Key.Tab);
        Check(port.IsKeyboardFocused, "The keyboard should go on to the second field.");
        port.CaretIndex = 1;
        window.Window.Width = 380;
        window.Render();
        Below("In a narrow window");
        Check(port.IsKeyboardFocused && port.CaretIndex == 1 && port.Text == "22" && two.Error.Length > 0, "The field lost the keyboard, its text or its error when the room went.");
        window.Window.Width = 760;
        window.Render();
        Beside("With the room back");
        page.LayoutTransform = new System.Windows.Media.ScaleTransform(2.25, 2.25);
        window.Render();
        Below("With large text");
        page.LayoutTransform = null;
        two.Visibility = Visibility.Collapsed;
        window.Render();
        Check(Near(one.ActualWidth, pair.ActualWidth) && Near(End(one), pair.ActualHeight), "A field that is alone should have the whole line.");
        two.Visibility = Visibility.Visible;
        // Around the limit Windows rounds the width between measuring and placing.
        for (double width = 418; width <= 422; width += .3)
        {
            pair.Width = width;
            window.Render();
            Check(Near(Math.Max(End(one), End(two)), pair.ActualHeight), $"At a width of {width:0.0} the fields end at {Math.Max(End(one), End(two)):0.0} and their place at {pair.ActualHeight:0.0}.");
        }
    }

    /// <summary>A permission says what it changes, before and after it is given. Not giving it is safe, and it looks like that.</summary>
    private static void Permissions()
    {
        const string name = "Allow copying to this folder", off = "Nothing is copied.", on = "The files are copied when you press the button for it. The copy stays there until you remove it.";
        var allow = new CheckBox { Content = name };
        var count = new Button { Content = "Only count the files" };
        count.Click += (_, _) => allow.IsChecked = false;
        var panel = new ConsentPanel(allow, off, on, count);
        using var window = new Fixture(new Stack(panel));
        TextBlock? Shown(string words) => Parts<TextBlock>(panel).FirstOrDefault(text => text.IsVisible && text.Text == words);
        void Is(bool given, string how)
        {
            Check(allow.IsChecked == given, $"{how} the permission should be {(given ? "given" : "not given")}.");
            Check(Shown(given ? on : off) is not null && Shown(given ? off : on) is null, $"{how} the words should say what is true now.");
            Equal(given ? on : off, AutomationProperties.GetHelpText(allow), $"{how} a screen reader reads other words beside the box.");
            foreach (string result in (string[])["positive", "warning", "negative", "info"])
                Check(panel.Background != Colour(result + "-soft") && panel.BorderBrush != Colour(result + "-line"), $"{how} the panel has the colour of a result ({result}).");
            Check(panel.Background == Colour(given ? "accent-soft" : "raised") && panel.BorderBrush == Colour(given ? "accent" : "border"), $"{how} the panel should look like a choice that is {(given ? "on" : "off")}.");
        }
        void Said(string words, string how) => Equal(words, string.Join('|', window.Heard()), $"{how} the effect should be read once.");
        Is(false, "At first");
        Said("", "Before anybody pressed,");
        double left = Left(allow, panel);
        window.Click(allow);
        Is(true, "After a press");
        Said(on, "After a press");
        Check(Near(Left(allow, panel), left), "The box moved when it was ticked.");
        window.Press(Key.Space);
        Is(false, "After the space bar");
        Said(off, "After the space bar");
        window.Toggle(name);
        Is(true, "After a screen reader");
        window.Heard();
        window.Click(count);
        Is(false, "After the other way");
        Said(off, "After the other way");
        (allow.IsThreeState, allow.IsChecked) = (true, null);
        window.Render();
        Check(Shown(off) is not null && panel.Background == Colour("raised"), "A box that is neither ticked nor empty gives no permission.");
        allow.IsChecked = true;
        window.Window.Width = 340;
        window.Render();
        var said = Shown(on)!;
        Check(said.ActualHeight > 30 && Left(said, panel) + said.ActualWidth <= panel.ActualWidth && Top(count, panel) >= Top(said, panel) + said.ActualHeight
            && Top(count, panel) + count.ActualHeight <= panel.ActualHeight, "In a narrow window the words should go on in the next line, and the button should stay below them.");
    }

    /// <summary>A part that is made after a change of language has the names of that language, also inside the parts of Windows.</summary>
    private static void NamesInLanguages()
    {
        string before = Lang.Current;
        try
        {
            foreach (var (language, up, later) in new[] { ("en", "Scroll up", "Later"), ("ro", "Derulează în sus", "Mai târziu"), ("en", "Scroll up", "Later") })
            {
                Lang.Use(language);
                var calendar = new System.Windows.Controls.Calendar();
                calendar.SetResourceReference(FrameworkElement.StyleProperty, "JsyDropCalendar");
                using var window = new Fixture(new StackPanel { Children = { new ScrollViewer { Height = 90, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = new Border { Height = 400 } }, calendar } });
                string[] names = [.. Parts<ButtonBase>(window.Window).Select(button => UIElementAutomationPeer.CreatePeerForElement(button)?.GetName() ?? "")];
                Check(names.Contains(up) && names.Contains(later), $"In {language} the names are {string.Join(", ", names.Distinct())}.");
            }
        }
        finally { Lang.Use(before); }
    }
}
