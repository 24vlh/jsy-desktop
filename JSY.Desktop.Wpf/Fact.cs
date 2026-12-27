using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A small name with its value below, for example "Location" and a path. A copy button and other small buttons stand at the right.
/// With <see cref="IsSecret"/> the value shows only on request and hides again by itself.
/// </summary>
public sealed class Fact : Border
{
    private readonly TextBlock name, text = Words.Body("");
    private readonly Cluster buttons = new() { Visibility = Visibility.Collapsed };
    private Button[] actions = [];
    private CopyButton? copy;
    private ShowButton? show;
    /// <summary>The person has already asked for the value, but it is not in a window yet.</summary>
    private bool wanted;
    private DispatcherTimer? pause;
    private State state;
    private string value = "";

    /// <param name="name">What the value is, for example "Fingerprint".</param>
    public Fact(string name, string value = "") : this(name, null, value) { }

    /// <summary>With your own element as the value, for example a <see cref="RowState"/>.</summary>
    public Fact(string name, FrameworkElement value) : this(name, value ?? throw new ArgumentNullException(nameof(value)), "") { }

    private Fact(string name, FrameworkElement? own, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.name = Words.Small(name);
        text.SetResourceReference(TextBlock.ForegroundProperty, "text");
        Child = new Ends(new StackPanel { Children = { this.name, own ?? text } }, buttons);
        AutomationProperties.SetName(this, name);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsSecret) return;
            Reveal(IsVisible && wanted);
            wanted = false;
        };
        Value = value;
    }

    /// <summary>The text below the name, which the copy button takes. With an element of your own the text does not show and is only for copying.</summary>
    public string Value
    {
        get => value;
        set
        {
            this.value = value ?? "";
            Draw();
            Offer();
        }
    }

    /// <summary>
    /// Show dots in place of the value until the person asks for it. It hides again after <see cref="ShowFor"/>, and at once when it is out of sight:
    /// the panel closed, another page opened or the application locked. A copy works while it is hidden and stays out of the clipboard history of Windows.
    /// While it shows, screen pictures, screen sharing and remote control see a black window.
    /// </summary>
    public bool IsSecret
    {
        get => show is not null;
        set
        {
            if (IsSecret == value) return;
            show = value ? new ShowButton(name.Said()) : null;
            if (show is not null) show.Click += (_, _) => Reveal(!IsShown);
            if (copy is not null) copy.IsSecret = value;
            AutomationProperties.SetLiveSetting(text, value ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
            Reveal(false);
            Place();
        }
    }

    /// <summary>How long a secret value stays in view. The usual time is 30 seconds.</summary>
    public TimeSpan ShowFor { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The person can read the value now.</summary>
    public bool IsShown => show is null || show.IsOn;

    /// <summary>
    /// Show a secret value at once and for the usual time, because the person has just typed the password for it. A second press would only ask again.
    /// Before the value is in a window it waits for that. Never call it without such a wish.
    /// </summary>
    public void Show()
    {
        if (IsSecret && IsVisible) Reveal(true);
        else wanted = IsSecret;
    }

    /// <summary>Hide a secret value now.</summary>
    public void Hide()
    {
        wanted = false;
        Reveal(false);
    }

    private void Reveal(bool on)
    {
        pause?.Stop();
        if (show is null)
        {
            Draw();
            return;
        }
        bool news = show.IsOn != on;
        if (on) ScreenShield.Raise(this);
        show.IsOn = on;
        Draw();
        if (!on) ScreenShield.Lower(this);
        // The person asked for it, so a screen reader reads it at once.
        if (news && on) Accessibility.Announce(text);
        if (!on) return;
        if (pause is null)
        {
            pause = Clocks.New();
            pause.Tick += (_, _) => Reveal(false);
        }
        pause.Interval = ShowFor;
        pause.Start();
    }

    private void Draw()
    {
        // Always the same number of dots, so they say nothing about the length.
        text.Text = IsShown || value.Length == 0 ? value : "••••••••";
        AutomationProperties.SetName(text, IsShown || value.Length == 0 ? "" : Lang.Say("fact.hidden"));
        if (IsWhole) AutomationProperties.SetName(this, Whole);
    }

    /// <summary>The colour of the text. Only Caution and Error differ from normal text.</summary>
    public State State
    {
        get => state;
        set
        {
            state = value;
            text.SetResourceReference(TextBlock.ForegroundProperty, Tone.Words(value));
        }
    }

    /// <summary>The name and the value are read together, as one line of an answer.</summary>
    internal bool IsWhole { get; set { field = value; Draw(); } }

    /// <summary>It belongs to an answer from before the check that runs now.</summary>
    internal bool IsMuted { set => text.SetResourceReference(TextBlock.ForegroundProperty, value ? "text-muted" : Tone.Words(state)); }

    internal string Whole => value.Length > 0 && IsShown ? $"{name.Said()}: {value}" : name.Said();

    /// <summary>Offer a button that copies the value and then says so in its place.</summary>
    public bool CanCopy
    {
        get => copy is not null;
        set
        {
            if (CanCopy == value) return;
            copy = value ? new CopyButton(name.Said(), () => Value) { IsSecret = IsSecret } : null;
            Place();
        }
    }

    /// <summary>Small buttons at the right, after the one that copies. They get the look of links.</summary>
    public void SetButtons(params Button[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        this.actions = [.. actions];
        foreach (var action in actions) SmallLink(action);
        Place();
    }

    internal static void SmallLink(Button button)
    {
        button.SetResourceReference(StyleProperty, "Link");
        button.FontSize = 14;
        TextBlock.SetLineHeight(button, 20);
    }

    private void Place()
    {
        bool held = buttons.IsKeyboardFocusWithin;
        buttons.Children.Clear();
        if (show is not null) buttons.Children.Add(show);
        if (copy is not null) buttons.Children.Add(copy);
        foreach (var action in actions) buttons.Children.Add(action);
        Offer();
        if (held && !Accessibility.Holds(this)) Accessibility.HandOn(this);
    }

    private void Offer()
    {
        foreach (var button in (Button?[])[show, copy])
        {
            if (button is null) continue;
            if (Value.Length == 0 && button.IsKeyboardFocusWithin) Accessibility.HandOn(this);
            button.Visibility = Value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        buttons.Visibility = Value.Length > 0 && (show is not null || copy is not null) || actions.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>Show and Hide in one place. Both words have their room, so nothing beside the button moves.</summary>
internal sealed class ShowButton : Button
{
    private readonly TextBlock off = new() { TextAlignment = TextAlignment.Right }, on = new() { TextAlignment = TextAlignment.Right, Visibility = Visibility.Hidden };
    private readonly string what;

    public ShowButton(string what)
    {
        this.what = what;
        Fact.SmallLink(this);
        (off.Text, on.Text) = (Lang.Say("fact.show"), Lang.Say("fact.hide"));
        Content = new Grid { Children = { off, on } };
        // Whoever works on this computer from elsewhere has to know it before.
        AutomationProperties.SetHelpText(this, Lang.Say("shield.before"));
        ContextHelp.Set(this, Lang.Say("shield.before"));
        IsOn = false;
    }

    public bool IsOn
    {
        get;
        set
        {
            field = value;
            (off.Visibility, on.Visibility) = value ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Hidden);
            AutomationProperties.SetName(this, $"{(value ? on : off).Text} {what}");
        }
    }
}

/// <summary>A small button that copies a text and says so in its place for two seconds.</summary>
public sealed class CopyButton : Button
{
    private readonly Func<string> text;
    private readonly string what, words;
    private readonly TextBlock before = new() { TextAlignment = TextAlignment.Right }, after = new() { TextAlignment = TextAlignment.Right, Visibility = Visibility.Hidden };
    private DispatcherTimer? pause;

    /// <summary>Another program can hold the clipboard. Then nothing was copied, and the button says that.</summary>
    private static string CopyText => Lang.Say("copy.copy");
    private static string CopiedText => Lang.Say("copy.copied");
    private static string FailedText => Lang.Say("copy.failed");

    /// <param name="what">What it copies, for a screen reader, for example "Fingerprint".</param>
    /// <param name="text">The text, asked for when the button is pressed.</param>
    public CopyButton(string what, Func<string> text) : this(what, text, CopyText) { }

    /// <param name="words">Other words than "Copy", for example "Copy all".</param>
    public CopyButton(string what, Func<string> text, string words)
    {
        this.words = words ?? throw new ArgumentNullException(nameof(words));
        this.what = what ?? throw new ArgumentNullException(nameof(what));
        this.text = text ?? throw new ArgumentNullException(nameof(text));
        Fact.SmallLink(this);
        before.Text = words;
        after.Text = CopiedText;
        // Both words have their room from the start, so nothing beside the button moves.
        Content = new Grid { Children = { before, after } };
        AutomationProperties.SetName(this, $"{words} {what}".TrimEnd());
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Unloaded += (_, _) => Show(null);
    }

    /// <summary>The text stays out of the clipboard history of Windows, out of its cloud and away from programs that watch the clipboard.</summary>
    public bool IsSecret { get; set; }

    protected override void OnClick()
    {
        base.OnClick();
        Show(SafeClipboard.Put(text(), IsSecret) ? CopiedText : FailedText);
    }

    private void Show(string? result)
    {
        pause?.Stop();
        after.Text = result ?? CopiedText;
        (before.Visibility, after.Visibility) = result is null ? (Visibility.Visible, Visibility.Hidden) : (Visibility.Hidden, Visibility.Visible);
        AutomationProperties.SetName(this, result ?? $"{words} {what}".TrimEnd());
        if (result is null) return;
        Accessibility.Announce(this);
        if (pause is null)
        {
            pause = Clocks.New(TimeSpan.FromSeconds(2));
            pause.Tick += (_, _) => Show(null);
        }
        pause.Start();
    }
}
