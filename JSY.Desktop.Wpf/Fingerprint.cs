using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>How two fingerprints fit together.</summary>
public enum FingerprintMatch
{
    /// <summary>There is nothing to compare, or the text is no fingerprint.</summary>
    None,
    Same,
    Different,
    /// <summary>The shorter one fits as far as it goes. That proves nothing yet.</summary>
    Incomplete,
    /// <summary>They were made in different ways, for example SHA-256 and SHA-1, so they can't be compared.</summary>
    OtherKind
}

/// <summary>
/// A long identifier such as the fingerprint of a key, the SHA-256 of a file or the thumbprint of a certificate: in groups of four, whole or short, with a button that copies it.
/// Compare opens a field for the one that the person expects. The groups that differ are marked in both, unless nothing fits. It reads "SHA256:" with base64, and hexadecimal with or without colons.
/// For two values that the application has, use <see cref="FingerprintComparison"/>.
/// </summary>
public sealed class Fingerprint : Border
{
    private readonly FingerprintLine line, pasted = new("") { Visibility = Visibility.Collapsed };
    private readonly Button length = new(), compare = new();
    private readonly TextBox expected = new();
    private readonly StateLabel result = new() { Visibility = Visibility.Collapsed };
    private readonly Field entry;
    private readonly Stack area;
    private bool isShort, canCompare = true, mustCompare;

    /// <param name="kind">What it is, for example "SHA256 fingerprint".</param>
    /// <param name="value">For example "SHA256:…" or hexadecimal numbers. The copy button takes it as it is.</param>
    public Fingerprint(string kind, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        line = new FingerprintLine(kind);
        Fact.SmallLink(length);
        Fact.SmallLink(compare);
        length.Click += (_, _) => IsShort = !IsShort;
        compare.Click += (_, _) => IsComparing = !IsComparing;
        line.SetButtons(length, compare);
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        expected.TextChanged += (_, _) => Check();
        pasted.Kind = Lang.Say("print.pasted");
        entry = new Field(Lang.Say("print.expected"), expected, Lang.Say("print.help"));
        area = new Stack(entry, pasted, result) { Visibility = Visibility.Collapsed };
        Child = new Stack(line, area);
        AutomationProperties.SetName(this, kind);
        Value = value;
        Say();
    }

    /// <summary>The whole value, also while the short form shows.</summary>
    public string Value
    {
        get => line.Value;
        set
        {
            line.Value = value ?? "";
            Check();
        }
    }

    /// <summary>Show only the beginning and the end. The person can ask for the rest.</summary>
    public bool IsShort
    {
        get => isShort;
        set
        {
            if (value && mustCompare) return;
            isShort = value;
            // A comparison needs every group.
            if (value) IsComparing = false;
            line.IsShort = value;
            Say();
        }
    }

    /// <summary>Offer the button that compares. It is there from the start.</summary>
    public bool CanCompare
    {
        get => canCompare;
        set
        {
            canCompare = value;
            if (!value) IsComparing = mustCompare = false;
            Offer();
        }
    }

    /// <summary>
    /// Comparing is the whole job here, for example before somebody trusts a company. The field for the other one is open from the start and stays, so no button shortens, opens or ends anything.
    /// Nothing copies this one either: pasted into the field it would only be compared with itself, and the two would always be the same.
    /// </summary>
    public bool MustCompare
    {
        get => mustCompare;
        set
        {
            if (value) IsShort = false;
            mustCompare = value;
            if (value) IsComparing = true;
            Offer();
        }
    }

