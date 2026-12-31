using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// The look of a button. A page, a panel or a question has one Main button at most: what the person came for. Everything beside it is Usual, and what is rarely needed is Quiet:
/// only words until the pointer or the keyboard is on it.
/// </summary>
public enum Look { Usual, Main, Quiet, Link, Danger }

/// <summary>The looks as styles of the theme.</summary>
internal static class ButtonLook
{
    /// <param name="named">The button shows words. One with only a symbol has no frame in contrast.</param>
    public static void Put(Button button, Look look, bool named = true) => button.SetResourceReference(FrameworkElement.StyleProperty, look switch
    {
        Look.Usual => typeof(Button), Look.Main => "Primary", Look.Quiet when !named => "JsyBareButton", _ => look.ToString()
    });

    /// <summary>It has the look of a main button, also while it stands back behind a panel. A red one is none.</summary>
    public static bool IsMain(Button button)
    {
        object? main = button.TryFindResource("Primary");
        for (var style = button.Style; style is not null; style = style.BasedOn)
            if (style == main) return true;
        return false;
    }
}

/// <summary>
/// One thing that the person can do, once for every place that offers it: buttons, menus, a shortcut and the command search.
/// It runs one at a time, shows when it is busy, says why it is not possible now, and brings an error to the place where the person is.
/// Use it from the thread of the window.
/// </summary>
public sealed class Command
{
    private readonly Func<Task> run;
    private readonly KeyChord? chord;
    private string words, glyph, of = "";
    private string? off;
    private bool isHidden, isDeliberate, running, works;
    private SidePanel? question;
    private UIElement? from;
    private static readonly AsyncLocal<Command?> Current = new();

    /// <param name="words">What it does, beginning with a verb, for example "Add key".</param>
    /// <param name="run">The work. An exception reaches the person as a notice. An <see cref="OperationCanceledException"/> says nothing, and a No to a question of Windows is a calm one.</param>
    /// <param name="keys">A shortcut such as "Ctrl+N", "F2" or "Delete".</param>
    public Command(string words, Func<Task> run, string glyph = "", string keys = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        this.run = run ?? throw new ArgumentNullException(nameof(run));
        (this.words, this.glyph) = (words, glyph ?? "");
        if (!string.IsNullOrEmpty(keys)) chord = KeyChord.Read(keys);
    }

    public Command(string words, Action run, string glyph = "", string keys = "") : this(words, Finish(run), glyph, keys) { }

    private static Func<Task> Finish(Action run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return () =>
        {
            run();
            return Task.CompletedTask;
        };
    }

    public string Words { get => words; set => Set(ref words, value ?? throw new ArgumentNullException(nameof(value))); }
    public string Glyph { get => glyph; set => Set(ref glyph, value ?? ""); }

    /// <summary>The record that it belongs to. Every row has the same symbols, and this tells a screen reader whose this one is.</summary>
    internal string Of { get => of; set => Set(ref of, value ?? ""); }

    /// <summary>The shortcut as it shows in a menu. Empty when there is none.</summary>
    public string Keys => chord?.ToString() ?? "";

    /// <summary>Why it is not possible now, in words for the person. Null when it is possible.</summary>
    public string? Off { get => off; set => Set(ref off, string.IsNullOrWhiteSpace(value) ? null : value); }

    /// <summary>It has no place here at all, for example "Lock" without a password.</summary>
    public bool IsHidden { get => isHidden; set => Set(ref isHidden, value); }

    /// <summary>It removes something. A menu shows it in red.</summary>
    public bool IsDanger { get; init; }

    /// <summary>
    /// A press on it trusts somebody or cannot be taken back, for example "This is my server". Enter in a field then does not press its button, so nobody agrees by finishing a line.
    /// The button looks like every other one and works with the pointer, or with Enter or Space while the keyboard is on it. A red button is like that already.
    /// </summary>
    public bool IsDeliberate { get => isDeliberate; set => Set(ref isDeliberate, value); }

    /// <summary>The work takes a moment and has not ended. While it waits for an answer of the person it is not busy: the question shows that, and nothing works.</summary>
    public bool IsBusy => works && question is null;

    /// <summary>Words, symbol, reason or work changed.</summary>
    public event Action? Changed;

    /// <summary>An error of any command or <see cref="Refresher"/>, also when the person already sees it, for example to write it into a log.</summary>
    public static event Action<Exception>? Failed;

