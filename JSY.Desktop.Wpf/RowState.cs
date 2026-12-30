using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The state of a record inside a list, in one line: a sign and words. While work runs, a turning ring takes the place of the sign,
/// a thin bar shows how far it is, and one button can stop it. A second line can add a detail. Every part changes in place.
/// With the bar the words keep to their lines, so the row does not grow while it works: without room only the percent stays of them, and the detail waits for the panel.
/// </summary>
public sealed class RowState : Grid
{
    private readonly Symbol symbol = new() { Width = 18, Height = 18 };
    private readonly TextBlock text = Words.Small("", muted: false);
    private readonly TextBlock second = Words.Small("");
    // Only a row whose work runs gets these three. A list makes a row again and again, and in most of them nothing ever runs.
    private Spinner? spinner;
    private ProgressBar? bar;
    private BusyButton? stop;
    private string name = "", doing = "";
    private Job? job;
    private bool stops, waits, isTight;

    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), "");
    public static readonly DependencyProperty StateProperty = Register(nameof(State), State.Normal);
    public static readonly DependencyProperty DetailProperty = Register(nameof(Detail), "");
    public static readonly DependencyProperty DetailStateProperty = Register(nameof(DetailState), State.Normal);
    public static readonly DependencyProperty SymbolNameProperty = Register<string?>(nameof(SymbolName), null);
    public static readonly DependencyProperty IsRunningProperty = Register(nameof(IsRunning), false);
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(int?), typeof(RowState), new PropertyMetadata(null, Changed), value => value is null or (>= 0 and <= 100));
    public static readonly DependencyProperty StopTextProperty = Register(nameof(StopText), "");
    public static readonly DependencyProperty IsStoppingProperty = Register(nameof(IsStopping), false);

    private static DependencyProperty Register<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(RowState), new PropertyMetadata(value, Changed));

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public State State { get => (State)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    /// <summary>A specific symbol in place of the one that belongs to the state.</summary>
    public string? SymbolName { get => (string?)GetValue(SymbolNameProperty); set => SetValue(SymbolNameProperty, value); }

    /// <summary>A muted second line below the words, for example "Last backup 12 days ago". Empty shows none.</summary>
    public string Detail { get => (string)GetValue(DetailProperty); set => SetValue(DetailProperty, value); }

    /// <summary>Caution or Error give the second line their colour. The words above keep their own.</summary>
    public State DetailState { get => (State)GetValue(DetailStateProperty); set => SetValue(DetailStateProperty, value); }

    public bool IsRunning { get => (bool)GetValue(IsRunningProperty); set => SetValue(IsRunningProperty, value); }

    /// <summary>Progress from 0 to 100 while the work runs, or null while the amount is unknown.</summary>
    public int? Percent { get => (int?)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }

    /// <summary>What the button stops, for example "Stop copying". Without it there is no button.</summary>
    public string StopText { get => (string)GetValue(StopTextProperty); set => SetValue(StopTextProperty, value); }

    /// <summary>Set by the button. A list makes a row again when it scrolls back, so keep this with your record and supply it too.</summary>
    public bool IsStopping { get => (bool)GetValue(IsStoppingProperty); set => SetValue(IsStoppingProperty, value); }

    /// <summary>
    /// Show a <see cref="Job"/> while it runs or waits: words with the percent, the bar, the time left and the button that stops it. It changes with the job.
    /// Once it ended, the words come back that you set last, also when you set them while it was still running. Set <see cref="Label"/> and <see cref="State"/> to what is true now.
    /// </summary>
    /// <param name="words">What happens, in one or two words for the row, for example "Saving".</param>
    /// <param name="canStop">Offer the button here. Leave it out while the open panel has it.</param>
    public void Follow(Job? job, string words = "", bool canStop = true)
    {
        if (this.job is not null) this.job.Changed -= Draw;
        (this.job, doing, stops, waits) = (job, words, canStop, false);
        if (job is null)
        {
            End();
            return;
        }
        if (Label != shown) own = (Label, Detail, DetailState);
        // A row that is gone must not be kept by its job.
        if (IsLoaded) job.Changed += Draw;
        Draw();
    }

    private Pace pace = new();

    /// <summary>How far work without a <see cref="Job"/> is: the percent, and the time left or the amount below it. From the thread of the window.</summary>
    /// <param name="unit">"bytes", or a key of <see cref="Lang"/> with plural forms.</param>
    public void Report(double done, double total, string unit = "bytes")
    {
        var measure = Desktop.Measure.Of(done, total, unit);
        if (!IsRunning) pace = new Pace();
        pace.Look(measure.Done, total, Environment.TickCount64);
        SetCurrentValue(PercentProperty, measure.Percent);
        SetCurrentValue(DetailProperty, pace.Text.Length > 0 ? pace.Text : measure.Text);
        SetCurrentValue(IsRunningProperty, true);
    }

    /// <summary>What the application said last, and the words of the job that stand in its place. A record is often written before its job has ended, and nothing changes afterwards that would say it again.</summary>
    private (string Label, string Detail, State DetailState)? own;
    private string? shown;

    private void End()
    {
        if (own is { } before && Label == shown)
        {
            SetCurrentValue(LabelProperty, before.Label);
            SetCurrentValue(DetailProperty, before.Detail);
            SetCurrentValue(DetailStateProperty, before.DetailState);
        }
        (own, shown) = (null, null);
        SetCurrentValue(IsRunningProperty, false);
    }

    private void Draw()
    {
        if (job is null) return;
        if (!job.IsActive)
        {
            End();
            return;
        }
        waits = job.State == JobState.Waiting;
        string what = job.State == JobState.Running && doing.Length > 0 ? doing : job.StateText;
        SetCurrentValue(PercentProperty, job.Percent);
        shown = job.State == JobState.Running && job.Percent is { } percent ? $"{what}, {Lang.Percent(percent)}" : what;
        SetCurrentValue(LabelProperty, shown);
        SetCurrentValue(DetailProperty, job.Left);
        SetCurrentValue(DetailStateProperty, State.Normal);
        SetCurrentValue(StopTextProperty, stops && job.StopWords.Length > 0 ? Lang.Say("row.stop") : "");
        SetCurrentValue(IsStoppingProperty, job.State == JobState.Stopping);
        SetCurrentValue(IsRunningProperty, true);
        Refresh();
    }

    /// <summary>The person pressed the button and it now shows that it is stopping. End IsRunning when the work has really stopped.</summary>
    public event EventHandler? StopRequested;

    public RowState()
    {
        VerticalAlignment = VerticalAlignment.Center;
        foreach (var width in (GridLength[])[new(26), new(1, GridUnitType.Star), GridLength.Auto]) ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        foreach (var _ in (int[])[0, 1, 2]) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        (symbol.HorizontalAlignment, symbol.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
        text.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(text, 1);
        SetColumn(second, 1);
        SetRow(second, 1);
        foreach (var part in (UIElement[])[symbol, text, second]) Children.Add(part);
        Loaded += (_, _) =>
        {
            if (job is null) return;
            job.Changed -= Draw;
            job.Changed += Draw;
            Draw();
        };
        Unloaded += (_, _) => { if (job is not null) job.Changed -= Draw; };
        Refresh();
    }

    private Spinner MakeSpinner()
    {
        var made = new Spinner { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 0, 0, 0) };
        made.SetResourceReference(Control.ForegroundProperty, "accent");
        Children.Insert(Children.IndexOf(text), made);
        return made;
    }

    private ProgressBar MakeBar()
    {
        var made = new ProgressBar { Minimum = 0, Maximum = 100, Height = 4, Margin = new Thickness(0, 4, 0, 0) };
        SetColumn(made, 1);
        SetRow(made, 2);
        Children.Insert(Children.IndexOf(second) + 1, made);
        return made;
    }

    private BusyButton MakeStop()
    {
        var made = new BusyButton { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        SetColumn(made, 2);
        SetRowSpan(made, 3);
        Children.Add(made);
        made.Click += (_, _) =>
        {
            SetCurrentValue(IsStoppingProperty, true);
            job?.Stop();
            StopRequested?.Invoke(this, EventArgs.Empty);
        };
        return made;
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var state = (RowState)d;
        if (e.Property == IsRunningProperty && !state.IsRunning) state.SetCurrentValue(IsStoppingProperty, false);
        state.Refresh();
        // A running row can change many times a second. Only a new state is news.
        if (e.Property == StateProperty || e.Property == IsRunningProperty || e.Property == LabelProperty && !state.IsRunning) Accessibility.Announce(state);
    }

    private void Refresh()
    {
        // Work that waits for its turn can be stopped as work that runs, but nothing moves yet.
        bool moves = IsRunning && !waits;
        var (tone, glyph) = IsRunning ? ("text-muted", "pending") : Tone.Of(State);
        symbol.Glyph = IsRunning ? glyph : SymbolName ?? glyph;
        symbol.SetResourceReference(Control.ForegroundProperty, tone);
        symbol.Visibility = moves ? Visibility.Collapsed : Visibility.Visible;
        if (moves) spinner ??= MakeSpinner();
        if (spinner is not null) spinner.Visibility = moves ? Visibility.Visible : Visibility.Collapsed;
        text.SetResourceReference(TextBlock.ForegroundProperty, IsRunning ? "text" : Tone.Words(State));
        second.SetResourceReference(TextBlock.ForegroundProperty, Tone.Words(DetailState, "text-muted"));
        bool counts = IsRunning && Percent.HasValue;
        if (counts) bar ??= MakeBar();
        if (bar is not null)
        {
            bar.Value = Percent ?? 0;
            bar.Visibility = counts ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(bar, Label ?? "");
        }
        bool offered = IsRunning && !string.IsNullOrEmpty(StopText);
        if (offered) stop ??= MakeStop();
        else if (stop is { IsKeyboardFocusWithin: true }) Accessibility.HandOn(this);
        // How much of the words has room shows when the row measures. Until then they are whole.
        (text.Text, second.Text) = (Label ?? "", Detail ?? "");
        second.Visibility = string.IsNullOrEmpty(Detail) ? Visibility.Collapsed : Visibility.Visible;
        InvalidateMeasure();
        Offer();
        if (stop is not null) (stop.IsBusy, stop.Visibility) = (IsStopping, offered ? Visibility.Visible : Visibility.Collapsed);
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { Label, Detail }.Where(words => !string.IsNullOrEmpty(words))));
    }

    protected override Size MeasureOverride(Size room)
    {
        // Beside a button with words, a narrow cell would have no room for the state itself.
        // Who asks how wide it would like to be gets the width with the words, whatever showed before.
        if (isTight != room.Width < 200)
        {
            isTight = !isTight;
            Offer();
        }
        Fit(room.Width);
        return base.MeasureOverride(room);
    }

    /// <summary>What has room beside the button and above the bar.</summary>
    private void Fit(double room)
    {
        string words = Label ?? "", detail = Detail ?? "";
        if (IsRunning && Percent is { } percent)
        {
            stop?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double place = room - ColumnDefinitions[0].Width.Value - (stop?.DesiredSize.Width ?? 0) - 1;
            if (Trimmed.Width(text, words) > place) words = Lang.Percent(percent);
            if (detail.Length > 0 && Trimmed.Width(second, detail) > place) detail = "";
        }
        (text.Text, second.Text) = (words, detail);
        text.ToolTip = words == Label ? null : Label;
        second.Visibility = detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Offer()
    {
        if (stop is null) return;
        string words = job is { StopWords.Length: > 0 } ? job.StopWords : StopText;
        AutomationProperties.SetName(stop, words);
        if (!isTight)
        {
            stop.ClearValue(Control.PaddingProperty);
            stop.ToolTip = null;
            if (!Equals(stop.Content, StopText)) stop.Content = StopText;
        }
        else if (stop.Content is not Symbol)
        {
            stop.Padding = new Thickness(8, 0, 8, 0);
            stop.Content = new Symbol("stop", 18);
            ContextHelp.Set(stop, words);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
