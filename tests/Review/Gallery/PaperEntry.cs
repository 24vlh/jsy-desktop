using System.Windows.Controls;
using Gallery;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Types two right groups and one with a wrong letter into the field for a code from paper.</summary>
internal static class PaperEntry
{
    public static void Type(Screen screen)
    {
        TextBox[] boxes = [.. screen.All<TextBox>().Where(box => Checks.Parts<PaperCodeField>(screen.Window).Any(field => field.IsAncestorOf(box)))];
        string[] groups = [.. FormsPage.Groups];
        (boxes[0].Text, boxes[1].Text, boxes[2].Text) = (groups[0], groups[1], groups[2][..3] + groups[0][3..]);
        boxes[2].Focus();
    }
}