    /// <summary>What the other one is in your own words, for example "Found by you". An underscore marks the letter that reaches the field with Alt. From the start it is "The one you expect".</summary>
    public string ExpectedKind
    {
        get => entry.Label;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            entry.Rename(value);
            pasted.Kind = entry.Label;
        }
    }

    /// <summary>The field for the expected one is open.</summary>
    public bool IsComparing
    {
        get => area.Visibility == Visibility.Visible;
        set
        {
            if (IsComparing == value || !value && mustCompare) return;
            if (value && isShort) IsShort = false;
            // The button gets the keyboard back before the field goes away.
            if (!value && area.IsKeyboardFocusWithin && !compare.Focus()) Accessibility.HandOn(this);
            area.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (!value) expected.Clear();
            Say();
            if (value && IsLoaded && !mustCompare) Dispatcher.BeginInvoke(() => expected.Focus());
        }
    }

    /// <summary>What the person entered to compare with.</summary>
    public string Expected { get => expected.Text; set { if (value.Length > 0) IsComparing = true; expected.Text = value; } }

    /// <summary>How the entered one fits.</summary>
    public FingerprintMatch Match { get; private set; }

    /// <summary>The comparison has another result.</summary>
    public event Action? MatchChanged;

    /// <summary>The beginning and the end, for example for a row in a list: "SHA256:Qm3f…x9Zk".</summary>
    public static string Short(string value)
    {
        var print = Print.Read(value);
        string mark = print.IsBase64 ? "SHA256:" : "";
        return print.Body.Length <= 12 ? mark + print.Body : $"{mark}{print.Body[..4]}…{print.Body[^4..]}";
    }

    private void Offer()
    {
        line.CanCopy = pasted.CanCopy = !mustCompare;
        length.Visibility = mustCompare ? Visibility.Collapsed : Visibility.Visible;
        compare.Visibility = canCompare && !mustCompare ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Say()
    {
        length.Content = Lang.Say(isShort ? "print.whole" : "print.short");
        compare.Content = Lang.Say(IsComparing ? "print.close" : "print.compare");
        AutomationProperties.SetName(compare, $"{compare.Content} · {line.Kind}");
        AutomationProperties.SetName(length, $"{length.Content} · {line.Kind}");
    }

    private void Check()
    {
        var difference = Difference.Between(line.Value, expected.Text);
        var before = Match;
        Match = difference.Match;
        line.Mark(difference.Groups);
        bool shows = Match == FingerprintMatch.Different;
        pasted.Value = shows ? expected.Text : "";
        pasted.Mark(difference.Groups);
        pasted.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        (result.Label, result.State) = expected.Text.Trim().Length == 0 ? ("", State.Normal) : difference.Say();
        result.Visibility = result.Label.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Match != before) MatchChanged?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>
/// Two fingerprints that the application has, below each other, for example the server key that was trusted and the one that the server shows now.
/// A few groups that differ are bold, underlined and red in both, and a line below says how many. When nothing fits, it says so without marks.
/// </summary>
public sealed class FingerprintComparison : Border
{
    private readonly FingerprintLine first, second;
    private readonly StateLabel result = new();

    /// <param name="firstKind">What the first one is, for example "Trusted until now".</param>
    /// <param name="secondKind">For example "Shown by the server now".</param>
    public FingerprintComparison(string firstKind, string first, string secondKind, string second)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firstKind);
        ArgumentException.ThrowIfNullOrWhiteSpace(secondKind);
        (this.first, this.second) = (new FingerprintLine(firstKind), new FingerprintLine(secondKind));
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        Child = new Stack(this.first, this.second, result);
        AutomationProperties.SetName(this, $"{firstKind} · {secondKind}");
        (First, Second) = (first, second);
    }

    public string First { get => first.Value; set { first.Value = value ?? ""; Check(); } }
    public string Second { get => second.Value; set { second.Value = value ?? ""; Check(); } }
    public FingerprintMatch Match { get; private set; }

    private void Check()
    {
        var difference = Difference.Between(first.Value, second.Value);
        Match = difference.Match;
        first.Mark(difference.Groups);
        second.Mark(difference.Groups);
        (result.Label, result.State) = difference.Say();
        result.Visibility = result.Label.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>A small name, the groups below and small buttons at the right.</summary>
internal sealed class FingerprintLine : StackPanel
{
    private readonly TextBlock name = Words.Small(""), text = Words.Body("");
    private readonly Cluster buttons = new();
    private readonly CopyButton copy;
    private IReadOnlySet<int> marked = new HashSet<int>();
    private string value = "";
    private bool isShort;

    public FingerprintLine(string kind)
    {
        copy = new CopyButton(kind, () => Value);
        buttons.Children.Add(copy);
        name.Text = kind;
        (text.FontFamily, text.FontSize, text.LineHeight) = (EvenText.Font, 14, 20);
        Children.Add(new Ends(name, buttons));
        Children.Add(text);
    }

    public string Kind { get => name.Said(); set => name.Text = value; }
    public string Value { get => value; set { this.value = value; marked = new HashSet<int>(); Draw(); } }
    public bool IsShort { get => isShort; set { isShort = value; Draw(); } }
    public bool CanCopy { get; set { field = value; Draw(); } } = true;

    public void SetButtons(params Button[] more)
    {
        foreach (var button in more) buttons.Children.Add(button);
    }

    public void Mark(IReadOnlySet<int> groups)
    {
        if (marked.SetEquals(groups)) return;
        marked = groups;
        Draw();
    }

    private void Draw()
    {
        copy.Visibility = CanCopy && value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        text.Inlines.Clear();
        var print = Print.Read(value);
        if (isShort || print.Body.Length == 0)
        {
            text.Text = print.Body.Length == 0 ? value.Trim() : Fingerprint.Short(value);
            return;
        }
        // A line of its own, so the groups of two values stand exactly below each other.
        if (print.Kind.Length > 0) text.Inlines.Add(new Run(print.Kind));
        if (print.Kind.Length > 0) text.Inlines.Add(new LineBreak());
        string[] groups = print.Groups;
        for (int i = 0; i < groups.Length; i++)
        {
            var run = new Run(groups[i]);
            if (marked.Contains(i))
            {
                (run.FontWeight, run.TextDecorations) = (FontWeights.SemiBold, TextDecorations.Underline);
                run.SetResourceReference(TextElement.ForegroundProperty, "negative");
            }
            text.Inlines.Add(run);
            if (i < groups.Length - 1) text.Inlines.Add(new Run(" "));
        }
        AutomationProperties.SetName(text, $"{name.Said()} · {print.Kind} {string.Join(' ', groups)}");
    }
}

/// <summary>A fingerprint as it was written, without signs that say nothing: "SHA-256" and its letters.</summary>
/// <param name="Kind">For example "SHA-256". Empty while the length fits none.</param>
internal sealed partial record Print(string Kind, string Body, bool IsBase64)
{
    public static Print Nothing { get; } = new("", "", false);

    public string[] Groups => [.. Body.Chunk(4).Select(group => new string(group))];

    /// <summary>Base64 of SHA-256 has 43 letters without the sign that fills it up.</summary>
    public bool IsWhole => IsBase64 ? Body.Length == 43 : Kind.Length > 0;

    [GeneratedRegex(@"(?<name>SHA-?(?:1|256|384|512)|MD5)\s*(?:\([^)]*\)|fingerprint)?\s*[:=]\s*(?<rest>\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    [GeneratedRegex(@"^[0-9a-f]{1,}(?:[ :.\-]+[0-9a-f]{1,})*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    [GeneratedRegex(@"^[A-Za-z0-9+/]+=*$", RegexOptions.CultureInvariant)]
    private static partial Regex Letters();

    /// <summary>
    /// Read what people paste: the value alone, a line of ssh-keygen, openssl or sha256sum, or a thumbprint from Windows with its invisible first sign.
    /// </summary>
    /// <param name="beside">The one to compare with. It decides when a beginning could be both kinds of writing.</param>
    public static Print Read(string? text, Print? beside = null)
    {
        string clean = string.Concat((text ?? "").Where(letter => char.GetUnicodeCategory(letter) is not (UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned))
            .Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter)).Trim();
        if (clean.Length == 0) return Nothing;
        string name = "";
        if (Named().Match(clean) is { Success: true } found) (name, clean) = (Plain(found.Groups["name"].Value), found.Groups["rest"].Value.Trim());
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) clean = clean[2..];
        string first = clean.Split(' ')[0];
        // After the value there can be a file or an owner.
        bool alone = first.Length >= 32 && Numbers().IsMatch(first);
        string? numbers = alone ? first : Numbers().IsMatch(clean) ? clean : null;
        bool letters = Letters().IsMatch(first) && (name is "SHA-256" or "" && first.TrimEnd('=').Length == 43 || name == "SHA-256" || first == clean && beside is { IsBase64: true });
        if (numbers is not null)
        {
            string body = string.Concat(numbers.Where(char.IsAsciiHexDigit)).ToUpperInvariant();
            bool separate = numbers.Length > body.Length;
            string kind = body.Length switch { 32 => "MD5", 40 => "SHA-1", 64 => "SHA-256", 96 => "SHA-384", 128 => "SHA-512", _ => "" };
            // "SHA256:" and a few letters is the beginning of base64, unless the other one has numbers.
            if (separate || kind.Length > 0 && (name.Length == 0 || name == kind) || !letters || beside is { IsBase64: false, Body.Length: > 0 })
                return new Print(name.Length > 0 ? name : kind, body, false);
        }
        return letters ? new Print("SHA-256", first.TrimEnd('='), true) : Nothing;
    }

    private static string Plain(string name) => name.ToUpperInvariant().Replace("-", "") is var plain && plain == "MD5" ? plain : "SHA-" + plain[3..];

    /// <summary>The same number in the writing of the other one, when it is whole.</summary>
    public Print Like(Print other)
    {
        if (IsBase64 == other.IsBase64 || Kind != "SHA-256" || Kind != other.Kind) return this;
        if (IsBase64) return Body.Length == 43 && Bytes() is { } bytes ? new Print(Kind, Convert.ToHexString(bytes), false) : this;
        return Body.Length == 64 ? new Print(Kind, Convert.ToBase64String(Convert.FromHexString(Body)).TrimEnd('='), true) : this;
    }

    private byte[]? Bytes()
    {
        byte[] bytes = new byte[32];
        return Convert.TryFromBase64String(Body + "=", bytes, out int length) && length == 32 ? bytes : null;
    }
}

/// <summary>What two fingerprints have in common.</summary>
/// <param name="Groups">The groups to mark. None when nothing fits: marks show where almost equal ones differ.</param>
internal sealed record Difference(FingerprintMatch Match, IReadOnlySet<int> Groups, int Of, Print First, Print Second)
{
    /// <summary>Two whole ones without one equal group, as with any two different keys.</summary>
    public bool IsComplete { get; private init; }

    public static Difference Between(string first, string second)
    {
        var a = Print.Read(first);
        var b = Print.Read(second, a).Like(a);
        Difference End(FingerprintMatch match, params int[] groups) => new(match, groups.ToHashSet(), a.Groups.Length, a, b);
        if (a.Body.Length == 0 || b.Body.Length == 0) return End(FingerprintMatch.None);
        if (a.Body == b.Body) return End(FingerprintMatch.Same);
        if (a.IsBase64 != b.IsBase64) return End(FingerprintMatch.OtherKind);
        // A beginning can have the length of another kind by chance. More than a whole one is no beginning.
        if (a.Body.StartsWith(b.Body, StringComparison.Ordinal) || !a.IsWhole && b.Body.StartsWith(a.Body, StringComparison.Ordinal)) return End(FingerprintMatch.Incomplete);
        if (a.Kind != b.Kind && a.Kind.Length > 0 && b.Kind.Length > 0) return End(FingerprintMatch.OtherKind);
        string[] ours = a.Groups, theirs = b.Groups;
        // Only what both have can differ. A missing end is no difference yet, and more than the whole is one.
        int[] others = [.. Enumerable.Range(0, theirs.Length).Where(i => i >= ours.Length || !(i == theirs.Length - 1 ? ours[i].StartsWith(theirs[i], StringComparison.Ordinal) : ours[i] == theirs[i]))];
        return ours.Length > 1 && theirs.Length >= ours.Length && others.Length == theirs.Length ? End(FingerprintMatch.Different) with { IsComplete = true } : End(FingerprintMatch.Different, others);
    }

    public (string Words, State State) Say() => Match switch
    {
        FingerprintMatch.Same => (Lang.Say("print.same"), State.Active),
        FingerprintMatch.Different when IsComplete => (Lang.Say("print.complete"), State.Error),
        FingerprintMatch.Different => (Lang.Say("print.different", Groups.Count, Math.Max(Of, Second.Groups.Length), Groups.Count == 0 ? 1 : Groups.Min() + 1), State.Error),
        FingerprintMatch.Incomplete => (Lang.Say("print.incomplete", Math.Min(First.Body.Length, Second.Body.Length), Math.Max(First.Body.Length, Second.Body.Length)), State.Caution),
        FingerprintMatch.OtherKind => (First.Kind != Second.Kind && First.Kind.Length > 0 && Second.Kind.Length > 0 ? Lang.Say("print.otherkind", First.Kind, Second.Kind) : Lang.Say("print.otherform"), State.Caution),
        _ => First.Body.Length > 0 && Second.Body.Length == 0 ? (Lang.Say("print.nothing"), State.Caution) : ("", State.Normal)
    };
}
