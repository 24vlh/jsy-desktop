using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>One certificate in a <see cref="TrustChain"/>.</summary>
/// <param name="Title">Its name.</param>
/// <param name="Until">The end of its validity, or null when that is unknown.</param>
public sealed record TrustLink(string Title, DateTime? From = null, DateTime? Until = null)
{
    /// <summary>What it is. Without it the first is the root, the last your own and the others are issuers.</summary>
    public string Role { get; init; } = "";

    /// <summary>Why it can't be trusted, in a sentence, for example "Its signature was not made by the certificate above it." Empty when all is well. An end that has passed needs no words.</summary>
    public string Problem { get; init; } = "";

    /// <summary>What a press on it does, for example open its details.</summary>
    public Action? Open { get; init; }
}

/// <summary>
/// Who vouches for whom: the root, the issuers and the own certificate below each other with a line between them, each with its validity and its details on a press.
/// The first broken one is marked and says why. Above stands who trusts the root.
/// </summary>
public sealed class TrustChain : Border
{
    private sealed record Row(TrustLink Link, Validity Validity, Symbol Sign, TextBlock Reason, Border? Line);

    private readonly StackPanel rows = new();
    private readonly PanelLine trust = new("warning", Lang.Say("trust.nobody")) { Visibility = Visibility.Collapsed };
    private readonly List<Row> shown = [];
    private string? trustedBy;
    private string name = "";

    /// <param name="links">From the root down to the own certificate.</param>
    public TrustChain(params IEnumerable<TrustLink> links)
    {
        Child = new Stack(trust, rows);
        SetLinks(links);
    }

    /// <summary>Who trusts it, for example "Windows" or "this pair of computers". Empty says that nobody does. Null, the usual, shows no such line.</summary>
    public string? TrustedBy
    {
        get => trustedBy;
        set
        {
            trustedBy = value;
            trust.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
            if (value is not null) (trust.Glyph, trust.Title) = value.Length > 0 ? ("shield", Lang.Say("trust.by", value)) : ("warning", Lang.Say("trust.nobody"));
            Mark();
        }
    }

    public IReadOnlyList<TrustLink> Links => [.. shown.Select(row => row.Link)];

    /// <summary>The first link that is broken, or null.</summary>
    public TrustLink? Broken => shown.Find(IsBroken)?.Link;

    /// <summary>Show another chain in this place.</summary>
    public void SetLinks(IEnumerable<TrustLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        bool held = rows.IsKeyboardFocusWithin;
        foreach (var row in shown) row.Validity.StateChanged -= Mark;
        shown.Clear();
        rows.Children.Clear();
        TrustLink[] all = [.. links];
        for (int i = 0; i < all.Length; i++) Add(all[i], i == 0 && all.Length > 1 ? "trust.root" : i == all.Length - 1 ? "trust.own" : "trust.issuer", i < all.Length - 1);
        Mark();
        if (held && !Accessibility.Holds(this)) Accessibility.HandOn(this);
    }

    private void Add(TrustLink link, string role, bool hasLine)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(link.Title);
        string detail = link.Role.Length > 0 ? link.Role : Lang.Say(role);
        var validity = new Validity(link.From, link.Until) { IsSmall = true };
        validity.StateChanged += Mark;
        // The line runs from this sign to the next one.
        double top = link.Open is null ? 6 : 8;
        var line = hasLine ? new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(9, top + 23, 0, 3 - top) } : null;
        var sign = new Symbol();
        FrameworkElement body;
        if (link.Open is { } open)
        {
            var button = new LineButton("", link.Title, detail, validity);
            button.Click += (_, _) => open();
            body = button;
        }
        else body = new PanelLine("", link.Title, detail, validity);
        var reason = Words.Small("");
        reason.Margin = new Thickness(0, 0, 0, 6);
        reason.SetResourceReference(TextBlock.ForegroundProperty, "negative");
        var words = new StackPanel { Children = { body, reason } };
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(34) }, new ColumnDefinition() }, Children = { sign, words } };
        (sign.VerticalAlignment, sign.HorizontalAlignment, sign.Margin) = (VerticalAlignment.Top, HorizontalAlignment.Left, new Thickness(0, top, 0, 0));
        if (line is not null) grid.Children.Add(line);
        Grid.SetColumn(words, 1);
        rows.Children.Add(grid);
        shown.Add(new Row(link, validity, sign, reason, line));
    }

    private static bool IsBroken(Row row) => row.Link.Problem.Length > 0 || row.Validity.State is ValidityState.Expired or ValidityState.NotYet;

    private void Mark()
    {
        int broken = shown.FindIndex(IsBroken);
        // Who trusts the root says nothing good about a chain that is broken below it.
        trust.State = trustedBy is { Length: 0 } ? State.Caution : broken < 0 ? State.Active : State.Normal;
        for (int i = 0; i < shown.Count; i++)
        {
            var row = shown[i];
            bool here = i == broken;
            // What stands below a broken one can't be trusted either, whatever its own state is.
            bool below = broken >= 0 && i > broken;
            row.Sign.Glyph = here ? "error" : below ? "unknownHost" : "certificate";
            row.Sign.SetResourceReference(Control.ForegroundProperty, here ? "negative" : below ? "text-muted" : "positive");
            row.Line?.SetResourceReference(BackgroundProperty, broken >= 0 && i + 1 >= broken ? "border-strong" : "positive");
            row.Reason.Text = here ? Why(row) : "";
            row.Reason.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
        }
        var parts = new List<string> { Lang.Count("trust.count", shown.Count) };
        if (trustedBy is not null) parts.Add(trust.Title);
        if (broken >= 0) parts.Add($"{shown[broken].Link.Title}: {Why(shown[broken])}");
        Accessibility.Name(this, ref name, string.Join(" · ", parts));
    }

    private string Why(Row row)
    {
        string why = row.Link.Problem.Length > 0 ? row.Link.Problem : Lang.Say(row.Validity.State == ValidityState.Expired ? "trust.expired" : "trust.notyet");
        return row == shown[^1] ? why : why + " " + Lang.Say("trust.below");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
