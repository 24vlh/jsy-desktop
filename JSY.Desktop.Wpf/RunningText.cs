using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Jsy.Desktop;

/// <summary>
/// Words that go on in the next line. WPF parts a Windows path before a backslash, so "D:" would stand at the end of one line and "\Code" at the start of the next.
/// Here a path is parted only after its slash. It also parts after every hyphen, and Romanian joins its short words with one, so "oprește-" would end a line and "l" begin the next. Such a word stays whole.
/// A text block of WPF decides about its lines alone, so the text itself says where: two signs without a width stand around each slash.
/// Whoever reads the words back, such as a screen reader, gets them without these signs, see <see cref="Reading.Said"/>.
/// </summary>
internal sealed class RunningText : TextBlock
{
    private const char Together = '\ufeff', MayPart = '\u200b';

    static RunningText()
    {
        var usual = TextProperty.GetMetadata(typeof(TextBlock)).CoerceValueCallback;
        // The signs come first. WPF compares the new words with the ones that show, to know whether marks and links of the words before have to go.
        TextProperty.OverrideMetadata(typeof(RunningText), new FrameworkPropertyMetadata(null, (block, value) =>
        {
            string held = Hold((string?)value ?? "");
            return usual?.Invoke(block, held) ?? held;
        }));
    }

    /// <summary>The words with their places for a new line. For text that is built from runs or stands in a label.</summary>
    public static string Hold(string text)
    {
        if (text.Contains(MayPart)) return text;
        if (text.Contains('-')) text = HoldShort(text);
        if (!text.Contains('\\')) return text;
        var held = new StringBuilder(text.Length + 16);
        string[] words = text.Split(' ');
        for (int at = 0; at < words.Length; at++)
        {
            string word = words[at];
            if (at > 0) held.Append(' ');
            bool path = IsPath(word);
            for (int i = 0; i < word.Length; i++)
            {
                bool slash = path && word[i] == '\\';
                if (slash && i > 0) held.Append(Together);
                held.Append(word[i]);
                if (slash && i + 1 < word.Length && word[i + 1] != '\\') held.Append(MayPart);
            }
        }
        return held.ToString();
    }

    /// <summary>
    /// "oprește-l", "într-un" or "e-mail": a hyphen between two letters, with at most two of them on one side. A longer pair and a name such as "wsl-manager" may part there.
    /// </summary>
    private static string HoldShort(string text) => Short.Joined.Replace(text, "$0" + Together);

    /// <summary>Only a text with a hyphen needs this, so only such a one pays for it.</summary>
    private static class Short
    {
        public static readonly Regex Joined = new(@"(?<=(?<!\p{L})\p{L}{1,2})-(?=\p{L})|(?<=\p{L})-(?=\p{L}{1,2}(?!\p{L}))");
    }

    /// <summary>A link with these words. A screen reader gets them without the signs.</summary>
    public static Hyperlink Link(string words)
    {
        var link = new Hyperlink(new Run(Hold(words)));
        AutomationProperties.SetName(link, words);
        return link;
    }

    /// <summary>The signs for the lines are in these words. In a name, a comparison or a copy they are a mistake.</summary>
    public static bool HasSigns(string text) => text.Contains(Together) || text.Contains(MayPart);

    /// <summary>The words without the signs for the lines.</summary>
    public static string Plain(string text) => HasSigns(text) ? text.Replace(Together.ToString(), "").Replace(MayPart.ToString(), "") : text;

    /// <summary>This word belongs to a path of Windows. In a command a backslash can mean something else, as in '[boot]\nsystemd=true\n', and that is no place between two folders.</summary>
    public static bool IsPath(string word) => word.Contains('\\') &&
        (word.Contains(@":\", StringComparison.Ordinal) || word.StartsWith(@"\\", StringComparison.Ordinal) || word.AsSpan().IndexOfAny("'\"=$") < 0);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(RunningText owner) : TextBlockAutomationPeer(owner)
    {
        protected override string GetNameCore() => Plain(base.GetNameCore());
    }
}

/// <summary>The words of a label, with the letter that reaches its input with Alt. Its lines begin as in <see cref="RunningText"/>, and a screen reader gets the words without the signs for them.</summary>
internal sealed class LabelText : AccessText
{
    public LabelText(string label)
    {
        Label = label;
        (TextWrapping, FontWeight, LineHeight, LineStackingStrategy) = (TextWrapping.Wrap, FontWeights.SemiBold, 24, LineStackingStrategy.BlockLineHeight);
    }

    /// <summary>The words with the underscore before that letter.</summary>
    public string Label { set => Text = RunningText.Hold(value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>WPF shows the text block inside as a text of its own, with the signs in its name. This takes its place.</summary>
    private sealed class Peer(LabelText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetNameCore() => Field.Plain(RunningText.Plain(((LabelText)Owner).Text));
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(TextBlock);
        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}

internal static class Reading
{
    /// <summary>What a text block says, for a name, a comparison or a copy.</summary>
    public static string Said(this TextBlock text) => RunningText.Plain(text.Text);
}

/// <summary>A line to type or to copy. It parts between its words. Only a word that is wider than the line is parted inside, so nobody types a half one.</summary>
internal sealed class TypedLine : Decorator
{
    private readonly TextBlock words = Words.Dress(new TextBlock(), "SmallText", muted: false);
    private readonly string line;

    public TypedLine(string line)
    {
        this.line = line;
        // Every sign as wide as the others, so that quotes and spaces can be told apart while typing.
        (words.FontFamily, words.FontSize, words.LineHeight) = (EvenText.Font, 14, 20);
        AutomationProperties.SetName(words, line);
        Child = words;
    }

    protected override Size MeasureOverride(Size available)
    {
        words.Text = LineText.Flow(words, line, available.Width);
        return base.MeasureOverride(available);
    }
}
