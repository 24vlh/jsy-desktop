using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>What the person most likely wants to do with one record now. A list shows it as a button in the row. See <see cref="RecordList{T}.AddStep"/>.</summary>
/// <param name="Words">What it does, beginning with a verb, for example "Renew". Keep it short, because every row has one.</param>
/// <param name="Run">The work, as in a <see cref="Command"/>.</param>
/// <param name="Off">Why it is not possible now. Null when it is possible.</param>
public sealed record NextStep(string Words, Func<Task> Run, string? Off = null)
{
    /// <summary>The same with work that ends at once, for example opening a panel.</summary>
    public NextStep(string words, Action run, string? off = null) : this(words, Finish(run), off) { }

    /// <summary>Nothing to do, and a few words about that in the place of the button, for example "Git uses it".</summary>
    public static NextStep None(string words) => new(words, static () => Task.CompletedTask) { IsText = true };

    /// <summary>
    /// How the button looks. In the row that needs the person it is Usual. What every row offers and is rarely needed, such as "Delete", is Quiet, or buttons below each other pull the eye to it.
    /// Main fits at most one row, for example the chosen one, on a page without another main button. A red button in every row warns nobody any more, so what is gone for good asks first.
    /// </summary>
    public Look Look { get; init => field = value is Look.Danger ? throw new ArgumentException("A step in a row is never red. Use Look.Quiet and ask before something is gone for good.") : value; }

    internal bool IsText { get; private init; }

    private static Func<Task> Finish(Action run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return () =>
        {
            run();
            return Task.CompletedTask;
        };
    }
}

/// <summary>The cell of a row with its next step: a button, words or nothing.</summary>
internal sealed class StepCell : Grid
{
    private readonly BusyButton button;
    private readonly TextBlock words = Jsy.Desktop.Words.Small("");

    public StepCell(Command command)
    {
        button = command.Button();
        (words.VerticalAlignment, words.Visibility) = (VerticalAlignment.Center, Visibility.Collapsed);
        Children.Add(button);
        Children.Add(words);
    }

    /// <param name="title">Of the record. Many rows have the same step, and this tells a screen reader which one it is.</param>
    public void Show(NextStep? step, string title)
    {
        // Both have the same place. A text without words would still lie over the button and take its presses.
        words.Visibility = step is { IsText: true } ? Visibility.Visible : Visibility.Collapsed;
        words.Text = step is { IsText: true } ? step.Words : "";
        if (step is null or { IsText: true }) return;
        AutomationProperties.SetName(button, title.Length > 0 ? $"{step.Words} · {title}" : step.Words);
        ButtonLook.Put(button, step.Look);
    }

    /// <summary>The widest form of a button with these words: the ring beside them while the work runs. So nothing in the row moves then.</summary>
    public static FrameworkElement Sample(string words) => new Slot(0, 0, BusyButton.Ring, 0) { Child = new BusyButton { Content = words.Replace("_", "__") } };
}
