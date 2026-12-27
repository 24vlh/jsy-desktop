using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// A few things side by side in a text, for comparing them. Without room for the columns every row becomes its name with the values below it, each under the name of its column.
/// </summary>
internal sealed class HelpTable : StackPanel
{
    /// <param name="rows">The first one has the names of the columns, and the first cell of each other row its name.</param>
    /// <param name="plain">The words of a cell without marks, for a screen reader.</param>
    public HelpTable(IReadOnlyList<string[]> rows, Func<string, bool, TextBlock> text, Func<string, string> plain)
    {
        string[] names = rows[0];
        for (int i = 0; i < rows.Count; i++)
        {
            // A row with a cell too few still shows.
            string[] cells = [.. names.Select((_, at) => at < rows[i].Length ? rows[i][at] : "")];
            var line = new Region { Child = new Row([.. cells.Select((cell, at) => text(cell, i == 0 || at == 0))], i == 0 ? null : names, text), BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "border");
            AutomationProperties.SetName(line, string.Join(" · ", cells.Select((cell, at) => i == 0 || at == 0 ? plain(cell) : $"{plain(names[at])}: {plain(cell)}").Where(words => words.Length > 0)));
            Children.Add(line);
        }
    }

    /// <summary>All rows of a table get the same room, so all of them come to the same decision.</summary>
    private sealed class Row : Panel
    {
        private const double Least = 130, Gap = 16, Space = 8;
        private readonly TextBlock[] cells, labels;
        private bool isNarrow;

        public Row(TextBlock[] cells, string[]? names, Func<string, bool, TextBlock> text)
        {
            this.cells = cells;
            labels = names is null ? [] : [.. names.Skip(1).Select(name => Words.Small(name))];
            foreach (var cell in cells) Children.Add(cell);
            for (int i = 0; i < labels.Length; i++) Children.Insert(1 + 2 * i, labels[i]);
        }

        private double Column(double width) => Math.Max(0, (width - Gap * (cells.Length - 1)) / cells.Length);

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? cells.Length * 200 : available.Width;
            isNarrow = Column(width) < Least;
            bool isHeading = labels.Length == 0;
            foreach (var cell in cells) cell.Visibility = isNarrow && isHeading ? Visibility.Collapsed : Visibility.Visible;
            foreach (var label in labels) label.Visibility = isNarrow ? Visibility.Visible : Visibility.Collapsed;
            if (isNarrow && isHeading) return default;
            foreach (UIElement part in Children) part.Measure(new Size(isNarrow ? width : Column(width), double.PositiveInfinity));
            double high = isNarrow ? cells.Sum(cell => cell.DesiredSize.Height) + labels.Sum(label => label.DesiredSize.Height + Space) : cells.Max(cell => cell.DesiredSize.Height);
            return new Size(width, high + 2 * Space);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double top = Space;
            for (int i = 0; i < cells.Length; i++)
            {
                if (!isNarrow)
                {
                    double column = Column(size.Width);
                    cells[i].Arrange(new Rect(i * (column + Gap), Space, column, cells[i].DesiredSize.Height));
                    continue;
                }
                if (i > 0 && labels.Length > 0)
                {
                    top += Space;
                    labels[i - 1].Arrange(new Rect(0, top, size.Width, labels[i - 1].DesiredSize.Height));
                    top += labels[i - 1].DesiredSize.Height;
                }
                cells[i].Arrange(new Rect(0, top, size.Width, cells[i].DesiredSize.Height));
                top += cells[i].DesiredSize.Height;
            }
            return size;
        }
    }
}
