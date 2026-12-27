using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>Text in the five sizes of the look. The headings are also headings for a screen reader. In XAML use the styles, for example SectionText.</summary>
public static class Words
{
    /// <summary>The font of every word. It comes with the library. Text that shows without the styles, for example in a drawing of your own, takes it from here.</summary>
    public static readonly FontFamily Font = Plex();

    /// <summary>
    /// In a list of names WPF reads a comma as the end of one, and such an address has three. So the names come after the address and not in it.
    /// Otherwise the next font of the list takes its place, and nothing says so.
    /// </summary>
    private static FontFamily Plex()
    {
        // Only after its class Application came to life WPF knows an address that begins with "pack".
        RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        return new FontFamily(new Uri("pack://application:,,,/"), "/JSY.Desktop.Wpf;component/Fonts/#IBM Plex Sans, Segoe UI");
    }

    /// <summary>The name of a page.</summary>
    public static TextBlock Title(string text) => Make(text, "TitleText");

    /// <summary>The heading of a large part of a page.</summary>
    public static TextBlock Heading(string text) => Make(text, "HeadingText");

    /// <summary>The heading of a section, for example inside a <see cref="SidePanel"/>.</summary>
    public static TextBlock Section(string text) => Make(text, "SectionText");

    /// <summary>The first sentences of a page.</summary>
    public static TextBlock Lead(string text) => Make(text, "LeadText");

    public static TextBlock Body(string text, bool muted = false) => Make(text, "BodyText", muted);

    /// <summary>An explanation or another detail.</summary>
    public static TextBlock Small(string text, bool muted = true) => Make(text, "SmallText", muted);

    private static TextBlock Make(string text, string style, bool muted = false) => Dress(new RunningText { Text = text }, style, muted);

    internal static TextBlock Dress(TextBlock block, string style, bool muted)
    {
        block.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (muted) block.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
        return block;
    }
}

/// <summary>The colour and the symbol of a state.</summary>
internal static class Tone
{
    public static (string Colour, string Glyph) Of(State state) => state switch
    {
        State.Active => ("positive", "check"),
        State.Caution => ("warning", "warning"),
        State.Error => ("negative", "error"),
        State.Inactive => ("text-muted", "neverDone"),
        _ => ("info", "information")
    };

    /// <summary>Only what needs attention has coloured words.</summary>
    public static string Words(State state, string usual = "text") => state is State.Caution or State.Error ? Of(state).Colour : usual;
}

/// <summary>
/// The name of a control for a screen reader, as a key of <see cref="Lang"/>, for a template in XAML: <c>j:Say.Name="scroll.up"</c>.
/// WPF reads the words of a template only once. This looks them up for every control that is made, so a window that is made again in another language has the right ones.
/// </summary>
public static class Say
{
    public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached("Name", typeof(string), typeof(Say),
        new PropertyMetadata("", (control, e) => AutomationProperties.SetName(control, Lang.Say((string)e.NewValue))));

    public static string GetName(DependencyObject control) => (string)(control ?? throw new ArgumentNullException(nameof(control))).GetValue(NameProperty);
    public static void SetName(DependencyObject control, string key) => (control ?? throw new ArgumentNullException(nameof(control))).SetValue(NameProperty, key);
}
