using System.ComponentModel;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Jsy.Desktop;

public enum AdministratorState
{
    /// <summary>The button waits for the person.</summary>
    Ready,
    /// <summary>Windows shows its question.</summary>
    Asking,
    /// <summary>The person agreed and the work runs.</summary>
    Working,
    Done,
    /// <summary>The person answered No. Nothing was changed.</summary>
    Declined,
    /// <summary>It could not begin, or it did not end well.</summary>
    Failed
}

/// <summary>
/// One thing that needs the permission of Windows: a button with a shield and the sentence that Windows will ask.
/// While Windows asks, it says that the question may be behind this window. An answer No is a calm result, and the same button tries again.
/// <see cref="Run"/> starts a program of the application with the rights of an administrator. <see cref="Ask"/> is for a question that Windows asks by itself.
/// </summary>
public sealed class AdministratorStep : Border
{
    private readonly Func<AdministratorStep, Task<(AdministratorState End, Action? Then)>> work;
    private readonly string words;
    private readonly BusyButton button = new();
    private readonly SymbolText label;
    private readonly TextBlock sentence = Words.Small("");
    private readonly Notice result = new() { Visibility = Visibility.Collapsed };
    private readonly Slot place = new();

    /// <param name="work">Says how it ended, and what the application does with that.</param>
    private AdministratorStep(string words, bool isMain, Func<AdministratorStep, Task<(AdministratorState End, Action? Then)>> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        (this.words, this.work, label) = (words, work, new SymbolText("shield", words));
        button.Content = label;
        if (isMain) button.SetResourceReference(StyleProperty, "Primary");
        button.Click += async (_, _) => await Go();
        AutomationProperties.SetName(button, words);
        AutomationProperties.SetLiveSetting(sentence, AutomationLiveSetting.Polite);
        Child = new Stack(result, place, button, sentence);
        AutomationProperties.SetName(this, words);
        Become(AdministratorState.Ready);
    }

