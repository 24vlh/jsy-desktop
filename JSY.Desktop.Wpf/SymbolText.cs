using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Jsy.Desktop;

/// <summary>
/// The content of a button with a symbol before its words. The words are also the name of the button.
/// An <see cref="AppHeader"/> without enough room shows only the symbol. The words are then in the hint below the pointer,
/// in place of a hint that the button has of its own.
/// A <see cref="State"/> gives it a colour, for example for a warning in the header.
/// </summary>
public sealed class SymbolText : DockPanel
{
    /// <summary>The width of the symbol.</summary>
    internal const double Sign = 18;
    private const double Space = 8, Arrow = 16;
    private readonly Symbol symbol = new() { Width = Sign, Height = Sign, VerticalAlignment = VerticalAlignment.Center };
    private readonly Symbol arrow = new("chevronDown", Arrow) { Margin = new Thickness(Space, 0, -4, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly RunningText words = new() { Margin = new Thickness(Space, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Left };
    private string name = "";
    private string? hint;
    private object? before;
    private bool isShort, hasArrow;
    private State state;

    public SymbolText(string glyph, string text)
    {
        SetDock(arrow, Dock.Right);
        foreach (var part in (UIElement[])[symbol, arrow, words]) Children.Add(part);
        (Glyph, Text) = (glyph, text);
        IsEnabledChanged += (_, _) => Paint();
    }

    public string Glyph { get => symbol.Glyph; set => symbol.Glyph = value; }

    public string Text
    {
        get => words.Said();
        set
        {
            words.Text = value ?? "";
            Describe();
        }
    }

    /// <summary>The colour of the symbol. With Caution and Error the words have it too. Normal has the colour of the button.</summary>
    public State State
    {
        get => state;
        set
        {
            state = value;
            Paint();
        }
    }

    private void Paint()
    {
        string colour = IsEnabled ? Tone.Of(state).Colour : "disabled";
        if (state == State.Normal) symbol.ClearValue(Control.ForegroundProperty);
        else symbol.SetResourceReference(Control.ForegroundProperty, colour);
        if (state is State.Caution or State.Error) words.SetResourceReference(TextBlock.ForegroundProperty, colour);
        else words.ClearValue(TextBlock.ForegroundProperty);
    }

    /// <summary>An arrow after the words, for a button that opens a menu.</summary>
    internal bool HasArrow
    {
        get => hasArrow;
        set
        {
            hasArrow = value;
            Draw();
        }
    }

    /// <summary>The words are never cut, also beside an arrow. Without room they go on in the next line.</summary>
    internal bool IsWhole
    {
        get;
        set
        {
            field = value;
            Draw();
        }
    }

    internal bool IsShort
    {
        get => isShort;
        set
        {
            if (isShort == value) return;
            isShort = value;
            Draw();
            Describe();
        }
    }

    /// <summary>The width of all this in one line, whether the words show now or not.</summary>
    internal double Whole => Sign + Space + Trimmed.Width(words) + (hasArrow ? Space + Arrow - 4 : 0);

    private void Draw()
    {
        // A long name gives way to the arrow.
        (words.TextWrapping, words.TextTrimming) = hasArrow && !IsWhole ? (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis) : (TextWrapping.Wrap, TextTrimming.None);
        words.Visibility = isShort ? Visibility.Collapsed : Visibility.Visible;
        arrow.Visibility = hasArrow && !isShort ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Describe()
    {
        if (Parent is not ButtonBase button) return;
        Accessibility.Name(button, ref name, Text);
        Accessibility.NameAgain(button);
        object now = button.ReadLocalValue(ToolTipProperty);
        // WPF cannot put a bound hint back, so that one stays.
        if (now is Expression) return;
        bool ours = hint is not null && ReferenceEquals(now, hint);
        if (isShort)
        {
            if (!ours) before = now;
            button.ToolTip = hint = Text;
            return;
        }
        // UnsetValue takes the hint away again.
        if (ours) button.SetValue(ToolTipProperty, before);
        (hint, before) = (null, null);
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        Describe();
    }
}
