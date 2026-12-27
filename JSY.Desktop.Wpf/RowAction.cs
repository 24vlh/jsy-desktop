using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// An action that stands as a symbol in every row of a list, always in the same place, so one press does it and the eye finds it in the next row too. See <see cref="RecordList{T}.AddActions"/>.
/// Use it for the few that people need again and again and whose symbols they know. The others belong into the menu of the row, which has words.
/// </summary>
/// <param name="glyph">The name of a symbol, for example "folder".</param>
/// <param name="words">What it does with this record, beginning with a verb. A screen reader and the hint say it, and the menu of a narrow list shows it.</param>
/// <param name="run">The work, as in a <see cref="Command"/>.</param>
public sealed class RowAction<T>(string glyph, Func<T, string> words, Func<T, Task> run) where T : notnull
{
    /// <summary>The same words for every record.</summary>
    public RowAction(string glyph, string words, Func<T, Task> run) : this(glyph, _ => words, run) { }

    /// <summary>The same with work that ends at once.</summary>
    public RowAction(string glyph, string words, Action<T> run) : this(glyph, _ => words, Finish(run)) { }

    /// <summary>Why it is not possible for this record now. Null when it is possible.</summary>
    public Func<T, string?>? Off { get; init; }

    /// <summary>False leaves the place empty for this record. The others keep theirs.</summary>
    public Func<T, bool>? Shows { get; init; }

    internal string Glyph { get; } = string.IsNullOrWhiteSpace(glyph) ? throw new ArgumentException("It shows only a symbol, so it needs one.", nameof(glyph)) : glyph;

    /// <param name="record">The present one. The command lives as long as the entry of the list and the record changes meanwhile.</param>
    internal Command For(Func<T> record) => new(words(record()), () => Shows?.Invoke(record()) == false || Off?.Invoke(record()) is not null ? Task.CompletedTask : run(record()), Glyph);

    internal void Tell(Command command, T record, string title) =>
        (command.Words, command.Of, command.Off, command.IsHidden) = (words(record), title, Off?.Invoke(record), Shows?.Invoke(record) == false);

    private static Func<T, Task> Finish(Action<T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return record =>
        {
            run(record);
            return Task.CompletedTask;
        };
    }
}

/// <summary>The cell of a row with its symbols. Each has its own place, also where the one before it is missing.</summary>
internal sealed class ActionCell : Grid
{
    /// <summary>The width of one symbol. Between two of them there is no room, because their fields show only below the pointer.</summary>
    public const double Place = 36;

    public ActionCell(IReadOnlyList<Command> commands)
    {
        for (int i = 0; i < commands.Count; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Place) });
            var button = commands[i].SymbolButton();
            button.Margin = new Thickness(0);
            SetColumn(button, i);
            Children.Add(button);
        }
    }
}
