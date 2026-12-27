using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Logs, fingerprints, validity, trust, secret values, amounts and the permission of Windows.</summary>
internal static partial class LiveChecks
{
    private static bool Reads(DependencyObject root, string words) => Parts<TextBlock>(root).Any(text => text.IsVisible && new TextRange(text.ContentStart, text.ContentEnd).Text == words);

    private static void LogFollows()
    {
        var log = new LogView { Height = 300 };
        using var window = new Fixture(new StackPanel { Children = { log } });
        for (int i = 0; i < 200; i++) log.AddLine("Line " + i, i % 50 == 0 ? LogKind.Error : i % 50 == 1 ? LogKind.Warning : LogKind.Usual);
        window.Wait(TimeSpan.FromMilliseconds(300));
        window.Render();
        var list = Parts<ListBox>(log).Single();
        var scroll = Parts<ScrollViewer>(list).First();
        bool AtEnd() => scroll.VerticalOffset + scroll.ViewportHeight >= scroll.ExtentHeight - 1;
        Equal(200, log.Lines.Count, "Lines are missing.");
        Check(AtEnd() && Reads(list, "Line 199"), "The last line is not in view.");
        Check(Reads(log, "200 lines · 8 problems"), "The number of lines and problems is not shown.");
        scroll.ScrollToVerticalOffset(20);
        window.Render();
        log.AddLine("More");
        window.Wait(TimeSpan.FromMilliseconds(300));
        Check(Near(20, scroll.VerticalOffset), "The log moved although the person was reading.");
        window.Invoke("Go to the end");
        window.Render();
        Check(AtEnd() && Reads(list, "More"), "The button does not lead to the end.");

        log.OnlyProblems = true;
        window.Render();
        Equal(8, list.Items.Count, "Only the problems should show.");
        Check(Parts<Symbol>(list).Any(sign => sign.IsVisible && sign.Glyph == "error") && Parts<Symbol>(list).Any(sign => sign.IsVisible && sign.Glyph == "warning"), "A problem has no sign.");
        log.OnlyProblems = false;
        log.Sought = "line 5";
        window.Render();
        Check(Reads(log, "11 lines found"), "The search counts wrongly.");
        Parts<SearchField>(log).Single().Focus();
        window.Press(Key.Enter);
        window.Render();
        Check(Reads(log, "1 of 11") && ((LogLine)list.SelectedItem).Text == "Line 5", "Enter should lead to the first line that fits.");
        window.Press(Key.F3);
        window.Press(Key.F3, with: ModifierKeys.Shift);
        window.Press(Key.F3, with: ModifierKeys.Shift);
        window.Render();
        Check(((LogLine)list.SelectedItem).Text == "Line 59", "The search should go on at the other end.");
        log.Sought = "nowhere";
        window.Render();
        Check(Reads(log, "Nothing found"), "A search without a result says nothing.");
        InEveryTheme(window, mode => Check(Reads(log, "Nothing found"), $"The log is wrong in {mode}."));
    }

    private static void LogSpeed()
    {
        var log = new LogView { Height = 300, LineLimit = 100000 };
        using var window = new Fixture(new StackPanel { Children = { log } });
        var watch = Stopwatch.StartNew();
        Task.Run(() => { for (int i = 1; i <= 100000; i++) log.AddLine($"{i:000000} /data/projects/drawing.svg", i % 100 == 0 ? LogKind.Error : LogKind.Usual); }).Wait();
        while (log.Lines.Count < 100000 && watch.Elapsed < TimeSpan.FromSeconds(10)) window.Wait(TimeSpan.FromMilliseconds(20));
        window.Render();
        Check(log.Lines.Count == 100000 && watch.Elapsed < TimeSpan.FromSeconds(2), $"100,000 lines took {watch.ElapsedMilliseconds} ms, and {log.Lines.Count} arrived.");
        Check(Parts<ListBoxItem>(log).Count() < 100, "The log makes rows that nobody sees.");
        watch.Restart();
        log.Sought = "99999 ";
        window.Render();
        Check(Reads(log, "1 line found") && watch.Elapsed < TimeSpan.FromMilliseconds(500), $"The search took {watch.ElapsedMilliseconds} ms.");
        for (int i = 0; i < 20000; i++) log.AddLine("More");
        window.Wait(TimeSpan.FromMilliseconds(500));
        Equal(100000, log.Lines.Count, "The oldest lines should go.");
        Equal("More", log.Lines[^1].Text, "The newest line is missing.");
        log.Clear();
        window.Render();
        Check(log.Lines.Count == 0 && Reads(log, "0 lines"), "The log is not empty.");
    }

