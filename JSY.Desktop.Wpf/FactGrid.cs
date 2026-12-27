using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// Short facts beside each other in columns of one width, as many as fit, for example the state, the size and the last backup of a disk at the top of a page. The others go on in the next line below the same columns,
/// so names and values stand in line and can be compared. In a narrow place they stand below each other.
/// </summary>
/// <remarks>Give it a <see cref="Fact"/> for each value, also with a <see cref="RowState"/> or with a small button. Long texts and paths need a whole line, so they stay below.</remarks>
public sealed class FactGrid : Panel
{
    private const double Room = 24, Between = 12;
    private double[] heights = [];
    private int columns = 1;

    public FactGrid(params UIElement?[] facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        foreach (var fact in facts.OfType<UIElement>()) Children.Add(fact);
    }

    /// <summary>The narrowest column.</summary>
    public double Least { get; init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 168;

    private UIElement[] Shown => [.. InternalChildren.Cast<UIElement>().Where(fact => fact.Visibility != Visibility.Collapsed)];

    private int Columns(double width, int count) => double.IsInfinity(width) ? count : Math.Clamp((int)((width + Room + .01) / (Least + Room)), 1, Math.Max(1, count));

    protected override Size MeasureOverride(Size available)
    {
        var facts = Shown;
        if (facts.Length == 0) return default;
        columns = Columns(available.Width, facts.Length);
        double width = double.IsInfinity(available.Width) ? columns * (Least + Room) - Room : available.Width, each = (width + Room) / columns - Room;
        heights = [.. facts.Select(fact => Bare.Measure(fact, new Size(each, double.PositiveInfinity)).Height).Chunk(columns).Select(line => line.Max())];
        return new Size(width, heights.Sum() + (heights.Length - 1) * Between);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var facts = Shown;
        // Windows rounds the width between measuring and placing. The lines stay as they were measured.
        double each = (size.Width + Room) / columns - Room, top = 0;
        for (int i = 0; i < facts.Length; i++)
        {
            int line = i / columns;
            if (i > 0 && i % columns == 0) top += heights[line - 1] + Between;
            // Each begins at the top of its line. With the height of the line a lower one would stand in the middle of it, and its name beside no other.
            Bare.Arrange(facts[i], new Rect(i % columns * (each + Room), top, each, Bare.Size(facts[i]).Height));
        }
        return size;
    }
}
