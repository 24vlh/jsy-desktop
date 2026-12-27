using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>How a step is. NotRun is one that will not come any more, because the work ended before it.</summary>
public enum StepState { Waiting, Running, Complete, Stopping, Failed, Cancelled, NotRun }

/// <summary>
/// One step of a long task, in one line: a sign and a title. Only the step that runs has a bar, and only when its percentage is known.
/// Everything changes in place. The host owns the work and reports the result.
/// </summary>
public sealed class ProgressStep : Border
{
    private readonly Symbol sign = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
    private readonly Spinner ring = new() { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 3, 0, 0) };
    private readonly TextBlock label = Words.Body("");
    private readonly TextBlock note = Words.Small("");
    private readonly TextBlock metric = Words.Body("");
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 100, Margin = new Thickness(0, 6, 0, 4) };
    private readonly TextBlock detail = Words.Small("");
    private readonly BusyButton cancel = new() { Margin = new Thickness(0, 8, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private string name = "";
    private readonly Lock gate = new();
    private Measure? measure;
    private Pace pace = new();
    private bool queued;

    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), "");
    public static readonly DependencyProperty StateProperty = Register(nameof(State), StepState.Waiting);
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(int?), typeof(ProgressStep), new PropertyMetadata(null, Changed), value => value is null or (>= 0 and <= 100));
    public static readonly DependencyProperty MessageProperty = Register(nameof(Message), "");
    public static readonly DependencyProperty NoteProperty = Register(nameof(Note), "");
    public static readonly DependencyProperty CanCancelProperty = Register(nameof(CanCancel), false);
    public static readonly DependencyProperty CancelTextProperty = Register(nameof(CancelText), "Stop");

    private static DependencyProperty Register<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(ProgressStep), new PropertyMetadata(value, Changed));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public StepState State { get => (StepState)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    /// <summary>Progress from 0 to 100 while the step runs, or null while the amount of work is unknown.</summary>
    public int? Percent { get => (int?)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }

    /// <summary>One line below the title: what is happening now, or why the step ended.</summary>
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }

    /// <summary>A short text at the right, for example how long the step took.</summary>
    public string Note { get => (string)GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    /// <summary>Show a button to stop the step while it runs. Turn it off once stopping is no longer safe.</summary>
    public bool CanCancel { get => (bool)GetValue(CanCancelProperty); set => SetValue(CanCancelProperty, value); }

    /// <summary>The words on that button. Say what it stops, for example "Stop copying".</summary>
    public string CancelText { get => (string)GetValue(CancelTextProperty); set => SetValue(CancelTextProperty, value); }

    /// <summary>
    /// How far the step is. The step makes the percentage and a line such as "26.8 of 42.1 GB · about 2 minutes left" from it.
    /// Report as often as you like and from any thread. The line goes away when the step ends. A <see cref="Job"/> does this by itself.
    /// </summary>
    /// <param name="total">The whole, or 0 while it is unknown.</param>
    /// <param name="unit">"bytes", or a key of <see cref="Lang"/> with plural forms, for example "files", "folders", "items" or your own.</param>
    public void Report(double done, double total, string unit = "bytes")
    {
        var next = Desktop.Measure.Of(done, total, unit);
        lock (gate)
        {
            measure = next;
            if (total > 0) pace.Look(next.Done, total, Environment.TickCount64);
            if (queued) return;
            queued = true;
        }
        Dispatcher.BeginInvoke(Take, DispatcherPriority.DataBind);
    }

    private void Take()
    {
        int? percent;
        lock (gate) (queued, percent) = (false, measure?.Percent);
        if (Percent == percent) Refresh();
        else SetCurrentValue(PercentProperty, percent);
    }

    private string Far()
    {
        lock (gate) return measure is null ? "" : pace.Text.Length == 0 ? measure.Text : measure.Text + " · " + pace.Text;
    }

    /// <summary>A screen reader reads the word of the state. The ones for Stopping, Cancelled and NotRun are visible too, because their signs alone do not say enough.</summary>
    private static string StateWords(StepState state) => Lang.Say("step." + (state == StepState.Waiting ? "pending" : state.ToString().ToLowerInvariant()));

    /// <summary>
    /// The person pressed the button and the step now shows that it is stopping. Set the final state when the work has really ended.
    /// </summary>
    public event EventHandler? CancelRequested;

    public ProgressStep()
    {
        var grid = new Grid();
        foreach (var width in (GridLength[])[new(30), new(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto]) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        for (int row = 0; row < 4; row++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void Put(FrameworkElement part, int row, int column, int span = 1)
        {
            Grid.SetRow(part, row);
            Grid.SetColumn(part, column);
            Grid.SetColumnSpan(part, span);
            grid.Children.Add(part);
        }
        Put(sign, 0, 0);
        Put(ring, 0, 0);
        Put(label, 0, 1);
        Put(note, 0, 2);
        Put(metric, 0, 3);
        Put(bar, 1, 1, 3);
        Put(detail, 2, 1, 3);
        Put(cancel, 3, 1, 3);
        ring.SetResourceReference(Control.ForegroundProperty, "accent");
        (note.Margin, note.TextWrapping) = (new Thickness(12, 2, 0, 0), TextWrapping.NoWrap);
        (metric.Margin, metric.MinWidth, metric.TextAlignment, metric.TextWrapping) = (new Thickness(12, 0, 0, 0), 40, TextAlignment.Right, TextWrapping.NoWrap);
        Child = grid;
        Padding = new Thickness(0, 6, 0, 6);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        cancel.Click += (_, _) =>
        {
            SetCurrentValue(StateProperty, StepState.Stopping);
            CancelRequested?.Invoke(this, EventArgs.Empty);
        };
        Refresh();
    }

    public ProgressStep(string title, StepState state = StepState.Waiting, int? percent = null) : this()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        Title = title;
        Percent = percent;
        State = state;
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var step = (ProgressStep)d;
        if (e.Property == StateProperty && step.State is not (StepState.Running or StepState.Stopping))
            lock (step.gate) (step.measure, step.pace) = (null, new Pace());
        step.Refresh();
        // A running step can change its message many times a second. Only a new state or the reason for an ending is read out.
        // That the others don't come any more follows from it.
        bool isNews = e.Property == StateProperty ? step.State != StepState.NotRun && e.OldValue is not StepState.NotRun : e.Property == MessageProperty && step.State != StepState.Running;
        if (isNews) Accessibility.Announce(step);
    }

    private static Visibility Seen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void Refresh()
    {
        bool active = State is StepState.Running or StepState.Stopping;
        string status = StateWords(State), part = active && Percent is { } amount ? Lang.Percent(amount) : "";
        var (glyph, tone) = State switch
        {
            StepState.Complete => ("check", "positive"),
            StepState.Failed => ("error", "negative"),
            StepState.Cancelled => ("pause", "warning"),
            StepState.NotRun => ("neverDone", "text-muted"),
            _ => ("pending", "text-muted")
        };
        sign.Glyph = glyph;
        sign.SetResourceReference(Control.ForegroundProperty, tone);
        sign.Visibility = Seen(!active);
        ring.Visibility = Seen(active);
        label.Text = Title;
        label.FontWeight = State is StepState.Waiting or StepState.NotRun or StepState.Complete ? FontWeights.Normal : FontWeights.SemiBold;
        label.SetResourceReference(TextBlock.ForegroundProperty, State is StepState.Waiting or StepState.NotRun ? "text-muted" : "text");
        note.Text = Note;
        note.Visibility = Seen(!string.IsNullOrEmpty(Note));
        metric.Text = State is StepState.Stopping or StepState.Cancelled or StepState.NotRun ? status : part;
        metric.SetResourceReference(TextBlock.ForegroundProperty, State == StepState.NotRun ? "text-muted" : "text");
        metric.Visibility = Seen(metric.Text.Length > 0);
        bar.Value = Percent ?? 0;
        bar.Visibility = Seen(part.Length > 0);
        string far = active ? Far() : "", below = string.Join(Environment.NewLine, new[] { far, Message }.Where(text => !string.IsNullOrEmpty(text)));
        detail.Text = below;
        detail.Visibility = Seen(below.Length > 0);

        bool offered = active && CanCancel;
        if (!offered && cancel.IsKeyboardFocusWithin) Accessibility.Rest(this);
        cancel.IsBusy = State == StepState.Stopping;
        cancel.Visibility = Seen(offered);
        cancel.Content = CancelText;
        AutomationProperties.SetName(cancel, CancelText + " " + Title);

        string summary = $"{Title} · {status} {part}".TrimEnd();
        AutomationProperties.SetName(bar, summary);
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { summary, far, Message, Note }.Where(text => !string.IsNullOrEmpty(text))));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>
/// The steps of one long task below each other. Add them all at the start, so the person sees what is coming,
/// and then change them. One button for the whole task belongs below them, for example in the side panel.
/// A <see cref="ProgressStep"/> of your own can go into Children. It has no key.
/// </summary>
public sealed class StepList : StackPanel
{
    private readonly Dictionary<string, ProgressStep> known = new(StringComparer.Ordinal);

    /// <summary>The steps from top to bottom.</summary>
    public IReadOnlyList<ProgressStep> Steps => [.. Children.OfType<ProgressStep>()];

    /// <summary>The step with this key.</summary>
    public ProgressStep this[string key] => known[key];

    /// <summary>Add a step at the end. It waits until you change it.</summary>
    public ProgressStep Add(string key, string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var step = new ProgressStep(title);
        known.Add(key, step);
        Children.Add(step);
        return step;
    }

    /// <summary>Remove all steps before another task.</summary>
    public void Clear()
    {
        known.Clear();
        Children.Clear();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>How far some work is, in bytes or in other units. A job, a step and a row say it with the same words.</summary>
internal sealed record Measure(double Done, double Total, string Unit)
{
    /// <summary>Checks what an application reports.</summary>
    /// <param name="total">The whole, or 0 while it is unknown.</param>
    public static Measure Of(double done, double total, string unit)
    {
        ArgumentException.ThrowIfNullOrEmpty(unit);
        if (!double.IsFinite(done) || done < 0) throw new ArgumentOutOfRangeException(nameof(done));
        if (!double.IsFinite(total) || total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        return new Measure(total > 0 ? Math.Min(done, total) : done, total, unit);
    }

    /// <summary>Rounded down, so 100 means all of it.</summary>
    public int? Percent => Total > 0 ? (int)(100 * Done / Total) : null;

    public string Text
    {
        get
        {
            bool bytes = Unit == "bytes";
            if (Total <= 0) return bytes ? Lang.Size(Done) : Lang.Count(Unit, (long)Done);
            if (!bytes) return Lang.Say("job.of", Done.ToString("N0", Lang.Culture), Lang.Count(Unit, (long)Total));
            // Both numbers in the unit of the whole, and always with the same decimals, so the words stand still.
            double one = 1;
            while (Total / one >= 1000) one *= 1024;
            return Lang.Say("job.of", (Done / one).ToString(one > 1 && Total / one < 100 ? "0.0" : "0", Lang.Culture), Lang.Size(Total));
        }
    }
}

/// <summary>
/// The time left, from the speed of about the last half minute. It looks once a second and changes what it says only when the new time is clearly another one.
/// More time than it said before has to show ten times in a row.
/// </summary>
internal sealed class Pace
{
    private double speed, start, last;
    private long first, time;
    private int longer;

    /// <summary>In seconds and already rounded, or null while it is only a guess.</summary>
    public double? Left { get; private set; }

    /// <summary>For example "about 2 minutes left". Empty until the speed is known.</summary>
    public string Text => Left switch { null => "", < 10 => Lang.Say("job.soon"), { } time => Lang.Say("job.left", Lang.Duration(TimeSpan.FromSeconds(time))) };

    public void Look(double done, double total, long now)
    {
        if (first == 0 || done < last)
        {
            (first, time, start, last, speed, Left) = (now, now, done, done, 0, null);
            return;
        }
        double passed = (now - time) / 1000d, age = (now - first) / 1000d;
        if (passed < .9) return;
        // At the beginning this is the average of everything.
        speed += ((done - last) / passed - speed) * Math.Max(1 - Math.Exp(-passed / 30), passed / age);
        (time, last) = (now, done);
        double left = speed > 0 ? (total - done) / speed : double.PositiveInfinity;
        longer = left > Left + 1.2 * Step(Left ?? 0) ? longer + 1 : 0;
        if (left > 48 * 3600 || age < 5 || done - start < total * .01 && age < 20) Left = null;
        else if (Left is not { } said || left < said - .6 * Step(left) || longer == 10) (Left, longer) = (Math.Round(left / Step(left)) * Step(left), 0);
    }

    /// <summary>Tens of seconds, minutes, five minutes, quarters of an hour.</summary>
    private static double Step(double seconds) => seconds switch { < 55 => 10, < 570 => 60, < 3420 => 300, _ => 900 };
}