    private static void OutputLimit()
    {
        var output = new OutputText { Height = 200, LineLimit = 100 };
        using var window = new Fixture(new StackPanel { Children = { output } });
        for (int i = 0; i < 1000; i++) output.AddLine("Line " + i);
        window.Render();
        string[] lines = output.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Check(lines.Length is >= 100 and <= 110 && lines[^1] == "Line 999" && lines[0] == "Line " + (1000 - lines.Length), $"The output kept {lines.Length} lines from \"{lines[0]}\" to \"{lines[^1]}\".");
        // So many at once never reach the text. Lines that come a few at a time do, and the oldest of the text itself have to go.
        for (int i = 1000; i < 1300; i++)
        {
            output.AddLine("Line " + i);
            if (i % 30 == 29) window.Render();
        }
        window.Render();
        lines = output.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Check(lines.Length is >= 100 and <= 110 && lines[^1] == "Line 1299" && lines[0] == "Line " + (1300 - lines.Length), $"The output kept {lines.Length} lines from \"{lines[0]}\" to \"{lines[^1]}\", and they came a few at a time.");
        output.Select(0, 4);
        for (int i = 0; i < 50; i++) output.AddLine("More " + i);
        window.Render();
        Check(output.SelectedText == "Line", "Old lines went away from under a selection.");
    }

    private static void OutputFlood()
    {
        const int Lines = 5000;
        var output = new OutputText { Height = 200 };
        using var window = new Fixture(new StackPanel { Children = { output } });
        bool AtEnd() => output.VerticalOffset + output.ViewportHeight >= output.ExtentHeight - 1;
        int parts = 0;
        output.TextChanged += (_, _) => parts++;
        void Flood()
        {
            parts = 0;
            for (int i = 0; i < Lines; i++) output.AddLine("Line " + i);
            window.Render();
        }
        // On a busy computer every picture takes long. Smaller parts would only make more of them.
        void Slow(object? sender, EventArgs e) => Thread.Sleep(60);
        System.Windows.Media.CompositionTarget.Rendering += Slow;
        try { Flood(); }
        finally { System.Windows.Media.CompositionTarget.Rendering -= Slow; }
        Check(output.LineCount > Lines, "Lines are missing.");
        Check(parts < 60, $"{Lines} lines came in {parts} parts, because the pictures took long.");
        Check(AtEnd(), "After many lines the last one is not in view.");
        output.Clear();
        window.Render();
        // The person goes back while the lines still come.
        double? place = null;
        output.TextChanged += (_, _) =>
        {
            if (parts == 4) output.Dispatcher.BeginInvoke(() =>
            {
                output.PageUp();
                output.PageUp();
                output.UpdateLayout();
                place = output.VerticalOffset;
            }, System.Windows.Threading.DispatcherPriority.Input);
        };
        Flood();
        Check(place > 0 && !AtEnd(), "The person could not go back while lines came.");
        Equal(place!.Value, output.VerticalOffset, "The output took the person back to the end.");
    }

