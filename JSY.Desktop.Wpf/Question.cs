using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A question that cannot wait until someone opens the application, because another program waits for the answer: "Git wants to use the key GitHub".
/// A small window comes to the front, also while the main window is closed. Several questions come one after the other.
/// The person may be typing in another program. That program keeps the keyboard and the question flashes in the taskbar, and nothing that is typed or clicked
/// before a short pause counts as an answer. Inside the application use <see cref="AppShell.Ask"/>.
/// </summary>
/// <example><code>
/// int answer = await new Question("Git wants to use the key GitHub", "The keys are locked.", "Deny", "Allow once")
/// {
///     Secret = () => new SecretField("_Password"),
///     Check = async (answer, secret, stop) => await vault.Open(secret, stop) ? null : ""
/// }.Ask();
/// </code></example>
/// <param name="Title">Who wants what, in one short sentence.</param>
/// <param name="Answers">One to three, from left to right. The usual one comes last.</param>
public sealed record Question(string Title, string Message, params string[] Answers)
{
    private static readonly List<QuestionWindow> Waiting = [];
    // A program can ask again as often as it likes, so wrong answers of one window count in the next.
    private static readonly Tries Wrong = new();

    /// <summary>The symbol beside the title.</summary>
    public string Glyph { get; init; } = "help";

    /// <summary>The place of the safe answer, usually the refusal. It counts when the time is over or the window is closed, and it has the keyboard at first.</summary>
    public int Safe { get; init; }

    /// <summary>How long the question stays once it shows.</summary>
    public TimeSpan Within { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Your own words for the line about the time, made from the time that is left. Say what happens then: <c>left => $"This window closes in {left}, and Git stops."</c>
    /// Without them the line says which answer counts.
    /// </summary>
    public Func<string, string>? TimeWords { get; init; }

    /// <summary>What helps to decide, for example a <see cref="Fact"/> with the program that asks. Make a new one for each question.</summary>
    public Func<UIElement>? Part { get; init; }

    /// <summary>
    /// A password or another secret that every answer but the safe one needs. It has the keyboard at first, Enter in it presses the main answer and Escape the safe one.
    /// Make a new field for each question. It is emptied when the window closes. While its <see cref="SecretField.Keys"/> are open, nothing is asked.
    /// </summary>
    public Func<SecretField>? Secret { get; init; }

    /// <summary>
    /// Looks whether the secret is right for this answer, which is its place in <see cref="Answers"/>. Null when it is. Otherwise what is wrong, or "" for "This password is wrong."
    /// The window then stays open, and the third wrong secret in a row brings a pause as in <see cref="SecretField.Wrong"/>. An error of the check does not count as wrong.
    /// An empty field never gets here. The token ends when the question goes away, so open nothing after that.
    /// </summary>
    public Func<int, Secret, CancellationToken, Task<string?>>? Check { get; init; }

    /// <summary>The main answer trusts somebody, so Enter in the secret does not press it. See <see cref="Command.IsDeliberate"/>.</summary>
    public bool IsDeliberate { get; init; }

    /// <summary>Ask, from any thread.</summary>
    /// <param name="stop">The program that waited is gone. The question goes too, with the safe answer.</param>
    /// <returns>The place of the answer in <see cref="Answers"/>.</returns>
    public Task<int> Ask(CancellationToken stop = default)
    {
        if (Answers.Length is < 1 or > 3) throw new ArgumentException("A question has one to three answers.");
        if (Safe < 0 || Safe >= Answers.Length) throw new ArgumentException("The safe answer is not among the answers.");
        if (Secret is null != Check is null) throw new ArgumentException("A secret needs a check, and a check needs a secret.");
        var app = Application.Current ?? throw new InvalidOperationException("A question needs a running application.");
        return app.Dispatcher.CheckAccess() ? Queue(stop) : app.Dispatcher.InvokeAsync(() => Queue(stop)).Task.Unwrap();
    }

    private Task<int> Queue(CancellationToken stop)
    {
        var window = new QuestionWindow(this, Wrong);
        Waiting.Add(window);
        window.Closed += (_, _) =>
        {
            Waiting.Remove(window);
            Next(window.HadKeyboard);
        };
        if (stop.CanBeCanceled) stop.Register(() => window.Dispatcher.BeginInvoke(window.GiveUp));
        Next(false);
        return window.Answer;
    }

    /// <param name="goesOn">The person has just answered another question, so the keyboard was here already.</param>
    private static void Next(bool goesOn)
    {
        for (int i = 0; i < Waiting.Count; i++) Waiting[i].Behind = Waiting.Count - 1 - i;
        if (Waiting.Count > 0 && !Waiting[0].IsVisible) Waiting[0].Appear(goesOn || Native.HasKeyboard);
    }
}

/// <summary>The window of a <see cref="Question"/>.</summary>
internal sealed class QuestionWindow : SmallWindow
{
    /// <summary>So long nothing may be typed or clicked before the first key or press counts, in milliseconds.</summary>
    private const int Pause = 600;

