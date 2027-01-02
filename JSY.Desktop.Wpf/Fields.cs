using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>What a page does with its fields and answers beyond showing them: go on with Enter, put the keyboard somewhere, bring something into view.</summary>
public static class Fields
{
    /// <summary>
    /// Do something when the person presses Enter in this field, for example open the only record that a <see cref="SearchField"/> found. It comes before the main button of a <see cref="SidePanel"/>.
    /// A held key does it once. A field with several lines keeps Enter for its text.
    /// </summary>
    /// <param name="go">Return false when Enter means nothing now. The panel around the field then has it.</param>
    public static void OnEnter(UIElement field, Func<bool> go)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(go);
        field.KeyDown += (_, e) =>
        {
            if (Inputs.IsEnter(e) && go()) e.Handled = true;
        };
    }

    /// <summary>The same with a command. While it is off or hidden, Enter goes on to the panel around the field.</summary>
    public static void OnEnter(UIElement field, Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        OnEnter(field, () =>
        {
            if (command.Off is not null || command.IsHidden) return false;
            _ = command.Run(field);
            return true;
        });
    }

    /// <summary>
    /// Give a field the keyboard, for example after a press on "Search for it". A field that is not on the screen yet gets it as soon as it is.
    /// </summary>
    /// <param name="text">Puts this text into it, all of it chosen, so typing replaces it. Null leaves what stands there.</param>
    public static void Focus(Control field, string? text = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (text is not null) (field as TextBox ?? throw new ArgumentException("Only a TextBox takes a text.", nameof(field))).Text = text;
        Once(field, () =>
        {
            field.Focus();
            if (text is not null) ((TextBoxBase)field).SelectAll();
        });
    }

    /// <summary>
    /// Bring a part of a page or a panel into view from its beginning, for example the answer to a question that was asked further up. What shows already does not move, and the keyboard stays where it is.
    /// It stays in view when buttons come below it or something above it grows afterwards, until the person scrolls.
    /// </summary>
    public static void BringIntoView(FrameworkElement part)
    {
        ArgumentNullException.ThrowIfNull(part);
        Once(part, () =>
        {
            Accessibility.Show(part);
            Accessibility.Keep(part);
        });
    }

    private static void Once(FrameworkElement part, Action act)
    {
        // Loaded would not do: a part that is hidden on an open page has been loaded for long.
        if (part.IsVisible) act();
        else part.IsVisibleChanged += Appeared;

        void Appeared(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!part.IsVisible) return;
            part.IsVisibleChanged -= Appeared;
            // After its page has its layout. It can be hidden again by then.
            part.Dispatcher.BeginInvoke(() => Once(part, act), DispatcherPriority.Loaded);
        }
    }
}
