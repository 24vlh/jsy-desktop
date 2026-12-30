using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Jsy.Desktop;

/// <summary>
/// Words in a row of a list. A name is what the person knows a thing by, so it goes on in the next line and is never cut.
/// A path stays in one line. Without room, folders in its middle give way to dots, and the pointer and a screen reader get all of it.
/// An address or a path among other words goes to the next line as a whole. One that is wider than the line is parted after a sign of its own, never inside a word that would fit.
/// </summary>
internal sealed class LineText : Decorator
{
    private const string Dots = "…";
    private readonly TextBlock words;
    private readonly Run linked = new(), rest = new();
    private Hyperlink? link;
    private string head = "", tail = "", text = "", linkText = "";
    private (string, string, double, double)? fitted;
    private (string Text, double Size, double Width)? longest;

    /// <param name="style">The key of a text style, for example "BodyText".</param>
    public LineText(string style, bool muted = false, bool strong = false)
    {
        words = Words.Dress(new TextBlock(), style, muted);
        if (strong) words.FontWeight = FontWeights.SemiBold;
        words.MouseEnter += (_, _) => words.ToolTip = IsShorter ? head + tail : null;
        Child = words;
    }

    /// <summary>All the words, also those that have no room at the moment. With a link they stand after it.</summary>
    public string Whole
    {
        get => text;
        set
        {
            if (text == (value ?? "")) return;
            text = value ?? "";
            Draw();
        }
    }

    /// <summary>A part of the path does not show.</summary>
    public bool IsShorter { get; private set; }