    private readonly Question question;
    private readonly TaskCompletionSource<int> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource gone = new();
    private readonly TextBlock time = Words.Small(""), more = Words.Small("");
    private readonly BusyButton[] buttons;
    private readonly SecretField? secret;
    private readonly DispatcherTimer clock = Clocks.New(TimeSpan.FromMilliseconds(250));
    private long shown, lastKey, lastPress;
    private bool checking, ended, entered;

    /// <param name="wrong">The count of wrong secrets that all questions have together.</param>
    public QuestionWindow(Question question, Tries wrong)
    {
        this.question = question;
        Title = AppStart.Current?.Options.Name ?? Application.Current.MainWindow?.Title ?? question.Title;
        Icon = Application.Current.MainWindow?.Icon;
        (Topmost, Width) = (true, 460 * Theme.TextZoom);
        secret = question.Secret?.Invoke();
        secret?.Share(wrong);
        var title = Words.Heading(question.Title);
        var symbol = new Symbol(question.Glyph, 28);
        symbol.SetResourceReference(Control.ForegroundProperty, "accent");
        buttons = [.. question.Answers.Select(Make)];
        more.Visibility = Visibility.Collapsed;
        var row = new Cluster(buttons) { HorizontalAlignment = HorizontalAlignment.Right };
        UIElement?[] words = [new Leading(symbol, new Ends(title, new Slot()), 40), question.Message.Length > 0 ? Words.Body(question.Message) : null, question.Part?.Invoke(), secret];
        Fill(new Thickness(20, 14, 20, 18), [.. words.OfType<UIElement>()], [time, more, row]);
        AutomationProperties.SetHelpText(this, question.Message);
        clock.Tick += (_, _) => Count();
        Loaded += (_, _) => Begin();
        Activated += (_, _) =>
        {
            // Windows can hand over the keyboard later too, for example when the other program ends while someone types in it.
            lastKey = Environment.TickCount64;
            if (IsLoaded) Enter();
        };
        // A key that was held before would press a button again and again.
        PreviewKeyDown += (_, e) => e.Handled = IsEarly(ref lastKey) || e is { IsRepeat: true, Key: Key.Enter or Key.Space or Key.Escape };
        PreviewTextInput += (_, e) => e.Handled = IsEarly(ref lastKey);
        PreviewMouseDown += (_, e) =>
        {
            e.Handled = IsEarly(ref lastPress);
            // Who points at the question has seen it and can type at once.
            if (!e.Handled) lastKey = 0;
        };
    }

    public Task<int> Answer => answer.Task;

    /// <summary>The person answered here with the keyboard in this window.</summary>
    public bool HadKeyboard { get; private set; }

