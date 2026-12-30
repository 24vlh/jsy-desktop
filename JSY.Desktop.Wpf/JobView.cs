using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// A <see cref="Job"/> in a panel or on a page: its steps, how far it is, the time so far and the time left, its log on request and then its result with one button.
/// It follows the job by itself and everything changes in place. Closing the panel stops nothing, and a new view shows the job as it is then.
/// The button that stops the job comes from <see cref="StopButton"/> and usually stands at the foot of the panel.
/// </summary>
public sealed class JobView : Border
{
    private readonly StepList lines = new();
    private readonly StateLabel hint = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock time = Words.Small(""), effect = Words.Small("", muted: true), must = Words.Small("");
    private readonly Notice result = new();
    private readonly BusyButton again = new();
    private readonly OutputText output = new() { Height = 200 };
    private readonly Disclosure details;
    private readonly Stack parts;
    private Button? doneAction;
    private long seen;

    public JobView(Job job)
    {
        Job = job ?? throw new ArgumentNullException(nameof(job));
        details = new Disclosure(Lang.Say("job.show"), Lang.Say("job.hide"), output);
        Child = parts = new Stack(time, lines, hint, effect, must, result, details);
        AutomationProperties.SetName(this, job.Title);
        AutomationProperties.SetName(output, Lang.Say("job.log"));
        AutomationProperties.SetLiveSetting(hint, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(must, AutomationLiveSetting.Polite);
        again.Click += async (_, _) =>
        {
            again.IsBusy = true;
            try { await job.Retry(); }
            finally { again.IsBusy = false; }
        };
        details.Expanded += (_, _) => Print();
        Follow(this, Refresh);
    }

    public Job Job { get; }

    /// <summary>The result begins with "Not finished", "Partly done" or "Result unknown". Turn it off when the page says so already.</summary>
    public bool SaysState
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    } = true;

    /// <summary>One button for what the person does next when the job is done, for example Open the folder.</summary>
    public Button? DoneAction
    {
        get => doneAction;
        set
        {
            doneAction = value;
            Refresh();
        }
    }

    /// <summary>
    /// A button that says what it stops and follows the job: it turns while the job is stopping and goes away when there is nothing to stop. After <see cref="Job.MustFinish"/> the view says why.
    /// Give it to <see cref="SidePanel.SetButtons"/> or put it below the view.
    /// </summary>
    public Button StopButton() => Button(Job.Stop, () => !Job.IsActive ? "" : Job.State == JobState.Waiting ? Lang.Say("job.takeback") : Job.StopWords, turns: true);

    /// <summary>
    /// The button of the second way to stop: the part that runs is still finished. It says <see cref="Job.StopLaterWords"/>, and after the press it takes the wish back.
    /// Put it beside <see cref="StopButton"/>, before it, because it loses less. It goes away when there is no part left that could be saved.
    /// </summary>
    public Button StopLaterButton() => Button(() => Job.StopLater(!Job.StopsLater),
        () => Job.State is not (JobState.Running or JobState.NoAnswer) || Job.StopLaterWords.Length == 0 ? "" : Job.StopsLater ? Lang.Say("job.dontstop") : Job.StopLaterWords, turns: false);

    /// <param name="says">The words now. Empty takes the button away.</param>
    /// <param name="turns">Whether it shows that the work is stopping.</param>
    private BusyButton Button(Action press, Func<string> says, bool turns)
    {
        var button = new BusyButton();
        AutomationProperties.SetHelpText(button, Job.Title);
        button.Click += (_, _) => press();
        Follow(button, () =>
        {
            string words = says();
            // A button would be pressed by a key that is still held, so the view takes the keyboard and not the button of the result.
            if (words.Length == 0 && button.IsKeyboardFocusWithin)
            {
                Accessibility.Rest(this);
                ShowResult();
            }
            if (words.Length > 0) button.Content = Plain(words);
            button.IsBusy = turns && Job.State == JobState.Stopping;
            button.Visibility = Seen(words.Length > 0);
        });
        return button;
    }

    /// <summary>Only a part that is in a window follows the job, so a closed panel costs nothing.</summary>
    private void Follow(FrameworkElement part, Action refresh)
    {
        part.Loaded += (_, _) =>
        {
            Job.Changed -= refresh;
            Job.Changed += refresh;
            refresh();
        };
        part.Unloaded += (_, _) => Job.Changed -= refresh;
        refresh();
    }

    private static Visibility Seen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>An underscore in the words is no access key.</summary>
    private static string Plain(string words) => words.Replace("_", "__");

    private static string Join(string between, params string[] parts) => string.Join(between, parts.Where(part => part.Length > 0));

