using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The fields of one task, below each other like in a <see cref="Stack"/>. It checks a field when the person leaves it, and all of them on the main button,
/// with the keyboard at the first wrong one. A <see cref="PathField"/> in it checks itself. When its <see cref="SidePanel"/> closes it clears every secret, and it can keep the rest as "Unfinished".
/// </summary>
public sealed class Form : Decorator
{
    private readonly FieldNote note = new(null) { Margin = new Thickness(0, 14, 0, 0) };
    private Dictionary<FrameworkElement, object?>? start;
    private SidePanel? panel;
    private PanelLayout? layout;
    private Func<NoticeBar>? page;
    private NoticeBar? bar;
    private Notice? kept;
    private Command? main;
    private bool closed, sending;

    /// <param name="parts">Fields and everything else that belongs to the task, from the top. A null is left out.</param>
    public Form(params UIElement?[] parts)
    {
        Child = new StackPanel { Children = { new Stack(parts), note } };
        Inputs.Watch(this, Edited);
        Loaded += (_, _) => Arrive();
    }

    /// <summary>What is wrong with the whole task and not with one field. It shows below the fields until the person changes something, and comes into view.</summary>
    public string Error
    {
        get => note.Error;
        set
        {
            note.Error = value;
            // The button stands below what scrolls. Without this the reason at the end of a long form was out of sight, and the press seemed to do nothing.
            if (Error.Length > 0) Desktop.Fields.BringIntoView(note);
        }
    }

    /// <summary>
    /// The person entered or chose something. The values at the start are those that the form had when it showed for the first time.
    /// Set it to false when you filled the fields yourself or saved them, then the present values are the start.
    /// </summary>
    public bool IsChanged
    {
        get => start is not null && Inputs.Of(this).Any(input => start.TryGetValue(input, out var before) ? !Equals(before, Inputs.Value(input)) : Inputs.IsFilled(Inputs.Value(input)));
        set
        {
            if (value) throw new ArgumentException("Only the person can change a form.", nameof(value));
            start = Inputs.Of(this).ToDictionary(input => input, Inputs.Value);
        }
    }

    /// <summary>A value changed.</summary>
    public event Action? Changed;

    /// <summary>The panel was closed although something was entered. The secrets are cleared already, the rest is still there.</summary>
    public event Action? Unfinished;

    /// <summary>It counts the changes, so an answer can be told from an old one.</summary>
    internal int Round { get; private set; }

    internal static Form? Around(DependencyObject part) => Inputs.Around<Form>(part);

    /// <summary>Check a field at once: when the person leaves it after a change, and on the main button.</summary>
    /// <param name="wrong">What is wrong and how to correct it. Null when all is well.</param>
    /// <param name="good">What is right with the value, for example "Login alex, server camera.example.net, port 22".</param>
    public void Check(Field field, Func<string?> wrong, Func<string>? good = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.Add(wrong ?? throw new ArgumentNullException(nameof(wrong)), good);
    }

    /// <summary>
    /// Check a field with something slow, such as a server. A ring shows below the field and the person goes on typing.
    /// A change stops the check, and its answer no longer counts. It runs after every other check of the field was good.
    /// </summary>
    /// <param name="wrong">What is wrong and how to correct it. Null when all is well. An exception shows as "could not be checked" and holds the main button back.</param>
    public void CheckLater(Field field, Func<CancellationToken, Task<string?>> wrong, Func<string>? good = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.Add(wrong ?? throw new ArgumentNullException(nameof(wrong)), good);
    }

