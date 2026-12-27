using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// The search field above a list: a magnifier, a hint while it is empty and a cross that clears it.
/// Escape clears the text first. Only the next Escape goes on, for example to close the side panel.
/// </summary>
public sealed class SearchField : TextBox
{
    private Button? clear;

    /// <summary>The width that a <see cref="ListPage"/> gives to the search in its tools.</summary>
    private static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(double), typeof(SearchField),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.Inherits, (d, _) => (d as SearchField)?.Fit()));

    /// <summary>In a row with buttons the field becomes this narrow before the buttons go to the next line.</summary>
    internal const double Least = 210;

    internal static void SetRoom(UIElement tools, double width) => tools.SetValue(RoomProperty, width);

    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(SearchField), new PropertyMetadata("", (d, e) => ((SearchField)d).Rename((string)e.OldValue, (string)e.NewValue)));
    public static readonly DependencyProperty ClearTextProperty = DependencyProperty.Register(
        nameof(ClearText), typeof(string), typeof(SearchField), new PropertyMetadata(null, (d, _) => ((SearchField)d).Describe()));

    /// <summary>What the search looks through, for example "Search disks". It is also the name for a screen reader.</summary>
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <summary>What a screen reader calls the cross.</summary>
    public string ClearText { get => (string?)GetValue(ClearTextProperty) ?? Lang.Say("search.clear"); set => SetValue(ClearTextProperty, value); }

    /// <summary>
    /// Every word that the person typed is in one of these texts. Capital letters and accents make no difference, so "fisiere" finds "Fișiere".
    /// An empty search finds everything.
    /// </summary>
    public bool Finds(params string?[] texts) => Finds(Text, texts);

    internal static bool Finds(string words, params string?[] texts)
    {
        foreach (string word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (!texts.Any(text => text is not null && Lang.Culture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)) return false;
        return true;
    }

    public SearchField() { }
    public SearchField(string hint) : this() => Hint = hint;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (clear is not null) clear.Click -= Pressed;
        clear = GetTemplateChild("PART_Clear") as Button;
        if (clear is not null) clear.Click += Pressed;
        Describe();
    }

    private void Fit()
    {
        if ((double)GetValue(RoomProperty) > 0 && ReadLocalValue(HorizontalAlignmentProperty) == DependencyProperty.UnsetValue)
            SetCurrentValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        double room = (double)GetValue(RoomProperty);
        if (room == 0 || !double.IsNaN(Width)) return base.MeasureOverride(constraint);
        room = Math.Min(room, constraint.Width);
        return new Size(room, base.MeasureOverride(new Size(room, constraint.Height)).Height);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // A held key clears the text and does nothing else.
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && (Text.Length > 0 || e.IsRepeat))
        {
            e.Handled = true;
            Empty();
        }
        else base.OnKeyDown(e);
    }

    private void Pressed(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Empty();
    }

    private void Empty()
    {
        Focus();
        if (Text.Length > 0) Clear();
    }

    private void Rename(string before, string now)
    {
        if (AutomationProperties.GetName(this) == before) AutomationProperties.SetName(this, now);
    }

    private void Describe()
    {
        if (clear is null) return;
        AutomationProperties.SetName(clear, ClearText);
        clear.ToolTip = ClearText;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>A text field has no parts for a screen reader. This one has its cross.</summary>
    private sealed class Peer(SearchField owner) : TextBoxAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() =>
            owner.clear is { IsVisible: true } cross ? [UIElementAutomationPeer.CreatePeerForElement(cross)] : null;
    }
}
