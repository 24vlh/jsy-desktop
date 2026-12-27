using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jsy.Desktop;

public enum ValidityState { Unknown, NotYet, Valid, Soon, Expired }

/// <summary>
/// From when until when something is valid, for example a certificate: a state in words, a thin bar for the time that passed, and both dates.
/// With <see cref="IsSmall"/> it is only the state with "12 days left", for a row. It changes by itself when a limit passes.
/// Time that is left is a fact and no judgement: only what needs attention has a sign of its own, because something else can be wrong with the same thing.
/// </summary>
public sealed class Validity : Border
{
    private static readonly TimeSpan Usual = TimeSpan.FromDays(30);
    private readonly StateLabel label = new();
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 1 };
    private readonly TextBlock start = Words.Small(""), end = Words.Small("");
    private DateTime? from, until;
    private TimeSpan soon = Usual;
    private bool isSmall;
    private string name = "";

    private static DateTime? today;

    /// <summary>
    /// The time that all of them take for now, in local time. Null, the usual, is the clock of the PC.
    /// Set it for sample data and pictures, so that "12 days left" stays the same from day to day. Time then stands still for them. Leave it alone in an application that people use.
    /// </summary>
    public static DateTime? Today
    {
        get => today;
        set
        {
            today = Local(value);
            ValidityClock.Look();
        }
    }

    private static DateTime Now() => today ?? DateTime.Now;

    /// <param name="from">The beginning, or null when it is unknown. A time in UTC is shown in local time.</param>
    /// <param name="until">The end, or null when it is unknown. DateTime.MaxValue means that it has no end.</param>
    public Validity(DateTime? from, DateTime? until)
    {
        end.TextAlignment = TextAlignment.Right;
        (this.from, this.until) = (from, until);
        Loaded += (_, _) => ValidityClock.Add(this);
        Unloaded += (_, _) => ValidityClock.Remove(this);
        Build();
    }

    public DateTime? From { get => from; set { from = value; Refresh(); } }
    public DateTime? Until { get => until; set { until = value; Refresh(); } }

    /// <summary>So long before the end it asks for attention. The usual time is 30 days.</summary>
    public TimeSpan SoonBefore { get => soon; set { soon = value; Refresh(); } }

    /// <summary>Only the state and the time left, for a row in a list.</summary>
    public bool IsSmall
    {
        get => isSmall;
        set
        {
            if (isSmall == value) return;
            isSmall = value;
            Build();
        }
    }

    public ValidityState State { get; private set; }

    /// <summary>A limit passed, or the dates changed the state.</summary>
    public event Action? StateChanged;

    /// <summary>The state of two dates now, for example to sort or filter a list.</summary>
    public static ValidityState Of(DateTime? from, DateTime? until, TimeSpan? soonBefore = null)
    {
        DateTime now = Now(), last = Local(until) ?? DateTime.MaxValue;
        if (until is null) return Local(from) is { } start && start > now ? ValidityState.NotYet : ValidityState.Unknown;
        return now >= last ? ValidityState.Expired : Local(from) is { } first && now < first ? ValidityState.NotYet
            : last != DateTime.MaxValue && last - now <= (soonBefore ?? Usual) ? ValidityState.Soon : ValidityState.Valid;
    }

    /// <summary>The same in words, for example "12 days left" or "Expired 3 days ago".</summary>
    public static string Say(DateTime? from, DateTime? until, TimeSpan? soonBefore = null)
    {
        var now = Now();
        return Of(from, until, soonBefore) switch
        {
            ValidityState.NotYet => Lang.Say("valid.notyet", Lang.Duration(Local(from)!.Value - now)),
            ValidityState.Valid when until == DateTime.MaxValue => Lang.Say("valid.always"),
            ValidityState.Valid or ValidityState.Soon => Left(Local(until)!.Value - now),
            ValidityState.Expired => Lang.Say("valid.expired", Lang.Duration(now - Local(until)!.Value)),
            _ => Lang.Say("valid.unknown")
        };
    }

    /// <summary>The verb follows the number in some languages, so every unit has words of its own.</summary>
    private static string Left(TimeSpan time) => Lang.Say("valid.left", Lang.Duration(time));

    internal static State Tone(ValidityState state) => state switch
    {
        ValidityState.Soon or ValidityState.NotYet => Desktop.State.Caution,
        ValidityState.Expired => Desktop.State.Error,
        _ => Desktop.State.Inactive
    };

    private static DateTime? Local(DateTime? time) => time is { Kind: DateTimeKind.Utc } utc && utc != DateTime.MaxValue ? utc.ToLocalTime() : time;

    private void Build()
    {
        Child = null;
        foreach (var part in (FrameworkElement[])[label, bar, start, end]) (part.Parent as Panel)?.Children.Remove(part);
        Child = isSmall ? new StackPanel { Children = { label } } : new Stack(label, bar, new Ends(start, end)) { Gap = Gap.Tight };
        VerticalAlignment = isSmall ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        Refresh();
    }

    internal void Refresh()
    {
        DateTime now = Now();
        DateTime? first = Local(from), last = Local(until);
        var before = State;
        State = Of(from, until, soon);
        string words = Say(from, until, soon);
        if (label.Label != words) label.Label = words;
        label.State = Tone(State);
        label.SymbolName = State switch { ValidityState.Expired => "expired", ValidityState.NotYet => "pending", ValidityState.Unknown => "help", ValidityState.Soon => "warning", _ => "calendar" };
        bool ends = first is not null && last is { } limit && limit != DateTime.MaxValue && limit > first;
        bar.Visibility = ends ? Visibility.Visible : Visibility.Collapsed;
        if (ends) bar.Value = Math.Clamp((now - first!.Value) / (last!.Value - first.Value), 0, 1);
        bar.SetResourceReference(Control.ForegroundProperty, State switch { ValidityState.Soon => "warning", ValidityState.Expired => "negative", _ => "accent" });
        start.Text = first is null ? "" : Lang.Say("valid.from", Lang.Date(first.Value));
        end.Text = last is null || last == DateTime.MaxValue ? "" : Lang.Say("valid.until", Lang.Date(last.Value));
        ToolTip = isSmall && last is not null && last != DateTime.MaxValue ? $"{start.Text} {end.Text}".Trim() : null;
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { words, start.Text, end.Text }.Where(text => text.Length > 0)));
        if (State != before) StateChanged?.Invoke();
    }

    /// <summary>How long the words stay true: seconds in the last minute, minutes in the last day, otherwise an hour or until a limit passes.</summary>
    internal TimeSpan Next()
    {
        var now = Now();
        var next = TimeSpan.FromHours(1);
        foreach (var limit in (DateTime?[])[Local(from), Local(until), until is null || until == DateTime.MaxValue || Local(until) - DateTime.MinValue < soon ? null : Local(until) - soon])
        {
            if (limit is not { } time || time == DateTime.MaxValue) continue;
            var away = (time - now).Duration();
            // Words count the time to the limit and also from it.
            var words = away.TotalMinutes < 1 ? TimeSpan.FromSeconds(1) : away.TotalHours < 24 ? TimeSpan.FromSeconds(30) : TimeSpan.FromHours(1);
            if (time > now && away < words) words = away;
            if (words < next) next = words;
        }
        return next + TimeSpan.FromMilliseconds(20);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Text, whole: true);
}

/// <summary>One timer for everything on the screen that has a limit. Without such a part there is none.</summary>
internal static class ValidityClock
{
    private static readonly HashSet<Validity> Shown = [];
    private static DispatcherTimer? timer;

    public static void Add(Validity part)
    {
        Shown.Add(part);
        part.Refresh();
        Set();
    }

    public static void Remove(Validity part)
    {
        Shown.Remove(part);
        Set();
    }

    /// <summary>The limits may have passed.</summary>
    public static void Look()
    {
        foreach (var part in Shown.ToArray()) part.Refresh();
        Set();
    }

    private static void Set()
    {
        timer?.Stop();
        if (Shown.Count == 0 || Validity.Today is not null) return;
        if (timer is null)
        {
            timer = Clocks.New();
            timer.Tick += (_, _) => Look();
        }
        timer.Interval = Shown.Min(part => part.Next());
        timer.Start();
    }
}
