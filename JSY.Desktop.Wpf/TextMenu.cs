using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// The menu that WPF adds to a text field speaks the language of the .NET runtime. This gives it the words of <see cref="Lang"/>.
/// Its types are private to WPF, so Controls.xaml names them through here. If a later WPF renames one, that menu goes back to its WPF look and the menu test fails.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class TextMenu
{
    public static object Menu { get; } = Find("EditorContextMenu");
    public static object Item { get; } = Find("EditorMenuItem");
    public static object Suggestion { get; } = Find("ReconversionMenuItem");

    private static object Find(string name) =>
        typeof(ContextMenu).Assembly.GetType("System.Windows.Documents.TextEditorContextMenu+" + name) ?? (object)name;

    /// <summary>Set by Controls.xaml on every item of that menu.</summary>
    public static readonly DependencyProperty IsNamedProperty = DependencyProperty.RegisterAttached(
        "IsNamed", typeof(bool), typeof(TextMenu), new PropertyMetadata(false, Changed));
    public static bool GetIsNamed(DependencyObject element) => (bool)element.GetValue(IsNamedProperty);
    public static void SetIsNamed(DependencyObject element, bool value) => element.SetValue(IsNamedProperty, value);

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not MenuItem item || e.NewValue is not true) return;
        // WPF may still be making the item.
        if (item.Command is null) item.Loaded += (_, _) => Name(item);
        else Name(item);
    }

    private static void Name(MenuItem item)
    {
        string word = item.Command == ApplicationCommands.Cut ? "text.cut" : item.Command == ApplicationCommands.Copy ? "text.copy"
            : item.Command == ApplicationCommands.Paste ? "text.paste" : "";
        if (word.Length > 0) item.Header = Lang.Say(word);
    }
}