    /// <summary>How many questions wait behind this one.</summary>
    public int Behind
    {
        set
        {
            more.Text = value > 0 ? Lang.Count("question.more", value) : "";
            more.Visibility = value > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>Show the window above all others.</summary>
    /// <param name="keyboard">The keyboard is in this program already. It is never taken away from another one.</param>
    public void Appear(bool keyboard)
    {
        ShowActivated = keyboard;
        Show();
    }

    /// <summary>
    /// A key or a press that was meant for another program must not answer. Somebody who types goes on while the window appears,
    /// so each of them begins the pause again. Only after it the person has seen the question.
    /// </summary>
    private static bool IsEarly(ref long last)
    {
        long now = Environment.TickCount64;
        if (now - last >= Pause) return false;
        last = now;
        return true;
    }

    /// <summary>The field is there and the answer needs it.</summary>
    private bool Asks => secret is { Visibility: Visibility.Visible };

    private BusyButton Make(string words, int place)
    {
        bool main = place == question.Answers.Length - 1 && place != question.Safe;
        // The button with the keyboard has Enter for itself, so the default only works from the field.
        var button = new BusyButton { Content = words.Replace("_", "__"), IsCancel = place == question.Safe, IsDefault = main && secret is not null && !question.IsDeliberate };
        if (main) button.SetResourceReference(StyleProperty, "Primary");
        button.Click += async (_, _) => await Press(place);
        return button;
    }

    private void Begin()
    {
        shown = lastKey = lastPress = Environment.TickCount64;
        clock.Start();
        Count();
        if (ShowActivated) Activate();
        if (IsActive)
        {
            Enter();
            return;
        }
        // The person works in another program. Any focus that is set here now, also only the one inside this window, would take the keyboard away from it.
        Native.Flash(new WindowInteropHelper(this).Handle);
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantAll, $"{question.Title} {question.Message}", "question");
    }

    /// <summary>The person is in this window for the first time, so the keyboard begins at the right place.</summary>
    private void Enter()
    {
        if (entered) return;
        entered = true;
        (Asks ? secret!.Input : buttons[question.Safe]).Focus();
    }

    private void Count()
    {
        // While the secret is checked the answer is already given.
        if (checking) return;
        var left = question.Within - TimeSpan.FromMilliseconds(Environment.TickCount64 - shown);
        if (left <= TimeSpan.Zero) GiveUp();
        else
        {
            string words = Lang.Duration(TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)));
            time.Text = question.TimeWords?.Invoke(words) ?? Lang.Say("question.time", question.Answers[question.Safe], words);
        }
    }

    private async Task Press(int place)
    {
        if (place != question.Safe && (checking || Asks && !await IsRight(place))) return;
        if (!ended) End(place);
    }

    /// <summary>The secret is there and the application accepts it. Otherwise the field says why, and the question stays.</summary>
    private async Task<bool> IsRight(int place)
    {
        var field = secret!;
        // Also a field that may stay empty elsewhere is no answer here.
        if (!field.Test(false) || field.IsEmpty)
        {
            if (field.Error.Length == 0) field.Error = Lang.Say("secret.empty");
            field.Go();
            return false;
        }
        checking = buttons[place].IsBusy = true;
        try
        {
            using var given = field.Read();
            string? wrong = await question.Check!(place, given, gone.Token);
            if (ended) return false;
            if (wrong is not null) field.Wrong(wrong);
            else ((IHoldsSecret)field).Accepted();
            return wrong is null;
        }
        catch (Exception) when (ended) { return false; }
        catch (Exception problem)
        {
            Mistake.Look(problem);
            field.Error = Lang.Say("form.notChecked", problem.Message);
            field.Go();
            return false;
        }
        finally { checking = buttons[place].IsBusy = false; }
    }

    /// <summary>Nobody answered, or nobody needs the answer any more.</summary>
    public void GiveUp() => End(question.Safe);

    private void End(int place)
    {
        if (ended) return;
        ended = true;
        answer.TrySetResult(place);
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        // The cross of the window is an answer too.
        if (!ended && IsEarly(ref lastPress)) e.Cancel = true;
        else HadKeyboard = IsActive;
    }

    protected override void OnClosed(EventArgs e)
    {
        ended = true;
        clock.Stop();
        secret?.Clear();
        gone.Cancel();
        answer.TrySetResult(question.Safe);
        base.OnClosed(e);
    }
}
