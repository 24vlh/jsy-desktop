using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// Numbered steps for something that the person does elsewhere, for example in a browser or on a phone.
/// Work that the application does itself is a <see cref="StepList"/>.
/// </summary>
public sealed class Instructions : StackPanel
{
    /// <param name="words">What to do, beginning with a verb.</param>
    /// <param name="detail">A muted second line.</param>
    /// <param name="copy">A line to copy, for example an address or a command.</param>
    /// <param name="what">What that line is, for a screen reader, for example "Address".</param>
    /// <returns>The same instructions, to add the next step.</returns>
    public Instructions Add(string words, string detail = "", string copy = "", string what = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        var text = new StackPanel { Children = { Words.Body(words) } };
        if (!string.IsNullOrEmpty(detail)) text.Children.Add(Words.Small(detail));
        if (!string.IsNullOrEmpty(copy))
        {
            var line = new Tile { Child = new Ends(new TypedLine(copy), new CopyButton(what, () => copy)), Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(11, 5, 11, 5) };
            Tile.Group(line);
            text.Children.Add(line);
        }
        Children.Add(new Region { Child = Numbered(Children.Count + 1, text), Padding = new Thickness(0, 6, 0, 6), Tag = words });
        // Every step says how many there are.
        for (int i = 0; i < Children.Count; i++) AutomationProperties.SetName(Children[i], Lang.Say("instructions.step", i + 1, Children.Count) + " · " + ((Region)Children[i]).Tag);
        return this;
    }

    /// <summary>A number beside its words. All words begin at the same place, also from step 10 on.</summary>
    internal static DockPanel Numbered(int number, UIElement words)
    {
        var sign = new StepNumber(number) { Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(sign, Dock.Left);
        return new DockPanel { Children = { sign, words } };
    }
}

/// <summary>The number of a step in a round mark. The element around it has the words for a screen reader.</summary>
internal sealed class StepNumber : Border
{
    private readonly TextBlock text = Words.Small("");

    public StepNumber(int number)
    {
        (Width, Height, CornerRadius, BorderThickness) = (22, 22, new CornerRadius(11), new Thickness(1));
        (text.Text, text.FontWeight, text.HorizontalAlignment, text.TextWrapping) = (number.ToString(Lang.Culture), FontWeights.SemiBold, HorizontalAlignment.Center, TextWrapping.NoWrap);
        Child = text;
        SetResourceReference(BorderBrushProperty, "outline");
        Mark(StepMark.Usual);
    }

    public void Mark(StepMark mark)
    {
        SetResourceReference(BackgroundProperty, mark switch { StepMark.Now => "accent", StepMark.Later => "surface-soft", _ => "accent-soft" });
        text.SetResourceReference(TextBlock.ForegroundProperty, mark switch { StepMark.Now => "on-accent", StepMark.Later => "text-muted", _ => "accent" });
    }
}

internal enum StepMark { Usual, Now, Later }

/// <summary>A border with a name for a screen reader.</summary>
internal sealed class Region : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
