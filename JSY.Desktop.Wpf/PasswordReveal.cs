using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// The button in every password field that shows and hides the text. Controls.xaml puts it there.
/// The text can be changed while it shows. It is hidden again when the field is cleared, switched off or no longer visible.
/// </summary>
public sealed class PasswordReveal : Button
{
    /// <summary>What a screen reader calls the button while the text is hidden.</summary>
    private static string ShowText => Lang.Say("password.show");

    /// <summary>What a screen reader calls the button while the text shows.</summary>
    private static string HideText => Lang.Say("password.hide");

    /// <summary>Set it to false on a password field that must never show its text.</summary>
    public static readonly DependencyProperty IsOfferedProperty = DependencyProperty.RegisterAttached(
        "IsOffered", typeof(bool), typeof(PasswordReveal), new FrameworkPropertyMetadata(true));
    public static bool GetIsOffered(DependencyObject element) => (bool)element.GetValue(IsOfferedProperty);
    public static void SetIsOffered(DependencyObject element, bool value) => element.SetValue(IsOfferedProperty, value);

    private readonly Symbol icon = new("eye", 18);
    private PasswordBox? shown;
    private TextBox? text;

    public PasswordReveal()
    {
        SetResourceReference(StyleProperty, "JsyBareButton");
        SetResourceReference(FocusVisualStyleProperty, "JsyKeyboardFocus");
        SetResourceReference(MinWidthProperty, "target");
        (Content, Padding, Margin, MinHeight) = (icon, new Thickness(0), new Thickness(0), 0);
        IsVisibleChanged += (_, _) => { if (!IsVisible) Hide(); };
        IsEnabledChanged += (_, _) => { if (!IsEnabled) Hide(); };
        Describe();
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (TemplatedParent is not PasswordBox box) return;
        if (shown is null) Show(box);
        else Hide();
        // A pointer user goes on typing. A keyboard user stays on the button.
        if (InputManager.Current.MostRecentInputDevice is not KeyboardDevice) Write(box);
    }

    private void Show(PasswordBox box)
    {
        if (box.Template.FindName("PART_Shown", box) is not Decorator place || box.Template.FindName("PART_ContentHost", box) is not UIElement host) return;
        text = new TextBox
        {
            Text = box.Password, MaxLength = box.MaxLength, IsUndoEnabled = false, TabIndex = 0, // Before the button, like the field itself.
            Padding = box.Padding, VerticalContentAlignment = box.VerticalContentAlignment
        };
        text.SetResourceReference(StyleProperty, "JsyShownText");
        InputMethod.SetIsInputMethodEnabled(text, false);
        AutomationProperties.SetName(text, AutomationProperties.GetName(box));
        AutomationProperties.SetLabeledBy(text, AutomationProperties.GetLabeledBy(box));
        text.TextChanged += Typed;
        box.PasswordChanged += Changed;
        box.GotKeyboardFocus += Focused;
        // Otherwise Shift+Tab from the text would stop at the field around it and come straight back.
        box.SetCurrentValue(KeyboardNavigation.IsTabStopProperty, false);
        host.Visibility = Visibility.Hidden;
        place.Child = text;
        shown = box;
        Describe();
    }

    private void Hide()
    {
        if (shown is not { } box || text is not { } old) return;
        bool typing = old.IsKeyboardFocusWithin;
        (shown, text) = (null, null);
        box.PasswordChanged -= Changed;
        box.GotKeyboardFocus -= Focused;
        box.SetCurrentValue(KeyboardNavigation.IsTabStopProperty, true);
        if (box.Template.FindName("PART_ContentHost", box) is UIElement host) host.Visibility = Visibility.Visible;
        if (typing && box.IsVisible && box.IsEnabled) Write(box);
        if (box.Template.FindName("PART_Shown", box) is Decorator place) place.Child = null;
        old.TextChanged -= Typed;
        old.Clear();
        Describe();
    }

    /// <summary>Continue at the end of the text, in the field that shows now.</summary>
    private void Write(PasswordBox box)
    {
        if (text is null)
        {
            box.Focus();
            EditingCommands.MoveToDocumentEnd.Execute(null, box);
        }
        else
        {
            text.UpdateLayout();
            text.Focus();
            text.CaretIndex = text.Text.Length;
        }
    }

    private void Typed(object sender, TextChangedEventArgs e)
    {
        if (shown is not null && text is not null && shown.Password != text.Text) shown.Password = text.Text;
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (shown is null || text is null || shown.Password == text.Text) return;
        // Not typed here, so the app has set or cleared the password.
        if (shown.Password.Length == 0) Hide();
        else text.Text = shown.Password;
    }

    private void Focused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus == shown) text?.Focus();
    }

    private void Describe()
    {
        string label = shown is null ? ShowText : HideText;
        icon.Glyph = shown is null ? "eye" : "eyeOff";
        AutomationProperties.SetName(this, label);
        ToolTip = label;
    }
}
