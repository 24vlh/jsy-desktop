using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>One explanation for the pointer, the keyboard and a screen reader.</summary>
public static class ContextHelp
{
    /// <summary>Explain a control. Called again it changes the words, also while they show. Empty takes an explanation from here away and leaves any other alone.</summary>
    public static void Set(FrameworkElement element, string explanation)
    {
        ArgumentNullException.ThrowIfNull(element);
        var now = element.ToolTip as Bubble;
        if (string.IsNullOrWhiteSpace(explanation))
        {
            if (now is null) return;
            element.ClearValue(FrameworkElement.ToolTipProperty);
            element.ClearValue(AutomationProperties.HelpTextProperty);
            return;
        }
        if (now?.Words.Said() == explanation) return;
        AutomationProperties.SetHelpText(element, explanation);
        if (now is not null)
        {
            now.Words.Text = explanation;
            return;
        }
        element.ToolTip = new Bubble(explanation);
        ToolTipService.SetShowsToolTipOnKeyboardFocus(element, true);
        ToolTipService.SetShowDuration(element, 30000);
        ToolTipService.SetShowOnDisabled(element, true);
    }

    private sealed class Bubble : ToolTip
    {
        public RunningText Words { get; }

        public Bubble(string words)
        {
            // Only the usual kind has a look. It comes before the content, see MenuButton.
            SetResourceReference(StyleProperty, typeof(ToolTip));
            Content = Words = new RunningText { Text = words, MaxWidth = 340, TextWrapping = TextWrapping.Wrap };
        }
    }
}