    /// <summary>The width that its longest word needs to stay in one piece.</summary>
    public double Longest
    {
        get
        {
            if (longest is { } known && known.Text == text && known.Size == words.FontSize) return known.Width;
            // A line can also end after one of the signs. WPF can round the room of a text down.
            double width = string.Concat(text.Select(letter => Signs.Contains(letter) ? letter + " " : letter.ToString())).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => Trimmed.Width(words, word) + 1).DefaultIfEmpty().Max();
            longest = (text, words.FontSize, width);
            return width;
        }
    }

    /// <summary>Begin with a link. An empty text removes it.</summary>
    /// <param name="name">What a screen reader calls the link.</param>
    public void SetLink(string text, string name, Action pressed)
    {
        linkText = text;
        if (link is null)
        {
            link = new Hyperlink(linked);
            link.Click += (_, _) => pressed();
        }
        AutomationProperties.SetName(link, name.Length > 0 ? name : text);
        Draw();
    }

    private bool IsLinked => link is not null && linkText.Length > 0;

    private void Draw()
    {
        (head, tail) = IsLinked ? (linkText, text.Length > 0 ? " " + text : "") : IsPath(text) ? (text, "") : ("", text);
        fitted = null;
        if (link is { IsKeyboardFocused: true } && !IsLinked) Accessibility.HandOn(this);
        // The link stays the same one, so the keyboard stays on it while the record changes.
        if (IsLinked && words.Inlines.FirstInline != link)
        {
            words.Inlines.Clear();
            words.Inlines.Add(link!);
            words.Inlines.Add(rest);
        }
        Show(head, tail);
        // With a link, a shortened path or lines of its own, the text of the block is not what it says.
        AutomationProperties.SetName(words, head + tail);
        Visibility = head.Length + tail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InvalidateMeasure();
    }

    private void Show(string first, string second)
    {
        IsShorter = first.Length != head.Length;
        if (IsLinked) (linked.Text, rest.Text) = (first, second);
        else words.Text = first + second;
    }

    protected override Size MeasureOverride(Size available)
    {
        if (fitted != (head, tail, available.Width, words.FontSize))
        {
            if (IsPath(head)) Show(Fit(available.Width), tail);
            else if (!IsLinked) Show("", Flow(words, tail, available.Width));
            fitted = (head, tail, available.Width, words.FontSize);
        }
        return base.MeasureOverride(available);
    }

    private const string Signs = @"@./\-";

    /// <summary>The words in lines of their own, when an address or a path among them would be parted. WPF knows only places for a new line that a language has.</summary>
    internal static string Flow(TextBlock words, string text, double room)
    {
        // WPF can round the room of a text down.
        bool Fits(string line) => Trimmed.Width(words, line) <= room - 1;
        string[] parts = text.Split(' ');
        if (double.IsInfinity(room) || !parts.Any(part => part.Length > 2 && part.AsSpan(1, part.Length - 2).IndexOfAny(Signs) >= 0) || Fits(text)) return text;
        var lines = new List<string>();
        string line = "";
        foreach (string part in parts)
        {
            string longer = line.Length == 0 ? part : line + " " + part, rest = part;
            if (Fits(longer))
            {
                line = longer;
                continue;
            }
            if (line.Length > 0) lines.Add(line);
            for (int at; !Fits(rest) && (at = Cut(rest, Fits)) > 0; rest = rest[at..]) lines.Add(rest[..at]);
            line = rest;
        }
        lines.Add(line);
        return string.Join('\n', lines);
    }

    /// <summary>Where a word that is wider than the line goes on in the next one: after its last sign that has room, a path only after its slash.
    /// A backslash that belongs to no path begins something, as in "one\ntwo", so it goes along to the next line. Without any place it is as much as fits.</summary>
    private static int Cut(string word, Func<string, bool> fits)
    {
        bool path = RunningText.IsPath(word);
        string signs = path ? "\\" : word.Contains('\\') ? "@./-" : Signs;
        int letters = 0;
        for (int at = word.Length - 1; at > 0; at--)
        {
            if (char.IsLowSurrogate(word[at]) || !fits(word[..at])) continue;
            if (letters == 0) letters = at;
            // Two signs beside each other, as in "https://", stay together.
            if (signs.Contains(word[at - 1]) && !signs.Contains(word[at]) || !path && word[at] == '\\' && word[at - 1] != '\\') return at;
        }
        return letters;
    }

    /// <summary>The longest form of the path that fits with the words after it. When there is none, those words go to the next line.</summary>
    private string Fit(double room)
    {
        // WPF can round the room of a text down.
        bool Fits(string line) => Trimmed.Width(words, line) <= room - 1;
        if (double.IsInfinity(room) || Fits(head + tail)) return head;
        var (root, names) = Parts(head);
        string? Shorter(string after)
        {
            for (int gone = 1; gone < names.Length; gone++)
            {
                string shorter = root + Dots + Separator(head) + string.Join(Separator(head), names[gone..]);
                if (Fits(shorter + after)) return shorter;
            }
            return null;
        }
        if (Shorter(tail) is { } together) return together;
        if (tail.Length > 0 && Fits(head)) return head;
        if (tail.Length > 0 && Shorter("") is { } alone) return alone;
        string last = names[^1];
        // The last name says more than the computer and its share. A drive is short and stays.
        if (root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            root = @"\\";
            if (Fits(root + Dots + '\\' + last)) return root + Dots + '\\' + last;
        }
        // Not even the last name has room. Its end tells more than its beginning, which many names share.
        int least = 1, most = Math.Max(1, last.Length - 4);
        while (least < most)
        {
            int half = (least + most) / 2;
            if (Fits(root + Dots + last[half..])) most = half;
            else least = half + 1;
        }
        if (least < last.Length && char.IsLowSurrogate(last[least])) least++;
        return root + Dots + last[Math.Min(least, last.Length)..];
    }

    /// <summary>A text that begins like a full path of Windows, of the network or of Linux.</summary>
    internal static bool IsPath(string text) => text.Length > 2 &&
        (char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] is '\\' or '/' || text[0] == '\\' && text[1] == '\\' || text[0] == '/' && text[1] is not ('/' or ' ') || text.StartsWith("~/", StringComparison.Ordinal));

    private static char Separator(string path) => path.Contains('\\') ? '\\' : '/';

    /// <summary>What says where the path begins, such as the drive or the computer with its share, and the names after it.</summary>
    private static (string Root, string[] Names) Parts(string path)
    {
        char separator = Separator(path);
        int start = path[0] == '\\' ? After(path, separator, After(path, separator, 2)) : path[0] == '/' ? 1 : path.IndexOf(separator) + 1;
        string end = path.EndsWith(separator) && path.Length > start ? separator.ToString() : "";
        string[] names = path[start..].TrimEnd(separator).Split(separator);
        names[^1] += end;
        return (path[..start], names);
    }

    private static int After(string path, char separator, int from) => path.IndexOf(separator, Math.Min(from, path.Length)) is >= 0 and var at ? at + 1 : path.Length;
}
