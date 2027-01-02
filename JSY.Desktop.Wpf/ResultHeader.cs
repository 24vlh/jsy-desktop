using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// What a check found. Unknown is "can't tell", which is never the same as yes or no. NeedsYou has the triangle of the row that waits for the person.
/// Partly is an answer that is half yes and half no.
/// </summary>
public enum Answer { Unknown, Running, Yes, Partly, No, Outdated, NeedsYou }

/// <summary>
/// The answer on top of a page, as the main thing there: a large sign, one sentence, why, a small line and the next step.
/// A new answer is read out. While a check runs, the answer before it stays in view and is muted.
/// Up to three <see cref="Facts"/> keep the parts of an answer apart that must not be mixed up, for example "Known" and "Not known".
/// </summary>
public sealed class ResultHeader : Border
{
    private readonly Symbol sign = new();
    private readonly Spinner ring = new();
    private readonly Grid lead = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock sentence = new(), why = Words.Body(""), note = Words.Small("");
    private readonly Cluster buttons = new();
    private readonly Stack lines = new() { Visibility = Visibility.Collapsed };
    private IReadOnlyList<Fact> facts = [];
    private Answer answer;
    private Command? next, other;
    private bool small, old;
    private string name = "", doing = "", written = "", noted = "";

    public ResultHeader()
    {
        lead.Children.Add(sign);
        lead.Children.Add(ring);
        ring.SetResourceReference(Control.ForegroundProperty, "accent");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(12);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Build();
        Draw();
    }