    private void Refresh()
    {
        var state = Job.State;
        bool active = Job.IsActive, waits = active && state == JobState.Waiting, runs = active && !waits, ended = state >= JobState.Done;
        var steps = Job.Steps;

        // A job without steps is one line, which its result replaces.
        while (lines.Children.Count < Math.Max(1, steps.Count)) lines.Children.Add(new ProgressStep());
        for (int i = 0; i < steps.Count; i++) Draw((ProgressStep)lines.Children[i], steps[i], steps[i] == steps.LastOrDefault(step => step.State is StepState.Running or StepState.Stopping));
        if (steps.Count == 0)
        {
            var line = (ProgressStep)lines.Children[0];
            line.Title = Job.Now.Length > 0 ? Job.Now : Job.Title;
            line.Percent = Job.Percent;
            // A step that is stopping reads out a new message, so the last one stays.
            if (state != JobState.Stopping) line.Message = runs ? Join(" · ", Job.Amount, Job.Left) : "";
            line.State = state switch { JobState.Stopping => StepState.Stopping, _ when runs => StepState.Running, _ => StepState.Waiting };
        }
        lines.Visibility = Seen(steps.Count > 0 || !ended);

        hint.State = waits ? State.Inactive : State.Caution;
        bool goes = state is JobState.Running or JobState.NoAnswer, later = goes && Job.StopsLater;
        hint.Label = state == JobState.NoAnswer ? Lang.Say("job.quiet") : waits && Job.WaitsFor is { } before ? Lang.Say("job.after", before.Title) : runs && Job.Hint.Length > 0 ? Job.Hint : later ? Lang.Say("job.later") : "";
        if (later && Job.Hint.Length == 0 && state == JobState.Running) hint.State = State.Inactive;
        hint.Visibility = Seen(hint.Label.Length > 0);
        // It belongs to the button, so it is there only while that one can be pressed.
        effect.Text = goes && Job.StopWords.Length > 0 && Job.StopEffect.Length > 0 ? Lang.Say("job.effect", Job.StopWords, Job.StopEffect) : "";
        effect.Visibility = Seen(effect.Text.Length > 0);
        // It takes the place of the button and lasts as long as the work, whatever the steps say meanwhile.
        string why = goes ? Job.MustFinishWords : "";
        bool isNews = why.Length > 0 && why != must.Text;
        must.Text = why;
        must.Visibility = Seen(why.Length > 0);
        if (isNews) Accessibility.Announce(must);

        time.Text = runs ? Lang.Say("job.sofar", Lang.Duration(Job.Elapsed)) : ended && Job.Elapsed.TotalSeconds >= 1 ? Lang.Say("job.took", Lang.Duration(Job.Elapsed)) : "";
        time.Visibility = Seen(time.Text.Length > 0);
        // Above the steps it is the time of the whole job. Below them it looked like the time of the last one. A job without steps is one line, with its time below the words.
        int at = steps.Count > 0 ? 0 : 1;
        if (parts.Children.IndexOf(time) != at)
        {
            parts.Children.Remove(time);
            parts.Children.Insert(at, time);
        }
        time.Padding = new Thickness(steps.Count == 0 && lines.Visibility == Visibility.Visible ? 30 : 0, 0, 0, 0);

        if (ended) Conclude(state);
        else if (result.IsKeyboardFocusWithin) Accessibility.Rest(this);
        bool ends = ended && result.Visibility != Visibility.Visible;
        result.Visibility = Seen(ended);
        if (ends) ShowResult();

        details.Visibility = Seen(Job.HasLog);
        Print();
    }

    private void Draw(ProgressStep line, JobStep step, bool isNow)
    {
        line.Title = step.Title;
        line.Percent = isNow ? Job.Percent : null;
        // The result below says the reason of the job, so the step does not say it too.
        if (step.State != StepState.Stopping) line.Message = isNow ? Join(Environment.NewLine, Join(" · ", Job.Amount, Job.Left), Job.Now) : step.Message == Job.Problem ? "" : step.Message;
        line.Note = step.State == StepState.Complete && step.Elapsed.TotalSeconds >= 1 ? Lang.Duration(step.Elapsed) : "";
        line.State = step.State;
    }

    /// <summary>
    /// Whoever follows the work with the keyboard sees how it ended, also below many steps. When it did not go well everybody does, except a person who is writing somewhere. The others keep the place where they are.
    /// The view and its button hear of the end in any order.
    /// </summary>
    private void ShowResult()
    {
        bool isWrong = Job.State is JobState.Partly or JobState.Failed or JobState.Unknown or JobState.Unfinished && Keyboard.FocusedElement is not (TextBoxBase or PasswordBox);
        if (result.IsVisible && (IsKeyboardFocused || isWrong)) Desktop.Fields.BringIntoView(result);
    }

    private void Conclude(JobState state)
    {
        string words = Job.RetryWords;
        if (words.Length > 0) again.Content = Plain(words);
        var action = state == JobState.Done ? doneAction : words.Length > 0 ? again : null;
        if (result.Action != action) result.Action = action;
        result.Outcome = state switch
        {
            JobState.Done => Outcome.Verified,
            JobState.Stopped => Outcome.Cancelled,
            JobState.Partly => Outcome.Partial,
            JobState.Failed => Outcome.Failure,
            JobState.Unknown => Outcome.Unknown,
            _ => Outcome.Warning
        };
        result.Message = Job.Result;
        // These three are not plain from the reason alone.
        result.Title = SaysState && state is JobState.Partly or JobState.Unknown or JobState.Unfinished && result.Message != Job.StateText ? Job.StateText : "";
    }

    private void Print()
    {
        if (!details.IsExpanded) return;
        foreach (var line in Job.LogAfter(ref seen)) output.AddLine(line.Text);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
