using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// The padlock in the header of a window whose keys can be locked while everything else stays readable. It says "Locked", or how long the keys stay open.
/// A press unlocks them with your command, or locks them at once. Set it as <see cref="AppHeader.Keys"/>.
/// </summary>
public sealed class KeyButton : Button
{
    private readonly KeyTime keys;
    private readonly Command unlock;
    private readonly SymbolText words = new("lock", "");
    private bool wasOpen;

    /// <param name="unlock">Asks for the secret, for example in a panel with a <see cref="SecretField"/>, and then calls <see cref="KeyTime.Open"/>.</param>
    public KeyButton(KeyTime keys, Command unlock)
    {
        (this.keys, this.unlock) = (keys ?? throw new ArgumentNullException(nameof(keys)), unlock ?? throw new ArgumentNullException(nameof(unlock)));
        // Before the content, see MenuButton.
        SetResourceReference(StyleProperty, "Quiet");
        Content = words;
        // It locks by itself too, so a screen reader hears it.
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Loaded += (_, _) =>
        {
            keys.Changed -= Show;
            keys.Changed += Show;
            Show();
        };
        Unloaded += (_, _) => keys.Changed -= Show;
        Click += (_, _) =>
        {
            if (!keys.IsOpen) _ = unlock.Run(this);
            else keys.Lock();
        };
        Show();
    }

    private void Show()
    {
        bool open = keys.IsOpen;
        bool other = open != wasOpen;
        wasOpen = open;
        words.Glyph = open ? "unlock" : "lock";
        words.State = open ? State.Active : State.Normal;
        words.Text = open ? Lang.Say("keys.open", keys.Until!.Value.ToString("t", Lang.Culture)) : Lang.Say("keys.locked");
        ContextHelp.Set(this, Lang.Say(open ? "keys.lock" : "keys.unlock"));
        AutomationProperties.SetHelpText(this, Lang.Say(open ? "keys.lock" : "keys.unlock"));
        if (other) Accessibility.Announce(this);
    }
}
