using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>Two short fields that are read together, such as a server and its port: beside each other, or below each other where there is less room. They stay the same controls. Their margins are left out.</summary>
public sealed class FieldPair : Panel
{
    private const double Beside = 16, Below = 12;
    private readonly FrameworkElement first, second;
    private readonly double threshold, share;
    private bool beside;

    /// <param name="threshold">Below this width the second part goes under the first.</param>
    /// <param name="leftWeight">The width of the first part in relation to the second.</param>
    public FieldPair(FrameworkElement first, FrameworkElement second, double threshold = 540, double leftWeight = 1)
    {
        this.first = first ?? throw new ArgumentNullException(nameof(first));
        this.second = second ?? throw new ArgumentNullException(nameof(second));
        this.threshold = threshold;
        share = leftWeight > 0 ? leftWeight / (leftWeight + 1) : throw new ArgumentOutOfRangeException(nameof(leftWeight));
        Margin = new Thickness(0, 0, 0, Math.Max(first.Margin.Bottom, second.Margin.Bottom));
        Children.Add(first);
        Children.Add(second);
    }

    private bool Both => first.Visibility != Visibility.Collapsed && second.Visibility != Visibility.Collapsed;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? threshold : available.Width;
        beside = Both && width >= threshold;
        double left = beside ? (width - Beside) * share : width;
        var one = Bare.Measure(first, new Size(left, double.PositiveInfinity));
        var two = Bare.Measure(second, new Size(beside ? width - Beside - left : width, double.PositiveInfinity));
        return new Size(width, beside ? Math.Max(one.Height, two.Height) : one.Height + two.Height + (Both ? Below : 0));
    }

    protected override Size ArrangeOverride(Size size)
    {
        // As it was measured. Windows rounds the width in between, and the height fits only one of the two ways.
        if (beside)
        {
            double left = (size.Width - Beside) * share;
            Bare.Arrange(first, new Rect(0, 0, left, size.Height));
            Bare.Arrange(second, new Rect(left + Beside, 0, size.Width - Beside - left, size.Height));
            return size;
        }
        double top = Bare.Size(first).Height;
        Bare.Arrange(first, new Rect(0, 0, size.Width, top));
        Bare.Arrange(second, new Rect(0, top + (Both ? Below : 0), size.Width, Bare.Size(second).Height));
        return size;
    }
}