    /// <summary>
    /// Up to three named lines between the sentence and the buttons, for an answer whose parts must not be mixed up. An ordinary failure needs none: it has its one or two sentences.
    /// What the person can do is a button. Only what must happen outside the application is a line. <see cref="Show"/> takes them too, and leaves them out when it gets none.
    /// </summary>
    public IReadOnlyList<Fact> Facts
    {
        get => facts;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count > 3) throw new ArgumentException("An answer has at most three lines. More belong on the page below it.", nameof(value));
            if (facts.SequenceEqual(value)) return;
            Accessibility.Swap(this, lines, () =>
            {
                lines.Children.Clear();
                facts = [.. value];
                foreach (var fact in facts)
                {
                    fact.IsWhole = true;
                    lines.Children.Add(fact);
                }
                lines.Visibility = facts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            });
            Draw();
        }
    }

    public ResultHeader(Answer answer, string sentence, string why = "", Command? next = null) : this() => Show(answer, sentence, why, next);

    /// <summary>Give the whole answer at once.</summary>
    /// <param name="sentence">The answer in words, for example "This document is valid".</param>
    /// <param name="why">One sentence with the reason.</param>
    /// <param name="next">What helps now, for example "Renew 2 certificates".</param>
    /// <param name="note">A small line, for example when it was checked.</param>
    /// <param name="facts">See <see cref="Facts"/>.</param>
    public void Show(Answer answer, string sentence, string why = "", Command? next = null, Command? other = null, string note = "", IReadOnlyList<Fact>? facts = null)
    {
        Facts = facts ?? [];
        (this.answer, written, this.why.Text, noted, old) = (answer, sentence ?? "", why ?? "", note ?? "", false);
        if (this.next != next || this.other != other)
        {
            (this.next, this.other) = (next, other);
            Offer();
        }
        Draw();
        // The person asked for the check, so only its answer is news.
        if (answer != Answer.Running) Accessibility.Announce(this);
    }

    /// <summary>A check began. The answer before it stays, muted.</summary>
    /// <param name="doing">What is happening, for example "Reading 3 files". Empty says "Checking", or that it checks again when there was an answer.</param>
    public void Run(string doing = "")
    {
        this.doing = doing ?? "";
        old |= answer is not (Answer.Running or Answer.Unknown);
        answer = Answer.Running;
        Draw();
    }

    public Answer Answer
    {
        get => answer;
        set
        {
            if (value == Answer.Running) Run();
            else if (answer != value) Show(value, written, Why, next, other, Note, facts);
        }
    }

    public string Sentence { get => written; set => Show(answer, value, Why, next, other, Note, facts); }
    public string Why { get => why.Said(); set => Show(answer, written, value, next, other, Note, facts); }

    /// <summary>A small line below, for example "Checked today at 14:02".</summary>
    public string Note
    {
        get => noted;
        set
        {
            noted = value ?? "";
            Draw();
        }
    }

    /// <summary>The next step, as the main button. Null shows none.</summary>
    public Command? Next { get => next; set => Show(answer, written, Why, value, other, Note, facts); }

    /// <summary>A second thing to do.</summary>
    public Command? Other { get => other; set => Show(answer, written, Why, next, value, Note, facts); }

    /// <summary>One line above a list, with the sentence and one button, for example "2 certificates need you".</summary>
    public bool IsSmall
    {
        get => small;
        set
        {
            if (small == value) return;
            small = value;
            Build();
            Offer();
            Draw();
        }
    }

    private void Build()
    {
        foreach (var panel in (Panel?[])[lead.Parent as Panel, sentence.Parent as Panel, buttons.Parent as Panel, lines.Parent as Panel]) panel?.Children.Clear();
        double size = small ? 20 : 40;
        (sign.Width, sign.Height, ring.Width, ring.Height) = (size, size, size - 2, size - 2);
        sentence.SetResourceReference(StyleProperty, small ? "SectionText" : "TitleText");
        buttons.Margin = new Thickness(0, small ? 0 : 12, 0, 0);
        lead.Margin = small ? new Thickness(0, 2, 10, 0) : new Thickness(0, 0, 16, 0);
        why.Margin = new Thickness(0, 2, 0, 0);
        note.Margin = new Thickness(0, 6, 0, 0);
        lines.Margin = new Thickness(0, small ? 6 : 12, 0, small ? 4 : 0);
        var row = new DockPanel { Children = { lead } };
        DockPanel.SetDock(lead, Dock.Left);
        if (small)
        {
            row.Children.Add(new StackPanel { Children = { sentence, lines } });
            Child = new Ends(row, buttons);
            Padding = new Thickness(13, 7, 9, 7);
        }
        else
        {
            row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = Stack.Reading, Children = { sentence, why, lines, note, buttons } });
            Child = row;
            Padding = new Thickness(19, 17, 19, 19);
        }
    }

    private void Offer() => Accessibility.Swap(this, buttons, () =>
    {
        buttons.Children.Clear();
        if (next is not null) buttons.Children.Add(next.Button(next.IsDanger ? Look.Danger : small ? Look.Usual : Look.Main));
        if (other is not null && !small) buttons.Children.Add(other.Button());
        foreach (Button button in buttons.Children) button.Margin = default;
    });

    private void Draw()
    {
        bool running = answer == Answer.Running;
        var (key, glyph) = answer switch
        {
            Answer.Yes => ("positive", "check"),
            Answer.No => ("negative", "error"),
            Answer.Partly => ("warning", "partial"),
            Answer.Outdated => ("warning", "expired"),
            Answer.NeedsYou => ("warning", "warning"),
            _ => ("info", "help")
        };
        string state = Lang.Say("answer." + answer.ToString().ToLowerInvariant());
        string work = !running ? "" : doing.Length > 0 ? doing : old ? Lang.Say("answer.again") : state;
        sign.Glyph = glyph;
        sign.SetResourceReference(Control.ForegroundProperty, key);
        (sign.Visibility, ring.Visibility) = running ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        // Without an earlier answer the sentence says what happens. With one, the small line does.
        // The words of work that has no answer before it stand in the sentence already.
        bool says = running && (doing.Length > 0 || old);
        sentence.Text = running && (written.Length == 0 || small && says) ? work : written;
        string line = says && written.Length > 0 && !small ? work : noted;
        // Muted is only an answer from before the check. What the application says about its work now is as clear as everything else.
        foreach (var part in (TextBlock[])[sentence, why]) part.SetResourceReference(TextBlock.ForegroundProperty, running && old ? "text-muted" : "text");
        foreach (var fact in facts) fact.IsMuted = running && old;
        note.Text = line;
        why.Visibility = Seen(why.Text);
        note.Visibility = Seen(line);
        buttons.Visibility = buttons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (running) Tile.Group(this);
        else
        {
            SetResourceReference(BackgroundProperty, key + "-soft");
            SetResourceReference(BorderBrushProperty, key + "-line");
        }
        Accessibility.Name(this, ref name, string.Join(" · ", ((string[])[state, sentence.Said() == state ? "" : sentence.Said(), small ? "" : why.Said(), .. facts.Select(fact => fact.Whole), small ? "" : line]).Where(text => text.Length > 0)));
    }

    private static Visibility Seen(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The border shows only in contrast. Otherwise the soft colour reaches the edge.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        Tile.Fill(this, dc);
        base.OnRender(dc);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