    private static void SecretFact()
    {
        var fact = new Fact("Password", "correct horse") { IsSecret = true, CanCopy = true, ShowFor = TimeSpan.FromSeconds(1) };
        var host = new StackPanel { Children = { fact } };
        using var window = new Fixture(host);
        Check(!fact.IsShown && !Reads(fact, "correct horse") && window.Find("correct horse") is null && window.Find("Hidden") is not null, "The value can be read before anybody asked.");
        window.Invoke("Copy Password");
        window.Render();
        Check(Clipboard.GetText() == "correct horse" && !fact.IsShown, "A copy should work without showing the value.");
        Check(Clipboard.GetDataObject()!.GetDataPresent("CanIncludeInClipboardHistory"), "The copy goes into the clipboard history.");
        window.Invoke("Show Password");
        window.Render();
        Check(fact.IsShown && Reads(fact, "correct horse"), "The value does not show.");
        window.Wait(TimeSpan.FromMilliseconds(1300));
        Check(!fact.IsShown && !Reads(fact, "correct horse"), "The value should hide again by itself.");
        window.Invoke("Show Password");
        host.Visibility = Visibility.Collapsed;
        window.Render();
        host.Visibility = Visibility.Visible;
        window.Render();
        Check(!fact.IsShown, "The value should hide when it goes out of sight.");
        // The person has just typed the password for it.
        fact.Show();
        window.Render();
        Check(fact.IsShown && Reads(fact, "correct horse"), "The value should show at once after the password.");
        window.Wait(TimeSpan.FromMilliseconds(1300));
        Check(!fact.IsShown, "It should hide by itself then too.");
        var later = new Fact("Passphrase", "battery staple") { IsSecret = true, ShowFor = TimeSpan.FromSeconds(1) };
        later.Show();
        Check(!later.IsShown, "Without a window nothing keeps the value out of screen pictures, so it has to wait.");
        host.Children.Add(later);
        window.Render();
        Check(later.IsShown && Reads(later, "battery staple"), "The value should show as soon as it is in the window.");
        later.Hide();
        host.Visibility = Visibility.Collapsed;
        window.Render();
        host.Visibility = Visibility.Visible;
        window.Render();
        Check(!later.IsShown, "One wish should show the value only once.");
        fact.IsSecret = false;
        window.Render();
        Check(Reads(fact, "correct horse"), "A usual value should show.");
        Clipboard.Clear();
    }

    private static void StepAmount()
    {
        const double gigabyte = 1024d * 1024 * 1024;
        var step = new ProgressStep("Copy the disk", StepState.Running);
        using var window = new Fixture(new StackPanel { Children = { step } });
        window.Heard();
        Task.Run(() => { for (int i = 0; i <= 268; i++) step.Report(i * gigabyte / 10, 42.1 * gigabyte); }).Wait();
        window.Render();
        Check(step.Percent == 63 && Reads(step, "26.8 of 42.1\u00a0GB"), "The step does not show the amount.");
        Equal(0, window.Heard().Length, "A running step announced its amount.");
        step.Report(3, 40, "files");
        window.Render();
        Check(Reads(step, "3 of 40 files"), "The amount has the wrong unit.");
        step.State = StepState.Complete;
        window.Render();
        Check(!Reads(step, "3 of 40 files"), "The amount should go away with the end of the step.");
        Throws<ArgumentOutOfRangeException>(() => step.Report(-1, 5), "A negative amount was accepted.");
    }

    /// <summary>Marks show where two almost equal ones differ. When nothing fits, all of it would be marked.</summary>
    private static void NothingInCommon()
    {
        string one = string.Concat(Enumerable.Repeat("a1", 32)), other = string.Concat(Enumerable.Repeat("b2", 32)), near = one[..60] + "ffff";
        var pair = new FingerprintComparison("Trusted", one, "Shown now", other);
        var print = new Fingerprint("Server key", one);
        using var window = new Fixture(new StackPanel { Children = { pair, print } });
        int Marks(FrameworkElement part) => Parts<TextBlock>(part).Where(text => text.IsVisible).SelectMany(text => text.Inlines.OfType<Run>()).Count(run => run.TextDecorations?.Count > 0);
        print.Expected = other;
        window.Render();
        foreach (FrameworkElement part in (FrameworkElement[])[pair, print])
            Check(Reads(part, "Completely different") && Marks(part) == 0, $"{part.GetType().Name} marks {Marks(part)} groups where nothing fits.");
        Equal(FingerprintMatch.Different, pair.Match, "The result is another one.");
        (pair.Second, print.Expected) = (near, near);
        window.Render();
        foreach (FrameworkElement part in (FrameworkElement[])[pair, print])
            Check(Reads(part, "Different in 1 of 16 groups. The first is group 16.") && Marks(part) == 2, $"{part.GetType().Name} should mark the one group that differs.");
        // A beginning can still become another one, so its groups are marked.
        print.Expected = other[..8];
        window.Render();
        Check(Reads(print, "Different in 2 of 16 groups. The first is group 1."), "A beginning should say which groups differ.");
    }

