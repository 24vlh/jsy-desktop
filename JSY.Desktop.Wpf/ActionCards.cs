using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// A few ways of the same rank that act at once, as cards beside each other: "Open a disk", "Create a disk", "Find disks", "Restore a backup". One press begins, without a choice before it and a button after it.
/// All cards are equally wide and high. Without the room for that, four stand in two lines and then below each other. An arrow shows that a card acts. The cards of <see cref="Choice.Cards"/> have a ring, because they only choose.
/// </summary>
/// <remarks>Make each from a <see cref="Command"/>: <c>new LineButton(open, "One or several files that exist")</c>. It then shows its work, says why it is not possible and tells an error in its place.</remarks>
public sealed class ActionCards : Decorator
{
    public ActionCards(params LineButton[] ways)
    {
        ArgumentNullException.ThrowIfNull(ways);
        foreach (var way in ways) way.SetResourceReference(StyleProperty, "JsyActionCard");
        Child = new CardRow(ways);
    }
}
