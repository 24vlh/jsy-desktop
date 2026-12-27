using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// The question before something that cannot be undone: what exactly it is about, what goes, what stays, the last backup, and one button with a verb.
/// Ask it with <see cref="AppShell.Ask"/>. Use it only where the person can decide something. What can be undone needs a notice with Undo and no question.
/// </summary>
public sealed class ConfirmPanel : SidePanel
{
    private readonly Stack parts = new();
    private readonly TextBlock target = Words.Body("");
    private readonly Command go, stay;
    private readonly TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TextBox? typed;
    private CheckBox? ticked;
    private string wanted = "";

    /// <param name="question">For example "Remove Ubuntu?".</param>
    /// <param name="verb">The words of the button, for example "Remove Ubuntu".</param>
    /// <param name="message">What exactly happens, in a sentence.</param>
    /// <param name="danger">Something is lost. The button is then red, and Enter does not press it.</param>
    public ConfirmPanel(string question, string verb, string message, bool danger = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        Title = question;
        target.Text = message;
        parts.Children.Add(target);
        Body = parts;
        go = new Command(verb, () => Finish(true)) { IsDanger = danger };
        stay = new Command(Lang.Say("confirm.keep"), () => Finish(false));
        SetCommands(stay, go);
        Closed += (_, _) => answer.TrySetResult(false);
    }

    /// <summary>Nothing is lost, so the button is not red, but the press trusts somebody. Enter in a field does not press it either. See <see cref="Command.IsDeliberate"/>.</summary>
    public bool IsDeliberate { get => go.IsDeliberate; set => go.IsDeliberate = value; }

    /// <summary>The words of the button that changes nothing. From the start it is "Cancel". Say what goes on where that is clearer, for example "Keep writing" beside "Stop writing".</summary>
    public string CancelText
    {
        get => stay.Words;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            stay.Words = value;
        }
    }

    /// <summary>What is lost, one line for each thing.</summary>
    public ConfirmPanel Goes(params string[] what) => List("confirm.goes", "delete", what);

    /// <summary>What is still there afterwards.</summary>
    public ConfirmPanel Stays(params string[] what) => List("confirm.stays", "check", what);

    /// <summary>
    /// Some of the records it reaches are ticked and hidden by a search or a filter. It says so with the sign of a warning. When all of them show, it adds nothing.
    /// Name the whole number in the question and give this the same two numbers that you act on, for example <see cref="RecordList{T}.TickedAway"/> and the count of <see cref="RecordList{T}.Ticked"/>.
    /// </summary>
    /// <param name="hidden">How many of them don't show now.</param>
    /// <param name="all">How many it reaches.</param>
    public ConfirmPanel NotShown(int hidden, int all)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hidden);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hidden, all);
        if (hidden == 0) return this;
        string words = all == 1 ? Lang.Say("confirm.oneNotShown") : hidden == all ? Lang.Say("confirm.noneShown") : Lang.Count("confirm.notShown", hidden);
        parts.Children.Add(new PanelLine("warning", words) { State = State.Caution });
        return this;
    }

    /// <summary>When it was last saved, for example "Yesterday at 18:00", or that it never was.</summary>
    public ConfirmPanel Backup(string words, State state = State.Normal)
    {
        parts.Children.Add(new Fact(Lang.Say("confirm.backup"), words) { State = state });
        return this;
    }

    /// <summary>The person types this name before the button works. For what would be lost for good.</summary>
    public ConfirmPanel Type(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        wanted = name.Trim();
        typed = new TextBox();
        typed.TextChanged += (_, _) => Check();
        parts.Children.Add(new Field(Lang.Say("confirm.type", name.Replace("_", "__")), typed));
        Check();
        return this;
    }

    /// <summary>The person ticks a sentence before the button works, for example "I have the recovery key".</summary>
    public ConfirmPanel Tick(string words, string detail = "")
    {
        ticked = Choice.Tick(words, detail);
        ticked.Checked += (_, _) => Check();
        ticked.Unchecked += (_, _) => Check();
        parts.Children.Add(ticked);
        Check();
        return this;
    }

    /// <summary>
    /// Another part of your own, for example a choice. Not a field for a secret: the question closes with its answer, and what closes keeps no secret, so it would be gone before you could take it.
    /// Ask for it with a <see cref="Form"/> in a <see cref="SidePanel"/>. Its main button takes the secret and closes the panel afterwards.
    /// </summary>
    public ConfirmPanel With(System.Windows.UIElement part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (Inputs.Secrets(part).Any()) throw new ArgumentException("A question closes with its answer, and the secret would be gone. Ask for it with a Form in a SidePanel.", nameof(part));
        parts.Children.Add(part);
        return this;
    }

    internal Task<bool> Answer => answer.Task;
    internal event Action? Decided;

    private ConfirmPanel List(string heading, string glyph, string[] what)
    {
        if (what.Length == 0) return this;
        parts.Children.Add(Words.Section(Lang.Say(heading)));
        foreach (string words in what) parts.Children.Add(new PanelLine(glyph, words));
        return this;
    }

    private void Check() => go.Off =
        typed is not null && !string.Equals(typed.Text.Trim(), wanted, StringComparison.CurrentCultureIgnoreCase) ? Lang.Say("confirm.typed")
        : ticked is { IsChecked: not true } ? Lang.Say("confirm.ticked") : null;

    private void Finish(bool yes)
    {
        answer.TrySetResult(yes);
        Decided?.Invoke();
    }
}
