using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>The order of a <see cref="RecordList{T}"/>. Keep it in the settings of the application, so the list opens as the person left it.</summary>
/// <param name="Column">The <see cref="RecordColumn.Key"/> of the column.</param>
/// <param name="Descending">From Z to A, or from the largest or newest one on.</param>
public sealed record RecordSort(string Column, bool Descending = false);

/// <summary>
/// The order of names as a person reads them: "disk 2" before "disk 10", without a difference between capital and small letters
/// and with the letters of the present language in their place. <see cref="RecordColumn{T}.SortBy{TKey}"/> uses it for texts.
/// </summary>
public sealed class NaturalOrder : IComparer<string?>
{
    private const CompareOptions Reading = CompareOptions.IgnoreCase | CompareOptions.NumericOrdering;

    public static NaturalOrder Comparer { get; } = new();

    private NaturalOrder() { }

    public int Compare(string? one, string? other) => Lang.Culture.CompareInfo.Compare(one, other, Reading);

    /// <summary>A long list compares each name many times. With a key each name is looked at once.</summary>
    internal static SortKey? Key(string? name) => string.IsNullOrEmpty(name) ? null : Lang.Culture.CompareInfo.GetSortKey(name, Reading);
}

/// <summary>The name of a column that sorts the list. It fills the width of its column, so it is easy to press.</summary>
internal sealed class ColumnName : Button
{
    private readonly Symbol arrow = new("arrowUp", 16) { VerticalAlignment = VerticalAlignment.Center };

    public ColumnName(RecordColumn column)
    {
        Column = column;
        SetResourceReference(StyleProperty, "Link");
        (Margin, Padding, HorizontalContentAlignment) = (default, new Thickness(ListHeader.Before(column), 0, 0, 0), column.IsNumber ? HorizontalAlignment.Right : HorizontalAlignment.Left);
        // Above numbers the arrow stands before the name, so the name ends where they end.
        var name = ListHeader.Words(column);
        Content = column.IsNumber ? new Beside(arrow, name, 4) : new Beside(name, arrow, 4);
        ContextHelp.Set(this, column.Help);
        Show(null);
    }

    public RecordColumn Column { get; }

    /// <param name="descending">Null when another column orders the list.</param>
    public void Show(bool? descending)
    {
        arrow.Visibility = descending is null ? Visibility.Collapsed : Visibility.Visible;
        arrow.Glyph = descending == true ? "arrowDown" : "arrowUp";
        SetResourceReference(ForegroundProperty, descending is null ? "text-muted" : "accent");
        AutomationProperties.SetName(this, descending is { } down ? Lang.Say(down ? "list.sortedDown" : "list.sortedUp", Column.Name) : Column.Name);
    }
}
