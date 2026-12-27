using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// One line with the values that hold now, and "Change". The fields open in the same place, so a form with good defaults stays short.
/// The keyboard goes to the first field, and a mistake in a hidden field opens it by itself.
/// </summary>
public sealed class Summary : StackPanel
{
    private readonly Func<string> words;
    private readonly PanelLine line;
    private readonly Button change = new(), done = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Slot place = new(0, 4, 0, 0);
    private readonly TextBlock heading;

    /// <param name="title">What the fields decide, for example "Size and format".</param>
    /// <param name="words">The values that hold now in a few words, for example "64 GB, ext4, grows with its content".</param>
    /// <param name="fields">Usually a <see cref="Stack"/> with the fields.</param>
    public Summary(string title, Func<string> words, UIElement fields)
    {
        this.words = words ?? throw new ArgumentNullException(nameof(words));
        ArgumentNullException.ThrowIfNull(fields);
        change.SetResourceReference(StyleProperty, "Link");
        change.Content = Lang.Say("summary.change");
        AutomationProperties.SetName(change, $"{Lang.Say("summary.change")}: {title}");
        change.Click += (_, _) => IsOpen = true;
        line = new PanelLine("", title, "", change);
        done.SetResourceReference(StyleProperty, "Link");
        done.Content = Lang.Say("summary.done");
        AutomationProperties.SetName(done, $"{Lang.Say("summary.done")}: {title}");
        done.Click += (_, _) => IsOpen = false;
        heading = Words.Body(title);
        heading.FontWeight = FontWeights.SemiBold;
        place.Child = new StackPanel { Children = { heading, new Slot(0, 8, 0, 8) { Child = fields }, done } };
        place.Visibility = Visibility.Collapsed;
        Children.Add(line);
        Children.Add(place);
        Refresh();
    }

    /// <summary>The fields show in place of the line.</summary>
    public bool IsOpen
    {
        get => place.Visibility == Visibility.Visible;
        set
        {
            if (IsOpen == value) return;
            bool held = IsKeyboardFocusWithin;
            Refresh();
            place.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            line.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            if (!held) return;
            UpdateLayout();
            if (!value) change.Focus();
            else if (!Accessibility.FocusField(place)) done.Focus();
        }
    }

    /// <summary>Read the values again, after something else changed them.</summary>
    public void Refresh() => line.Detail = words();

    /// <summary>Open every summary around this part, for example because its field is wrong.</summary>
    public static void Reveal(DependencyObject part)
    {
        for (var parent = part; parent is not null; parent = LogicalTreeHelper.GetParent(parent) ?? (parent is Visual ? VisualTreeHelper.GetParent(parent) : null))
            if (parent is Summary summary) summary.IsOpen = true;
    }
}
