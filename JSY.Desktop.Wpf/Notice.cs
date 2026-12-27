using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

public enum Outcome { Information, Verified, Warning, Failure, Partial, Cancelled, Unknown }

/// <summary>
/// Feedback with a readable outcome, symbol and wrapping message. A title, buttons, the exact error and a dismiss button are optional.
/// A <see cref="NoticeBar"/> holds the notices of a page. A notice that changes in place is read out again.
/// </summary>
public sealed class Notice : Border
{
    private readonly Symbol icon = new() { Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Spinner ring = new() { Width = 18, Height = 18, Margin = new Thickness(1, 3, 11, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly TextBlock heading = Words.Body("");
    private readonly TextBlock body = Words.Body("");
    private readonly Cluster buttons = new() { Margin = new Thickness(0, 9, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button more = new();
    private readonly TextBox exact = new() { IsReadOnly = true, IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap, MaxHeight = 160, Margin = new Thickness(0, 8, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private readonly StackPanel content = new();
    private readonly Button dismiss = new()
    {
        Content = new Symbol("close", 16), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, -8, -10, -8)
    };
    private WeakReference<IInputElement>? origin;
    private string name = "", details = "";
    private DispatcherTimer? clock;

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(Notice), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty OutcomeProperty = DependencyProperty.Register(
        nameof(Outcome), typeof(Outcome), typeof(Notice), new PropertyMetadata(Outcome.Information, Changed));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(Notice), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(
        nameof(Action), typeof(Button), typeof(Notice), new PropertyMetadata(null, ActionChanged));
    public static readonly DependencyProperty OtherActionProperty = DependencyProperty.Register(
        nameof(OtherAction), typeof(Button), typeof(Notice), new PropertyMetadata(null, ActionChanged));
    public static readonly DependencyProperty CanDismissProperty = DependencyProperty.Register(
        nameof(CanDismiss), typeof(bool), typeof(Notice), new PropertyMetadata(false, (d, _) => ((Notice)d).Offer()));

    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public Outcome Outcome { get => (Outcome)GetValue(OutcomeProperty); set => SetValue(OutcomeProperty, value); }

    /// <summary>A short heading above the message. Leave it empty for a single line of feedback.</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The button that answers the notice, such as Try again. The host owns what it does.</summary>
    public Button? Action { get => (Button?)GetValue(ActionProperty); set => SetValue(ActionProperty, value); }

    /// <summary>Another way on, after the first button.</summary>
    public Button? OtherAction { get => (Button?)GetValue(OtherActionProperty); set => SetValue(OtherActionProperty, value); }

    /// <summary>The exact words of an error, for someone who helps. They show on request and can be copied. Empty offers nothing.</summary>
    public string Details
    {
        get => details;
        set
        {
            details = value ?? "";
            exact.Text = details;
            if (details.Length == 0) exact.Visibility = Visibility.Collapsed;
            Offer();
        }
    }

    /// <summary>
    /// How long a result stays, for example one with Undo. It does not go while the pointer or the keyboard is on it, nor while a screen reader is used.
    /// Null stays until it is dismissed. A warning or a failure should stay.
    /// </summary>
    public TimeSpan? Lasts { get; set { field = value; Count(); } }

    /// <summary>A short wait without a known amount: a turning ring in place of the sign. A longer one is a <see cref="Job"/> with a <see cref="JobView"/>.</summary>
    public bool IsRunning
    {
        get;
        set
        {
            field = value;
            icon.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            ring.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>Show a button that hides the notice. Set Visibility to show it again.</summary>
    public bool CanDismiss { get => (bool)GetValue(CanDismissProperty); set => SetValue(CanDismissProperty, value); }

    /// <summary>The words that a screen reader says before the message.</summary>
    private static string Said(Outcome outcome) => Lang.Say("notice." + outcome.ToString().ToLowerInvariant());

    /// <summary>The person dismissed the notice. It is already hidden.</summary>
    public event EventHandler? Dismissed;

    /// <summary>It appeared, went away or has another weight.</summary>
    internal event Action? Moved;

    public Notice()
    {
        Padding = new Thickness(12, 10, 14, 10);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(2);
        Margin = new Thickness(0, 6, 0, 6);
        heading.FontWeight = FontWeights.SemiBold;
        content.Children.Add(heading);
        content.Children.Add(body);
        content.Children.Add(buttons);
        content.Children.Add(exact);
        more.SetResourceReference(StyleProperty, "Link");
        more.Click += (_, _) =>
        {
            exact.Visibility = exact.IsVisible ? Visibility.Collapsed : Visibility.Visible;
            Offer();
        };
        AutomationProperties.SetName(exact, Lang.Say("notice.exact"));
        dismiss.SetResourceReference(StyleProperty, "JsyBareButton");
        AutomationProperties.SetName(dismiss, Lang.Say("notice.dismiss"));
        ContextHelp.Set(dismiss, Lang.Say("notice.dismiss"));
        dismiss.Click += (_, _) =>
        {
            SetCurrentValue(VisibilityProperty, Visibility.Collapsed);
            Dismissed?.Invoke(this, EventArgs.Empty);
        };
        DockPanel.SetDock(dismiss, Dock.Right);
        ring.SetResourceReference(Control.ForegroundProperty, "accent");
        Child = new DockPanel { Children = { icon, ring, dismiss, content } };
        GotKeyboardFocus += (_, e) =>
        {
            // Remember where the person came from, so that dismissing can take them back.
            if (e.OldFocus is null || e.OldFocus is Visual old && IsAncestorOf(old)) return;
            origin = new WeakReference<IInputElement>(e.OldFocus);
        };
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Offer();
        Refresh();
    }

    /// <summary>The border shows only in contrast. Otherwise the soft colour reaches the edge.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        Tile.Fill(this, dc);
        base.OnRender(dc);
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((Notice)d).Refresh();

    private static void ActionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var notice = (Notice)d;
        if (e.OldValue is Button { IsKeyboardFocusWithin: true }) Accessibility.Rest(notice);
        notice.Offer();
    }

    private void Offer()
    {
        dismiss.Visibility = CanDismiss ? Visibility.Visible : Visibility.Collapsed;
        more.Content = Lang.Say(exact.Visibility == Visibility.Visible ? "notice.hide" : "notice.show");
        Button[] wanted = [.. new[] { Action, OtherAction, details.Length > 0 ? more : null }.OfType<Button>()];
        if (!wanted.SequenceEqual(buttons.Children.Cast<Button>()))
        {
            // Only what is no longer wanted leaves, so the others keep the keyboard.
            foreach (var old in buttons.Children.Cast<Button>().Except(wanted).ToArray()) buttons.Children.Remove(old);
            for (int i = 0; i < wanted.Length; i++)
                if (i >= buttons.Children.Count || buttons.Children[i] != wanted[i])
                {
                    buttons.Children.Remove(wanted[i]);
                    buttons.Children.Insert(i, wanted[i]);
                }
        }
        buttons.Visibility = wanted.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Begin the time again that the notice stays.</summary>
    private void Count()
    {
        clock?.Stop();
        clock = null;
        if (Lasts is not { } time || !IsVisible) return;
        clock = Clocks.New(time);
        clock.Tick += (_, _) =>
        {
            // Someone who reads it or is on the way to its button keeps it, and then has the whole time once more.
            if (IsMouseOver || IsKeyboardFocusWithin || AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
            clock?.Stop();
            SetCurrentValue(VisibilityProperty, Visibility.Collapsed);
            Dismissed?.Invoke(this, EventArgs.Empty);
        };
        clock.Start();
    }

    /// <summary>Take the person back to where they were, or on to the next control when that is gone.</summary>
    private void ReturnFocus()
    {
        if (origin is not null && origin.TryGetTarget(out var before) &&
            before is UIElement { IsVisible: true } and not Window && before.Focus()) return;
        Accessibility.FocusPast(this);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.Property == VisibilityProperty && e.NewValue is not Visibility.Visible && IsKeyboardFocusWithin) ReturnFocus();
        base.OnPropertyChanged(e);
        // Only the notice itself appearing is news. Returning to a page that already shows it is not.
        if (e.Property == VisibilityProperty && e.NewValue is Visibility.Visible) Accessibility.Announce(this);
        if (e.Property == VisibilityProperty) Moved?.Invoke();
        if (e.Property == IsVisibleProperty) Count();
    }

    /// <summary>What needs the person most stands first.</summary>
    internal int Weight => Outcome switch { Outcome.Failure => 0, Outcome.Unknown => 1, Outcome.Warning => 2, Outcome.Partial => 3, _ => 4 };

    private void Refresh()
    {
        var (key, glyph) = Outcome switch
        {
            Outcome.Verified => ("positive", "check"),
            Outcome.Warning => ("warning", "warning"),
            Outcome.Partial => ("warning", "partial"),
            Outcome.Failure => ("negative", "error"),
            Outcome.Unknown => ("warning", "help"),
            Outcome.Cancelled => ("text-muted", "cancel"),
            _ => ("info", "information")
        };
        SetResourceReference(BorderBrushProperty, key == "text-muted" ? "quiet-line" : key + "-line");
        SetResourceReference(BackgroundProperty, key == "text-muted" ? "surface" : key + "-soft");
        icon.SetResourceReference(Control.ForegroundProperty, key);
        heading.SetResourceReference(TextBlock.ForegroundProperty, "text");
        body.SetResourceReference(TextBlock.ForegroundProperty, "text");
        icon.Glyph = glyph;
        heading.Text = Title;
        body.Text = Message;
        heading.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
        body.Visibility = string.IsNullOrEmpty(Message) && !string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { Said(Outcome), Title, Message }.Where(part => !string.IsNullOrEmpty(part))));
        Accessibility.Announce(this);
        Moved?.Invoke();
        Count();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
