using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// One or two words with a line around them that nobody can press: a mark beside a name, or a key of a shortcut. The line is thin and pale.
/// A button has a stronger line, strong words and the height of a control, and a field has the strongest line.
/// </summary>
internal sealed class SmallLabel : Border
{
    public SmallLabel(TextBlock words)
    {
        (Child, BorderThickness, CornerRadius, Padding) = (words, new Thickness(1), new CornerRadius(4), new Thickness(6, 0, 6, 0));
        SetResourceReference(BorderBrushProperty, "border");
    }
}