    private static void Fingerprints()
    {
        const string one = "SHA256:Qm3fT7xKp2LwZr9vBn4sYd6HgJc8RtUa1EoXi5MkWq0", two = "SHA256:Qm3fT7xKp2LwZr9vVe7sYd6HgJc8RtUa1Eo2i5Mktz4";
        var print = new Fingerprint("Server key", one);
        using var window = new Fixture(new StackPanel { Children = { print } }, 400);
        Check(Reads(print, "SHA-256" + Environment.NewLine + "Qm3f T7xK p2Lw Zr9v Bn4s Yd6H gJc8 RtUa 1EoX i5Mk Wq0"), "The groups are wrong.");
        print.IsShort = true;
        window.Render();
        Check(Reads(print, "SHA256:Qm3f…kWq0"), "The short form is wrong.");
        window.Invoke("Compare · Server key");
        window.Render();
        Check(print.IsComparing && !print.IsShort && Keyboard.FocusedElement is TextBox, "The field for the comparison is not ready.");
        print.Expected = "256 " + one + " person@example.com (ED25519)";
        window.Render();
        Check(print.Match == FingerprintMatch.Same && Reads(print, "The same"), "A line of ssh-keygen should fit.");
        print.Expected = one[..20];
        Equal(FingerprintMatch.Incomplete, print.Match, "A beginning proves nothing.");
        print.Expected = "MD5:" + string.Join(':', Enumerable.Repeat("a1", 16));
        Equal(FingerprintMatch.OtherKind, print.Match, "Another kind can't be compared.");
        print.Expected = two;
        window.Render();
        Check(Reads(print, "Different in 3 of 11 groups. The first is group 5."), "The difference is not said.");
        Equal(6, Parts<TextBlock>(print).Where(text => text.IsVisible).SelectMany(text => text.Inlines.OfType<Run>()).Count(run => run.TextDecorations?.Count > 0), "Both should have three marked groups.");
        Equal(FingerprintMatch.Same, new FingerprintComparison("One", string.Join(':', Enumerable.Repeat("AB", 32)), "Two", string.Concat(Enumerable.Repeat("ab", 32))).Match, "Colons and small letters make no difference.");
        InEveryTheme(window, mode => Check(Parts<TextBlock>(print).SelectMany(text => text.Inlines.OfType<Run>()).Where(run => run.TextDecorations?.Count > 0).All(run => run.Foreground == Colour("negative")), $"The marks ignore {mode}."));
    }