    /// <summary>Whoever listens for errors hears about this one too, for example a <see cref="Refresher"/> whose look failed.</summary>
    internal static void Note(Exception problem)
    {
        try { Failed?.Invoke(problem); }
        // Whoever only listens cannot keep the person from reading the first error.
        catch (Exception second) { Raise(second); }
        Mistake.Look(problem, isLogged: true);
    }

    /// <summary>An error without a place where the person could read it goes the way of every unexpected one: <see cref="AppStart"/> shows it, and without that the program ends.</summary>
    internal static void Raise(Exception error) => (Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher).BeginInvoke(() => ExceptionDispatchInfo.Throw(error));

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke();
    }

    /// <summary>Wait for the answer to this question, which the work of a command asks. Outside a command it only waits.</summary>
    internal static async Task<bool> Wait(ConfirmPanel question)
    {
        var command = Current.Value;
        command?.Ask(question);
        try { return await question.Answer; }
        finally { command?.Ask(null); }
    }

    /// <summary>
    /// Say how the running command ended, where the person is who used it: in the panel that its button or menu stands in, otherwise on the open page. An error comes there by itself.
    /// </summary>
    public static Notice? Tell(Outcome outcome, string message, Command? action = null, string title = "", string details = "", string subject = "") =>
        AppShell.PlaceOf(Current.Value?.from)?.Tell(outcome, message, action, title, details, subject);

    /// <summary>
    /// Copy a text from inside a command, for example of a menu, and say so where the person is. More can follow in the same command, such as opening the page where the text belongs.
    /// A <see cref="CopyButton"/> does it in its own place, and a <see cref="Fact"/> has one.
    /// </summary>
    /// <param name="said">What the person reads then, for example "The address is copied."</param>
    /// <param name="time">For a secret: it stays out of the history and the cloud of Windows, and is taken back after this time. See <see cref="SafeClipboard"/>.</param>
    public static void Copy(string text, string said, TimeSpan? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(said);
        if (!(time is { } limit ? SafeClipboard.Copy(text, limit) : SafeClipboard.Put(text, isSecret: false))) throw new InvalidOperationException(Lang.Say("copy.busy"));
        Tell(Outcome.Verified, said, subject: "copy");
    }

    private void Ask(SidePanel? panel)
    {
        question = panel;
        if (works) Changed?.Invoke();
    }

    /// <summary>Do it. While it is busy, off or hidden this does nothing, and while its question is open it leads back to that.</summary>
    /// <param name="from">The control that the person used. It tells where an error belongs.</param>
    public async Task Run(UIElement? from = null)
    {
        if (running) question?.FocusInside();
        if (running || off is not null || isHidden) return;
        running = true;
        this.from = from;
        // Only what this work does knows of it. The caller keeps its own.
        Current.Value = this;
        try
        {
            var work = run();
            if (!work.IsCompleted)
            {
                works = true;
                Changed?.Invoke();
            }
            await work;
        }
        catch (OperationCanceledException) { }
        // Whoever says No to Windows wanted that. What the command did before that only the application knows.
        catch (Exception no) when (AdministratorStep.IsNo(no)) { AppShell.PlaceOf(from)?.Tell(Outcome.Cancelled, Lang.Say("admin.no")); }
        catch (Exception problem)
        {
            Note(problem);
            // Without an AppShell nobody could show it.
            if (AppShell.Report(from, Lang.Say("command.failed", words), problem) is null) Raise(problem);
        }
        finally
        {
            running = false;
            this.from = null;
            if (works)
            {
                works = false;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>This key press is the shortcut of the command.</summary>
    public bool Fits(KeyEventArgs e) => !isHidden && chord is not null && chord.Fits(e);

    /// <summary>A button that follows the command. Any number of them can exist.</summary>
    /// <param name="symbol">Show the symbol before the words.</param>
    public BusyButton Button(Look look = Look.Usual, bool symbol = false) => new Follower(this, look, symbol, true).Button;

    /// <summary>A button with only the symbol. The words are its name and its hint.</summary>
    public BusyButton SymbolButton(Look look = Look.Quiet) => new Follower(this, look, true, false).Button;

    /// <summary>Follows its command only while its button is on the screen, so a command that lives long keeps no old buttons.</summary>
    private sealed class Follower
    {
        private readonly Command command;
        private readonly bool symbol, named;
        public BusyButton Button { get; } = new();

        public Follower(Command command, Look look, bool symbol, bool named)
        {
            (this.command, this.symbol, this.named) = (command, symbol && command.glyph.Length > 0, named);
            // Red says that something is lost, so the command behind it is never what Enter in a field does.
            if (look == Look.Danger) command.IsDeliberate = true;
            ButtonLook.Put(Button, look, named);
            if (!named)
            {
                Button.SetResourceReference(FrameworkElement.MinWidthProperty, "target");
                Button.Padding = new Thickness(0);
            }
            if (command.Keys.Length > 0) AutomationProperties.SetAcceleratorKey(Button, command.Keys);
            Button.Click += (_, _) => _ = command.Run(Button);
            Button.Loaded += (_, _) =>
            {
                command.Changed -= Show;
                command.Changed += Show;
                Show();
            };
            Button.Unloaded += (_, _) => command.Changed -= Show;
            Show();
        }

        private void Show()
        {
            // The command belongs to the thread of the window, but work that ends elsewhere easily forgets it. That is no reason for an error in front of the person.
            if (!Button.Dispatcher.CheckAccess())
            {
                Button.Dispatcher.BeginInvoke(Show);
                return;
            }
            if (!named)
            {
                if (Button.Content is Symbol sign) sign.Glyph = command.glyph;
                else Button.Content = new Symbol(command.glyph, 18);
                AutomationProperties.SetName(Button, command.of.Length > 0 ? $"{command.words} · {command.of}" : command.words);
            }
            else if (!symbol) Button.Content = command.words.Replace("_", "__");
            else if (Button.Content is SymbolText text) (text.Glyph, text.Text) = (command.glyph, command.words);
            else Button.Content = new SymbolText(command.glyph, command.words);
            (Button.IsBusy, Button.IsDeliberate) = (command.IsBusy, command.isDeliberate || command.IsDanger);
            Accessibility.Offer(Button, on: command.off is null, shows: !command.isHidden);
            string usual = named ? command.Keys : command.Keys.Length > 0 ? $"{command.words} ({command.Keys})" : command.words;
            Button.ToolTip = command.off ?? (usual.Length > 0 ? usual : null);
            ToolTipService.SetShowOnDisabled(Button, true);
            AutomationProperties.SetHelpText(Button, command.off ?? "");
        }
    }
}

/// <summary>A key with Ctrl, Shift or Alt.</summary>
internal sealed record KeyChord(Key Key, ModifierKeys Modifiers)
{
    /// <summary>Keys whose name in WPF says little to a person.</summary>
    private static readonly Dictionary<string, Key> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        [","] = Key.OemComma, ["."] = Key.OemPeriod, ["-"] = Key.OemMinus, ["Plus"] = Key.OemPlus, ["Del"] = Key.Delete, ["Esc"] = Key.Escape,
        ["Page up"] = Key.PageUp, ["Page down"] = Key.PageDown
    };

    public static KeyChord Read(string keys)
    {
        string[] parts = keys.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modifiers = ModifierKeys.None;
        foreach (string part in parts[..^1])
            modifiers |= part.ToLowerInvariant() switch
            {
                "ctrl" => ModifierKeys.Control,
                "shift" => ModifierKeys.Shift,
                "alt" => ModifierKeys.Alt,
                _ => throw new ArgumentException($"\"{part}\" in \"{keys}\" is not Ctrl, Shift or Alt.", nameof(keys))
            };
        string last = parts[^1];
        if (last.Length == 1 && char.IsAsciiDigit(last[0])) return new KeyChord(Key.D0 + (last[0] - '0'), modifiers);
        if (Named.TryGetValue(last, out var key) || Enum.TryParse(last, true, out key) && !char.IsAsciiDigit(last[0])) return new KeyChord(key, modifiers);
        throw new ArgumentException($"There is no key \"{last}\".", nameof(keys));
    }

    public bool Fits(KeyEventArgs e)
    {
        var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
        // The number pad has keys of its own for the same signs.
        if (pressed is >= Key.NumPad0 and <= Key.NumPad9) pressed = Key.D0 + (pressed - Key.NumPad0);
        return pressed == Key && Keyboard.Modifiers == Modifiers;
    }

    public override string ToString()
    {
        string name = Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Named.FirstOrDefault(named => named.Value == Key).Key ?? Key.ToString();
        if (Key == Key.Delete) name = "Delete";
        return (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + name;
    }
}
