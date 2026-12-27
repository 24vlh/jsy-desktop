using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jsy.Desktop;

public enum State { Normal, Active, Caution, Error, Inactive }

/// <summary>
/// A state in one line: a symbol and words. Only Caution and Error give the words a colour. Label, state and symbol can change in place.
/// Set AutomationProperties.LiveSetting to have changes announced.
/// </summary>
public sealed class StateLabel : Border
{
    private readonly Symbol symbol = new() { Width = 18, Height = 18, Margin = new Thickness(0, 3, 8, 3), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock text = Words.Body("");
    private string name = "";

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(StateLabel), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(State), typeof(StateLabel), new PropertyMetadata(State.Normal, Changed));
    public static readonly DependencyProperty SymbolNameProperty = DependencyProperty.Register(
        nameof(SymbolName), typeof(string), typeof(StateLabel), new PropertyMetadata(null, Changed));

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public State State { get => (State)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    /// <summary>A specific symbol in place of the one that belongs to the state.</summary>
    public string? SymbolName { get => (string?)GetValue(SymbolNameProperty); set => SetValue(SymbolNameProperty, value); }

    public StateLabel()
    {
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
        Child = new DockPanel { Children = { symbol, text } };
        Refresh();
    }

    public StateLabel(string label, State state = State.Normal) : this(label, state, null) { }

    /// <summary>Optionally identify the state with a specific symbol. The label remains informational.</summary>
    public StateLabel(string label, State state, string? symbolName) : this()
    {
        Label = label;
        State = state;
        SymbolName = symbolName;
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((StateLabel)d).Refresh();

    private void Refresh()
    {
        var (key, glyph) = Tone.Of(State);
        symbol.Glyph = SymbolName ?? glyph;
        symbol.SetResourceReference(Control.ForegroundProperty, key);
        text.Text = Label;
        text.SetResourceReference(TextBlock.ForegroundProperty, Tone.Words(State));
        Accessibility.Name(this, ref name, Label ?? "");
        Accessibility.Announce(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Text, whole: true);
}