    private static void FingerprintToCompare()
    {
        const string one = "SHA256:Qm3fT7xKp2LwZr9vBn4sYd6HgJc8RtUa1EoXi5MkWq0", two = "SHA256:Qm3fT7xKp2LwZr9vVe7sYd6HgJc8RtUa1Eo2i5Mktz4";
        var fact = new Fact("Serial number", "4F 1A") { CanCopy = true };
        var print = new Fingerprint("Shown by the document", one) { ExpectedKind = "Found by _you", MustCompare = true };
        var pair = new FingerprintComparison("Before", one, "Now", two);
        using var window = new Fixture(new Stack(fact, print, pair), 1100);
        window.Render();
        Equal(0, Parts<Button>(print).Count(button => button.IsVisible), "A number that is compared by eye should have no button, above all none that copies it into the field.");
        Check(print.IsComparing && !print.IsKeyboardFocusWithin && window.Find("Found by you", System.Windows.Automation.ControlType.Edit) is not null, "The field should be open under its own name, without taking the keyboard.");
        (print.IsShort, print.IsComparing) = (true, false);
        Check(print.IsComparing && !print.IsShort, "The comparison should stay.");
        print.Expected = two;
        window.Render();
        Check(Reads(print, "Different in 3 of 11 groups. The first is group 5.") && Parts<TextBlock>(print).Count(text => text.IsVisible && text.Text == "Found by you") >= 1, "The other one should stand there with its own name.");
        Equal(0, Parts<Button>(print).Count(button => button.IsVisible), "The other number should bring no button either.");
        Equal("760|760|760", string.Join('|', new FrameworkElement[] { fact, print, pair }.Select(part => part.ActualWidth)), "All of them should end at the same line.");
        print.MustCompare = false;
        window.Render();
        Equal(3, Parts<Button>(Parts<StackPanel>(print).First()).Count(button => button.IsVisible), "Without the task its buttons should come back.");
    }

    private static void Validities()
    {
        DateTime now = DateTime.Now;
        var soon = new Validity(now.AddDays(-353), now.AddDays(12));
        var ends = new Validity(now.AddDays(-1), now.AddSeconds(1.5)) { IsSmall = true };
        int changes = 0;
        ends.StateChanged += () => changes++;
        using var window = new Fixture(new StackPanel { Children = { soon, ends } });
        Check(soon.State == ValidityState.Soon && Reads(soon, "12 days left"), "The time left is wrong.");
        Check(Parts<ProgressBar>(soon).Single() is { IsVisible: true, Value: > .96 and < .98 }, "The bar is wrong.");
        window.Wait(TimeSpan.FromSeconds(2.5));
        Check(ends.State == ValidityState.Expired && changes == 1, "The end passed without a change.");
        (ends.From, ends.Until) = (now.AddDays(-1), now.AddDays(90));
        window.Render();
        Check(ends.State == ValidityState.Valid && Parts<Symbol>(ends).Single() is { Glyph: "calendar" } sign && sign.Foreground == Colour("text-muted"), "Time that is left should be a fact without a judgement.");
        Equal(ValidityState.NotYet, Validity.Of(now.AddDays(1), now.AddDays(9)), "It is not valid yet.");
        Equal(ValidityState.Unknown, Validity.Of(null, null), "Without dates nothing is known.");
        Equal(ValidityState.Valid, Validity.Of(now.AddDays(-1), DateTime.MaxValue), "It has no end.");
        try
        {
            // A sample from another year reads the same on every day.
            Validity.Today = new DateTime(2027, 3, 1, 12, 0, 0);
            (ends.From, ends.Until) = (new DateTime(2026, 3, 6), new DateTime(2027, 3, 6, 12, 0, 0));
            window.Render();
            Check(ends.State == ValidityState.Soon && Reads(ends, "5 days left") && soon.State == ValidityState.Expired, "The date of the samples does not count.");
            Validity.Today = new DateTime(2027, 3, 9, 12, 0, 0);
            window.Render();
            Check(Reads(ends, "Expired 3 days ago"), "Another date of the samples does not show at once.");
        }
        finally { Validity.Today = null; }
        window.Render();
        Check(soon.State == ValidityState.Soon, "The clock of the PC does not count again.");
    }

    private static void TrustChains()
    {
        DateTime now = DateTime.Now;
        string opened = "";
        TrustLink Link(string title, int until) => new(title, now.AddDays(-100), now.AddDays(until)) { Open = () => opened = title };
        var chain = new TrustChain(Link("Root", 900), Link("Issuer", 90), Link("Own", 60)) { TrustedBy = "Windows" };
        using var window = new Fixture(new StackPanel { Children = { chain } }, 400);
        Check(chain.Broken is null && Reads(chain, "Trusted by Windows"), "A whole chain should be in order.");
        Parts<LineButton>(chain).Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Equal("Own", opened, "A press should open the details.");
        chain.SetLinks([Link("Root", 900), Link("Issuer", -3), Link("Own", 60)]);
        window.Render();
        Check(chain.Broken?.Title == "Issuer" && Reads(chain, "It has expired. What stands below it can't be trusted either."), "The broken link is not named.");
        Equal(1, Parts<Symbol>(chain).Count(sign => sign.IsVisible && sign.Glyph == "error"), "Only the first broken link should be marked.");
        Equal("certificate", string.Join('|', Parts<Symbol>(chain).Where(sign => sign.IsVisible && sign.Foreground == Colour("positive")).Select(sign => sign.Glyph)),
            "Nothing but the root is good in this chain, neither the time that is left nor who trusts it.");
    }