    /// <summary>
    /// Say something about a value that takes a moment to find out and only informs, such as whether a server answers already. A ring shows below the field,
    /// then the words stand there without a sign, in place of the help. The main button never waits for it. A change stops the look, and its answer no longer counts.
    /// What has to be right belongs into <see cref="CheckLater"/>.
    /// </summary>
    /// <param name="look">The words for the present value. Null says nothing. An exception shows as "could not be checked".</param>
    public void TellLater(Field field, Func<CancellationToken, Task<string?>> look)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.Tells(look ?? throw new ArgumentNullException(nameof(look)));
    }

    /// <summary>
    /// The command for the main button. It checks every field that shows, and does the work only when all are good.
    /// When the work itself finds something wrong, set <see cref="Field.Error"/> or <see cref="Error"/> and return: the keyboard goes there and nothing is lost.
    /// </summary>
    /// <param name="words">What it does, beginning with a verb, for example "Add key". When a press trusts somebody, set <see cref="Command.IsDeliberate"/> of the command.</param>
    public Command Submit(string words, Func<Task> run, string glyph = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(run);
        return main = new Command(words, () => Send(run), glyph, keys);
    }

    public Command Submit(string words, Action run, string glyph = "", string keys = "")
    {
        ArgumentNullException.ThrowIfNull(run);
        return main = new Command(words, () => Send(() =>
        {
            run();
            return Task.CompletedTask;
        }), glyph, keys);
    }

    private async Task Send(Func<Task> run)
    {
        Error = "";
        closed = false;
        var parts = Inputs.Parts(this, true).ToArray();
        var fields = parts.OfType<Field>().ToArray();
        var wrong = new HashSet<FrameworkElement>(fields.Where(field => !field.Test(false)));
        int round = Round;
        foreach (var path in parts.OfType<PathField>())
            if (!await path.Check()) wrong.Add(path);
        // A server is asked only when everything else is right.
        if (wrong.Count == 0)
        {
            bool[] good = await Task.WhenAll(fields.Select(field => field.Ask(round, false)));
            wrong.UnionWith(fields.Where((_, i) => !good[i]));
        }
        if (closed) return;
        if (round != Round)
        {
            Error = Lang.Say("form.changed");
            return;
        }
        if (parts.FirstOrDefault(wrong.Contains) is { } first)
        {
            Go(first);
            return;
        }
        sending = true;
        try
        {
            await run();
        }
        catch when (closed)
        {
            // The work closed the panel first and failed then. What was entered is still needed.
            if (IsChanged) Keep();
            throw;
        }
        finally
        {
            sending = false;
        }
        if (parts.FirstOrDefault(part => part is Field { Error.Length: > 0 } or PathField { Error.Length: > 0 }) is { } refused) Go(refused);
        else if (Error.Length == 0)
        {
            foreach (var secret in Secrets) secret.Accepted();
            IsChanged = false;
        }
        if (closed && IsChanged) Keep();
    }

    private Field[] Fields => [.. Inputs.Parts(this, false).OfType<Field>()];
    private IEnumerable<IHoldsSecret> Secrets => Fields.OfType<IHoldsSecret>();

    private static void Go(FrameworkElement wrong)
    {
        for (DependencyObject? part = wrong; part is not null; part = LogicalTreeHelper.GetParent(part))
            if (part is Expander folded) folded.IsExpanded = true;
        Summary.Reveal(wrong);
        if (wrong is Field field) field.Go();
        else if (wrong is PathField path)
        {
            path.UpdateLayout();
            path.Editor.Focus();
            Accessibility.Show(path);
        }
    }

    private void Edited()
    {
        Round++;
        Error = "";
        foreach (var field in Fields) field.Again();
        Changed?.Invoke();
    }

    /// <summary>Without a panel around it, Enter in a field presses the main button here.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (panel is not null || main is null || !Inputs.IsEnter(e)) return;
        e.Handled = true;
        if (!main.IsDeliberate) _ = main.Run(this);
    }

    private void Arrive()
    {
        if (start is null) IsChanged = false;
        closed = false;
        Release();
        SidePanel? around = null;
        for (DependencyObject? part = this; part is not null; part = VisualTreeHelper.GetParent(part))
            if (part is SidePanel side) around = side;
            else if (part is PanelLayout place)
            {
                layout = place;
                break;
            }
        if (around == panel) return;
        if (panel is not null) panel.Closed -= Close;
        panel = around;
        if (panel is not null) panel.Closed += Close;
    }

    private void Close(object? sender, EventArgs e)
    {
        closed = true;
        foreach (var field in Fields) field.Stop();
        bool secret = false;
        foreach (var field in Secrets)
        {
            secret |= !field.IsEmpty;
            field.Forget();
        }
        // The main button closes the panel when its work is done.
        if (!sending && IsChanged) Keep(secret);
    }

    /// <summary>
    /// Keep the form when its panel is closed before the task is done. The page then says "Unfinished", with a button that opens the panel again and one that forgets it.
    /// </summary>
    public void Keep(ListPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        this.page = () => page.Notices;
    }

    /// <summary>The same with a page of an <see cref="AppShell"/>.</summary>
    public void Keep(AppPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        this.page = () => page.Notices;
    }

    private void Keep(bool secret = false)
    {
        Unfinished?.Invoke();
        if (page is null || panel is not { } side || layout is not { } place || kept is not null) return;
        bar = page();
        kept = new Notice
        {
            Outcome = Outcome.Information,
            Title = Lang.Say("form.unfinished", side.Title),
            Message = Lang.Say(secret ? "form.keptNoSecret" : "form.kept"),
            Action = new Command(Lang.Say("form.continue"), () => { place.Open(side); }).Button(),
            OtherAction = new Command(Lang.Say("form.dismiss"), Forget).Button()
        };
        bar.Add(kept);
    }

    private void Release()
    {
        if (kept is not null) bar?.Remove(kept);
        (kept, bar) = (null, null);
    }

    /// <summary>Forget what was entered: every value is again what it was at the start, and every secret is empty.</summary>
    public void Forget()
    {
        if (start is not null)
            foreach (var input in Inputs.Of(this).ToArray()) Inputs.Put(input, start.GetValueOrDefault(input));
        foreach (var field in Fields) field.Clean();
        Error = "";
        Release();
    }
}
