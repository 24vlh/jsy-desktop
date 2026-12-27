using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>The wheel moves what a person reads. It never changes a value.</summary>
internal static class Wheel
{
    /// <summary>
    /// A closed drop-down of WPF takes the wheel for a choice while it has the keyboard. After a choice the pointer still lies over it, so whoever scrolls on would change the answer without a sign.
    /// WPF does that in a handler of its own that no derived class can reach, so the wheel has to be passed on before it.
    /// </summary>
    static Wheel() => EventManager.RegisterClassHandler(typeof(ComboBox), Mouse.PreviewMouseWheelEvent, new MouseWheelEventHandler((sender, e) =>
    {
        var box = (ComboBox)sender;
        if (box.IsDropDownOpen) return;
        Pass(e, box, VisualTreeHelper.GetParent(box) as UIElement);
    }));

    public static void Enter() { }

    /// <summary>Another part gets the turn in place of the one below the pointer.</summary>
    public static void Pass(MouseWheelEventArgs e, UIElement from, UIElement? to)
    {
        e.Handled = true;
        to?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = Mouse.MouseWheelEvent, Source = from });
    }
}