    private static void SupportFiles()
    {
        var file = new SupportFile("Example", "1.0.0");
        file.Add("settings.txt", () => $"server = db.example.org\nuser = {Environment.UserName}\npassword = correct horse");
        file.LeaveOut("server", "db.example.org");
        file.LeaveOut("password", "correct horse");
        using var window = new Fixture(new ScrollViewer { Content = file });
        for (int i = 0; i < 50 && file.Save.Off is not null; i++) window.Wait(TimeSpan.FromMilliseconds(100));
        window.Wait(TimeSpan.FromMilliseconds(300));
        string shown = string.Join('\n', Parts<LogView>(file).Single().Lines.Select(line => line.Text));
        Check(shown.Contains("server = [server 1]") && shown.Contains("password = [password 1]") && shown.Contains("Example: 1.0.0"), "The preview is wrong: " + shown);
        Check(!shown.Contains("correct horse") && !shown.Contains("user = " + Environment.UserName), "Something private is in the file.");
        var part = Parts<CheckBox>(file).First(tick => tick.IsVisible);
        Check(file.Save.Off is null && part.IsChecked == true, "The file should be ready with every part.");
        // As a screen reader does it, without a click.
        window.Toggle("settings.txt");
        window.Until(() => file.Save.Off is null && !Parts<LogView>(file).Single().Lines.Any(line => line.Text.Contains("server = ")), "A part that a screen reader leaves out is still in the file.");
    }

    private static void AdministratorAsks()
    {
        var answers = new Queue<TaskCompletionSource<bool>>([new(), new()]);
        var waits = answers.ToArray();
        var step = AdministratorStep.Ask("Trust the certificate", () => answers.Dequeue().Task);
        step.DoneWords = "Windows trusts it now.";
        using var window = new Fixture(new StackPanel { Children = { step } });
        window.Before.Focus();
        window.Press(Key.Tab);
        window.Press(Key.Enter);
        window.Render();
        Check(step.State == AdministratorState.Asking && Reads(step, "Waiting for your answer to Windows. The question may be behind this window."), "The step does not say that it waits.");
        waits[0].SetResult(false);
        window.Render();
        Check(step.State == AdministratorState.Declined && Parts<Notice>(step).First() is { IsVisible: true, Outcome: Outcome.Cancelled, Message: "You did not give permission. Nothing was changed." }, "No should be a calm result.");
        Check(Parts<BusyButton>(step).First() is { IsKeyboardFocused: true, IsBusy: false }, "The keyboard should stay on the button that tries again.");
        window.Press(Key.Enter);
        waits[1].SetResult(true);
        window.Render();
        Check(step.State == AdministratorState.Done && Parts<Notice>(step).First() is { IsVisible: true, Outcome: Outcome.Verified, Message: "Windows trusts it now." }, "The result is missing.");

        var wrong = AdministratorStep.Run("Start", new AdministratorProgram(Environment.ProcessPath!, new string('0', 64)), () => []);
        using var second = new Fixture(new StackPanel { Children = { wrong } });
        second.Invoke("Start");
        for (int i = 0; i < 50 && wrong.State != AdministratorState.Failed; i++) second.Wait(TimeSpan.FromMilliseconds(100));
        Check(wrong.State == AdministratorState.Failed && Parts<Notice>(wrong).First().Message.Contains("not the file that belongs"), "A changed program should never start.");
    }
}