    /// <summary>
    /// Work that a program of the application does with the rights of an administrator. Its progress shows here as a <see cref="Jsy.Desktop.Job"/>.
    /// The permission is for this one request. For several with one permission, or without a button, use <see cref="AdministratorProgram.Connect"/> yourself.
    /// </summary>
    /// <param name="words">What the button does, for example "Attach the disk".</param>
    /// <param name="request">What the program should do, in a form that both understand, for example JSON. It goes through the private connection, so it may contain a password. It is never in a log and is wiped afterwards.</param>
    /// <param name="done">Gets the answer of the program. It is wiped afterwards, so copy what you keep. An error in here is one of the application: the work itself is done, and the step says so.</param>
    /// <param name="jobs">The jobs of the window, usually Jobs of the <see cref="AppShell"/>. The window then asks before it closes.</param>
    public static AdministratorStep Run(string words, AdministratorProgram program, Func<byte[]> request, Action<byte[]>? done = null, JobList? jobs = null, bool isMain = true)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(request);
        return new AdministratorStep(words, isMain, async step =>
        {
            byte[] order = request(), answer = [];
            try
            {
                using var connection = await program.Connect(Window.GetWindow(step) is { } window ? new WindowInteropHelper(window).Handle : 0, order);
                var job = new Job(words, async (job, stop) => answer = await connection.Ask(order, job, stop)) { StopWords = step.StopWords, DoneWords = step.DoneWords, StoppedWords = step.StoppedWords, CanRetry = false };
                step.Job = job;
                step.Become(AdministratorState.Working);
                var view = new JobView(job);
                step.place.Content = new Stack(view, view.StopButton());
                if (jobs is null) job.Start();
                else jobs.Start(job);
                await job.Ended;
                if (job.State != JobState.Done) return (AdministratorState.Failed, null);
            }
            finally { CryptographicOperations.ZeroMemory(order); }
            return (AdministratorState.Done, () =>
            {
                try { done?.Invoke(answer); }
                finally { CryptographicOperations.ZeroMemory(answer); }
            });
        });
    }

    /// <summary>A question that Windows asks by itself, for example before it trusts a root certificate.</summary>
    /// <param name="ask">Makes Windows ask. True when the person agreed, false when not. Do it on another thread when it holds the thread until the answer.</param>
    public static AdministratorStep Ask(string words, Func<Task<bool>> ask, bool isMain = true)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return new AdministratorStep(words, isMain, async _ => (await ask() ? AdministratorState.Done : AdministratorState.Declined, null));
    }

    public AdministratorState State { get; private set; }

    /// <summary>The state changed.</summary>
    public event Action? StateChanged;

    /// <summary>The work of the program, from the moment when the person agreed.</summary>
    public Job? Job { get; private set; }

    /// <summary>What the button says that stops the work. Empty when it can't be stopped.</summary>
    public string StopWords { get; set; } = "";

    /// <summary>The sentence after it is done, for example "The disk is attached."</summary>
    public string DoneWords { get; set; } = "";

    /// <summary>The sentence after it was stopped. Say what is left behind.</summary>
    public string StoppedWords { get; set; } = "";

    /// <summary>The sentence after the answer No. The usual one says that nothing was changed.</summary>
    public string DeclinedWords { get; set; } = Lang.Say("admin.declined");

    private async Task Go()
    {
        if (State is AdministratorState.Asking or AdministratorState.Working) return;
        Become(AdministratorState.Asking);
        AdministratorState end;
        Action? then = null;
        Exception? problem = null;
        try { (end, then) = await work(this); }
        catch (Exception error) when (error is OperationCanceledException || IsNo(error)) { end = AdministratorState.Declined; }
        catch (Exception error)
        {
            Mistake.Look(error);
            (end, problem) = (AdministratorState.Failed, error);
        }
        // Only an error of the work itself changes how it ended. One of the application that comes now must not offer the same work again, so it goes the way of every unexpected error.
        try { then?.Invoke(); }
        finally { Become(end, problem); }
    }

    /// <summary>The person said No to a question of Windows, whoever asked it. That is an answer and no failure.</summary>
    internal static bool IsNo(Exception error) => error is AdministratorException { Fault: AdministratorFault.Declined } or Win32Exception { NativeErrorCode: 1223 };

    private void Become(AdministratorState state, Exception? error = null)
    {
        State = state;
        // The application already has the rights, so Windows does not ask.
        bool asks = !Environment.IsPrivilegedProcess;
        button.IsBusy = state == AdministratorState.Asking;
        // The keyboard goes to the work while the button is away.
        bool away = state is AdministratorState.Working or AdministratorState.Done;
        if (away && button.IsKeyboardFocusWithin) Accessibility.Rest(this);
        button.Visibility = away ? Visibility.Collapsed : Visibility.Visible;
        // When nobody knows what was done, the person looks first. To say "Try again" would tell them that they need not.
        label.Text = state is AdministratorState.Declined or AdministratorState.Failed && Job?.State != JobState.Unknown ? Lang.Say("job.retry") : words;
        AutomationProperties.SetName(button, label.Text == words ? words : $"{label.Text} · {words}");

        sentence.Text = away ? "" : Lang.Say(state == AdministratorState.Asking ? "admin.asking" : asks ? "admin.asks" : "admin.has");
        sentence.Visibility = away ? Visibility.Collapsed : Visibility.Visible;
        if (state == AdministratorState.Asking) Accessibility.Announce(sentence);

        // The view of the job says its own result.
        if (state == AdministratorState.Asking) (Job, place.Content) = (null, null);
        bool says = state == AdministratorState.Declined || error is not null || state == AdministratorState.Done && Job is null;
        if (says)
        {
            result.Outcome = state switch { AdministratorState.Done => Outcome.Verified, AdministratorState.Declined => Outcome.Cancelled, _ => Outcome.Failure };
            result.Message = state switch { AdministratorState.Done => DoneWords.Length > 0 ? DoneWords : Lang.Say("job.done"), AdministratorState.Declined => DeclinedWords, _ => error?.Message ?? "" };
            result.Details = error is null or AdministratorException ? "" : error.ToString();
        }
        result.Visibility = says ? Visibility.Visible : Visibility.Collapsed;
        StateChanged?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
