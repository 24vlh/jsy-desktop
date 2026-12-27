using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// What a page or a list shows while it has nothing yet: a symbol, a heading, a sentence and the first thing to do.
/// While it looks for something, a turning ring takes the place of the symbol.
/// </summary>
public sealed class EmptyPage : StackPanel
{
    private readonly Symbol symbol = new() { Width = 32, Height = 32 };
    private readonly Spinner spinner = new() { Width = 32, Height = 32, Visibility = Visibility.Collapsed };
    private readonly TextBlock heading = new() { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 16, 0, 8) };
    private readonly TextBlock words = new() { TextAlignment = TextAlignment.Center };
    private readonly FrameworkElement[] actions;
    private Disclosure? exact;
    private ListPage? around;
    private string details = "";

    /// <param name="actions">Buttons, or a <see cref="SplitButton"/>. The main one first. It stands at the left.</param>
    public EmptyPage(string glyph, string title, string text = "", params FrameworkElement[] actions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(actions);
        this.actions = actions;
        MaxWidth = 420;
        Margin = new Thickness(24);
        symbol.SetResourceReference(Control.ForegroundProperty, "accent");
        spinner.SetResourceReference(Control.ForegroundProperty, "accent");
        var tile = new Tile { Child = new Grid { Children = { symbol, spinner } }, Padding = new Thickness(15), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Center };
        tile.SetResourceReference(Border.BackgroundProperty, "accent-soft");
        tile.SetResourceReference(Border.BorderBrushProperty, "outline");
        heading.SetResourceReference(StyleProperty, "HeadingText");
        words.SetResourceReference(StyleProperty, "BodyText");
        words.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        Children.Add(tile);
        Children.Add(heading);
        Children.Add(words);
        if (actions.Length > 0)
        {
            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            foreach (var action in actions)
            {
                action.Margin = new Thickness(4);
                buttons.Children.Add(action);
            }
            Children.Add(buttons);
        }
        (Glyph, Title, Text) = (glyph, title, text);
        // They come and go with this page, and a command can also take its button away.
        foreach (var action in actions) action.IsVisibleChanged += (_, _) => Lead();
    }

    /// <summary>
    /// The first step stands here, in the middle of an empty list. The tools above offer the same, and two main buttons would leave the person to find out which one goes on,
    /// so the one in the tools looks like a usual button meanwhile.
    /// </summary>
    private void Lead()
    {
        around?.StepBack(this, false);
        around = null;
        if (!actions.Any(action => action.IsVisible && SplitButton.Lead(action) is { } button && ButtonLook.IsMain(button))) return;
        for (DependencyObject? part = VisualTreeHelper.GetParent(this); part is not null && around is null; part = VisualTreeHelper.GetParent(part)) around = part as ListPage;
        around?.StepBack(this, true);
    }

    /// <summary>The exact words of an error, for someone who helps. They show on request and can be copied. Empty offers nothing.</summary>
    public string Details
    {
        get => details;
        set
        {
            details = value ?? "";
            if (exact is not null) Children.Remove(exact);
            exact = null;
            if (details.Length == 0) return;
            var output = new OutputText { Text = details, MaxHeight = 160 };
            AutomationProperties.SetName(output, Lang.Say("notice.exact"));
            exact = new Disclosure(Lang.Say("notice.show"), Lang.Say("notice.hide"), output) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
            exact.Expanded += (_, _) => exact.HorizontalAlignment = HorizontalAlignment.Stretch;
            exact.Collapsed += (_, _) => exact.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(exact);
        }
    }

    /// <summary>Read the heading out as soon as the page is there. It took the place of something that the person was looking at.</summary>
    internal void Speak() => Accessibility.Announce(heading, news: true);

    /// <summary>In a tall window the parts stand above the middle, where the eye looks first.</summary>
    protected override Size ArrangeOverride(Size size)
    {
        double top = Math.Max(0, Math.Min(size.Height / 2 - 160, size.Height - DesiredSize.Height + Margin.Top + Margin.Bottom));
        foreach (UIElement part in InternalChildren)
        {
            part.Arrange(new Rect(0, top, size.Width, part.DesiredSize.Height));
            top += part.DesiredSize.Height;
        }
        return size;
    }

    public string Glyph { get => symbol.Glyph; set => symbol.Glyph = value; }

    public string Title
    {
        get => heading.Said();
        set
        {
            if (heading.Said() == value) return;
            heading.Text = value;
            Accessibility.Announce(heading);
        }
    }

    /// <summary>Show the turning ring in place of the symbol, for example while the first list is being read.</summary>
    public bool IsRunning
    {
        get => spinner.Visibility == Visibility.Visible;
        set
        {
            spinner.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            symbol.Visibility = value ? Visibility.Hidden : Visibility.Visible;
        }
    }

    public string Text
    {
        get => words.Said();
        set
        {
            words.Text = value;
            words.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
