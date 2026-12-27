using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>A tick box for a permission, with what happens without it and with it. It grants and starts nothing itself.</summary>
public sealed class ConsentPanel : Border
{
    /// <param name="alternative">A way to go on without the permission.</param>
    public ConsentPanel(CheckBox permission, string whenOff, string whenOn, Button? alternative = null)
    {
        ArgumentNullException.ThrowIfNull(permission);
        ArgumentException.ThrowIfNullOrWhiteSpace(whenOff);
        ArgumentException.ThrowIfNullOrWhiteSpace(whenOn);
        var reason = new RunningText { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 20 };
        reason.SetResourceReference(TextBlock.ForegroundProperty, "text");
        AutomationProperties.SetLiveSetting(reason, AutomationLiveSetting.Polite);
        Child = new Stack(permission, reason, alternative);
        Padding = new Thickness(14, 8, 14, 10);
        Margin = new Thickness(0, 6, 0, 6);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        void Explain()
        {
            bool yes = permission.IsChecked == true;
            // Without the permission nothing is wrong, so nothing warns of it. Given, it looks like every other choice that is on. Green, orange and red tell a result.
            SetResourceReference(BorderBrushProperty, yes ? "accent" : "border");
            SetResourceReference(BackgroundProperty, yes ? "accent-soft" : "raised");
            reason.Text = yes ? whenOn : whenOff;
            AutomationProperties.SetHelpText(permission, reason.Said());
            Accessibility.Announce(reason);
        }
        permission.Checked += (_, _) => Explain();
        permission.Unchecked += (_, _) => Explain();
        permission.Indeterminate += (_, _) => Explain();
        Explain();
    }
}
