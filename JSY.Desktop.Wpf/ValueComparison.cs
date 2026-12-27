using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>Two public values per field, with a caller-supplied result. No comparison or I/O is performed.</summary>
public sealed class ValueComparison : StackPanel
{
    private readonly string left;
    private readonly string right;
    private readonly Grid header;
    private readonly List<Row> rows = [];
    private readonly double threshold;
    private bool compact;

    private sealed record Row(Grid Line, TextBlock Name, FrameworkElement Result,
        StackPanel First, StackPanel Second, TextBlock FirstLabel, TextBlock SecondLabel);

    public ValueComparison(string first, string second, string fieldHeading = "Field",
        string resultHeading = "Result", double minimumWideWidth = 600)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(first);
        ArgumentException.ThrowIfNullOrWhiteSpace(second);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldHeading);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultHeading);
        if (!double.IsFinite(minimumWideWidth) || minimumWideWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumWideWidth));
        (left, right, threshold) = (first, second, minimumWideWidth);
        header = NewGrid();
        Place(header, Label(fieldHeading), 0);
        Place(header, Above(first), 1);
        Place(header, Above(second), 2);
        Place(header, Label(resultHeading), 3);
        Children.Add(header);
    }

    /// <summary>The room decides about the form before anything is measured. The width from the time before would keep the old form beside a scroll bar.</summary>
    protected override Size MeasureOverride(Size available)
    {
        if (compact != available.Width < threshold)
        {
            compact = !compact;
            header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            foreach (var row in rows) ArrangeRow(row);
        }
        return base.MeasureOverride(available);
    }

    /// <summary>Result text is always visible. Supply neutral text and State.Inactive for missing evidence.</summary>
    public void Add(string field, string first, string second, string result, State state = State.Normal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(first);
        ArgumentException.ThrowIfNullOrWhiteSpace(second);
        ArgumentException.ThrowIfNullOrWhiteSpace(result);
        var line = NewGrid();
        var name = Label(field, "text");
        var firstLabel = Above(left);
        var secondLabel = Above(right);
        var a = Value(firstLabel, first, $"{field}, {left}", result);
        var b = Value(secondLabel, second, $"{field}, {right}", result);
        var status = new StateLabel(result, state) { Margin = new Thickness(6, 4, 0, 4) };
        AutomationProperties.SetName(status, $"{field}, {result}");
        Place(line, name, 0);
        Place(line, a, 1);
        Place(line, b, 2);
        Place(line, status, 3);
        var item = new Row(line, name, status, a, b, firstLabel, secondLabel);
        rows.Add(item);
        ArrangeRow(item);
        var rule = new Border { Child = line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 5) };
        rule.SetResourceReference(Border.BorderBrushProperty, "border");
        Children.Add(rule);
    }

    private static Grid NewGrid()
    {
        var grid = new Grid();
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Columns(grid, false);
        return grid;
    }

    private static void Columns(Grid grid, bool stacked)
    {
        grid.ColumnDefinitions[0].Width = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(146);
        grid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        grid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        grid.ColumnDefinitions[3].Width = new GridLength(124);
    }

    private static void Place(Grid grid, FrameworkElement element, int col)
    {
        Grid.SetColumn(element, col);
        grid.Children.Add(element);
    }

    private void ArrangeRow(Row row)
    {
        Columns(row.Line, compact);
        Grid.SetColumnSpan(row.Name, compact ? 3 : 1);
        row.FirstLabel.Visibility = row.SecondLabel.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        ArrangeValue(row.First, 1);
        ArrangeValue(row.Second, 2);
        void ArrangeValue(StackPanel value, int index)
        {
            Grid.SetRow(value, compact ? index : 0);
            Grid.SetColumn(value, compact ? 0 : index);
            Grid.SetColumnSpan(value, compact ? 4 : 1);
        }
    }

    /// <summary>The name above values. The field below it has an edge and a caret, so its text begins a little later.</summary>
    private static TextBlock Above(string title)
    {
        var label = Label(title);
        label.Margin = new Thickness(8, 5, 6, 5);
        return label;
    }

    private static TextBlock Label(string title, string tone = "text-muted")
    {
        var label = new RunningText
        {
            Text = title, FontSize = 14, LineHeight = 20, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 5, 6, 5)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, tone);
        return label;
    }

    private static StackPanel Value(TextBlock label, string value, string name, string result)
    {
        var text = new TextBox
        {
            IsReadOnly = true, IsUndoEnabled = false, Text = value, FontSize = 16,
            TextWrapping = TextWrapping.Wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(5, 3, 5, 3),
            BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Margin = new Thickness(0)
        };
        AutomationProperties.SetName(text, name);
        AutomationProperties.SetHelpText(text, result);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, text } };
    }
}
