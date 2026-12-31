using System.IO;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;

namespace Jsy.Desktop.Testing;

/// <summary>
/// One thing in a picture that a person can press, and where it is. With it a review leads from one picture to the next, and a list of the functions finds the buttons that no function names.
/// <see cref="Pictures.Run"/> writes them beside each picture, in a file with the same name and the ending <see cref="Ending"/>.
/// What is switched off, scrolled away or covered is left out, and so are the buttons of the window itself, of a scroll bar and of a slider.
/// </summary>
/// <param name="Text">The whole name, as a screen reader says it.</param>
/// <param name="Kind">"button", "menu" for a line of an open menu, "choice" for a tick box, a switch, a filter, a radio button or a list to choose from, "tab", "link" or "row".</param>
/// <param name="X">The place in percent of the picture, from its top left corner.</param>
public sealed record Pressable(string Text, string Kind, double X, double Y, double W, double H)
{
    /// <summary>What the file of a picture is called after the name of the picture.</summary>
    public const string Ending = ".press.json";

    /// <summary>What stands on it, when the name says more: "Browse…" for "Browse… Folder", or "Less" for the arrow "Less, Port". Null when both are the same or when it shows only a symbol.</summary>
    public string? On { get; init; }

    /// <summary>The words of the application that it was made from, when a part of them changes: "More for {0}" for "More for projects". It is about <see cref="On"/> where that says less than the name.</summary>
    public string? From { get; init; }

    /// <summary>A row of a list, or its tick. What it is called is content and no name of a function.</summary>
    public bool Row { get; init; }

    private static readonly JsonSerializerOptions Form = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true
    };

    internal static string Write(Pressable[] all) => JsonSerializer.Serialize(all, Form);

    /// <summary>What the file beside a picture says.</summary>
    /// <param name="file">The picture or its file with <see cref="Ending"/>.</param>
    public static Pressable[] Read(string file) => JsonSerializer.Deserialize<Pressable[]>(File.ReadAllText(file.EndsWith(Ending, StringComparison.Ordinal) ? file : Path.ChangeExtension(file, null) + Ending), Form)!;

    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint window);

    /// <summary>Everything that can be pressed in the picture of this window now, also in its open menus and in a question before it.</summary>
    public static Pressable[] In(Window window) => In(window, []);

    /// <param name="covered">Takes the names of what a person sees and can't press, because something lies over it that shows nothing there, such as a text without words.</param>
    internal static Pressable[] In(Window window, HashSet<string> covered)
    {
        ArgumentNullException.ThrowIfNull(window);
        var area = Pictures.Area(window);
        var all = new List<Pressable>();
        foreach (var source in PresentationSource.CurrentSources.OfType<HwndSource>().ToArray())
        {
            // A question keeps the window behind it from being used.
            if (source.IsDisposed || source.RootVisual is not UIElement { IsVisible: true } root || !IsWindowEnabled(source.Handle)) continue;
            foreach (var part in Checks.Parts<FrameworkElement>(root))
            {
                if (KindOf(part) is { } kind && Place(part, new Rect(part.RenderSize), part) is { } place) Put(Pictures.Name(part), kind, place, part);
                if (part is not TextBlock { IsVisible: true } text) continue;
                foreach (var link in text.Inlines.OfType<Hyperlink>().Where(link => link.IsEnabled))
                    if (Line(text, link) is { } line && Place(text, line, link) is { } spot) Put(Pictures.Name(link), "link", spot, null);
            }

            // A link inside a text has no part of its own. When it goes on in the next line, its first line stands for it.
            static Rect? Line(TextBlock text, Hyperlink link)
            {
                Rect first = link.ContentStart.GetCharacterRect(LogicalDirection.Forward), last = link.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                if (first.IsEmpty || last.IsEmpty) return null;
                return new Rect(first.TopLeft, new Point(Math.Max(last.Top > first.Top + 1 ? text.ActualWidth : last.Right, first.Left), first.Bottom));
            }

            // Where a person sees it on the screen, when a press there reaches it.
            Rect? Place(FrameworkElement part, Rect seen, DependencyObject named)
            {
                for (Visual at = part; ; at = (Visual)VisualTreeHelper.GetParent(at))
                {
                    if (VisualTreeHelper.GetClip(at) is { } clip) seen.Intersect(clip.Bounds);
                    if (seen.IsEmpty || at == root) break;
                    seen = at.TransformToAncestor((Visual)VisualTreeHelper.GetParent(at)).TransformBounds(seen);
                }
                if (seen.IsEmpty || seen.Width < 4 || seen.Height < 4) return null;
                var middle = new Point(seen.X + seen.Width / 2, seen.Y + seen.Height / 2);
                var pixel = root.PointToScreen(middle);
                if (!TestWindow.IsInFront(source.Handle, (int)pixel.X, (int)pixel.Y)) return null;
                var hit = root.InputHitTest(middle) as DependencyObject;
                if (!Holds(part, hit))
                {
                    if (hit is not null && Cover(hit, part) is { } cover && !Shows(cover, root, middle))
                        covered.Add((named is Hyperlink link ? Pictures.Name(link) : Pictures.Name(part)) is { Length: > 0 } name ? name : part.GetType().Name);
                    return null;
                }
                return new Rect(root.PointToScreen(seen.TopLeft), root.PointToScreen(seen.BottomRight));
            }
        }
        return [.. all];

        void Put(string name, string kind, Rect place, FrameworkElement? part)
        {
            place.Intersect(new Rect(area.Left, area.Top, area.Width, area.Height));
            if (place.IsEmpty || name.Length == 0) return;
            bool row = kind == "row" || kind == "choice" && Above(part!).Any(around => around is ListBoxItem);
            string? on = row || part is null ? null : Standing(part, name);
            all.Add(new(name, kind, Share(place.X - area.Left, area.Width), Share(place.Y - area.Top, area.Height), Share(place.Width, area.Width), Share(place.Height, area.Height))
            {
                Row = row, On = on, From = row ? null : Lang.SourceOf(on ?? name)
            });
        }
        static double Share(double part, double whole) => Math.Round(100 * part / whole, 2);
    }

    private static string? KindOf(FrameworkElement part) => part is not Control { IsVisible: true, IsEnabled: true } control || IsPiece(control) ? null : part switch
    {
        ListBoxItem => control.Focusable ? "row" : null,
        TabItem => "tab",
        MenuItem => "menu",
        // What it shows is the answer. Its name says what the answer is about.
        ComboBox => "choice",
        // It shows or hides what stands below it and decides nothing.
        ToggleButton { TemplatedParent: Expander } => "button",
        ToggleButton => "choice",
        // Minimise, maximise and close are in every window.
        ButtonBase => part.Style is { } style && style == part.TryFindResource("JsyCaption") ? null : "button",
        _ => null
    };

    /// <summary>
    /// A control is often built from others. The arrow of a list to choose from does what the list itself does, so only the list counts, and scrolling is no function.
    /// The eye of a password, the cross of a search and the head of what folds away do something of their own.
    /// </summary>
    private static bool IsPiece(Control part) => part.TemplatedParent is Control around && (around is RangeBase || KindOf(around) is not null);

    private static bool Holds(FrameworkElement part, DependencyObject? hit) => hit is not null && (hit == part || Above(hit).Contains(part));

    /// <summary>The whole thing that lies over the part. Null when nothing does and the part only lets the press through to what is around it.</summary>
    private static Visual? Cover(DependencyObject hit, FrameworkElement part)
    {
        var around = Above(part).ToHashSet();
        return around.Contains(hit) ? null : Above(hit).Prepend(hit).TakeWhile(each => !around.Contains(each)).OfType<Visual>().LastOrDefault();
    }

    /// <summary>A person sees something of it at this place: a field, a line, a picture or words.</summary>
    private static bool Shows(Visual cover, Visual root, Point at)
    {
        if (cover is UIElement { IsVisible: false } or UIElement { Opacity: 0 }) return false;
        if (root.TransformToDescendant(cover)?.TryTransform(at, out var inside) == true && Draws(VisualTreeHelper.GetDrawing(cover), inside)) return true;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(cover); i++)
            if (VisualTreeHelper.GetChild(cover, i) is Visual child && Shows(child, root, at)) return true;
        return false;

        static bool Draws(Drawing? drawing, Point at) => drawing switch
        {
            null => false,
            DrawingGroup group => group.Opacity > 0 && (group.Transform?.Inverse?.Transform(at) ?? at) is var inside && group.Children.Any(child => Draws(child, inside)),
            GeometryDrawing shape => IsSeen(shape.Brush) && shape.Geometry.FillContains(at) || IsSeen(shape.Pen?.Brush) && shape.Geometry.StrokeContains(shape.Pen, at),
            _ => drawing.Bounds.Contains(at)
        };
        static bool IsSeen(Brush? brush) => brush is { Opacity: > 0 } and not SolidColorBrush { Color.A: 0 };
    }

    /// <summary>What stands around it. A piece of a text is no visual, so its way begins in the text.</summary>
    private static IEnumerable<DependencyObject> Above(DependencyObject part)
    {
        for (var around = Up(part); around is not null; around = Up(around)) yield return around;
        static DependencyObject? Up(DependencyObject from) => from is Visual ? VisualTreeHelper.GetParent(from) : LogicalTreeHelper.GetParent(from);
    }

    /// <summary>The words that stand on a button and with which its name begins.</summary>
    private static string? Standing(FrameworkElement part, string name)
    {
        if (Accessibility.WordOf(part) is { } word) return word;
        string words = Plain(string.Join(' ', Checks.Parts<TextBlock>(part).Where(text => text.IsVisible && text.Text.Any(char.IsLetterOrDigit)).Select(text => text.Text))), whole = Plain(name);
        return words.Length > 0 && whole.Length > words.Length && whole.StartsWith(words, StringComparison.Ordinal) && whole[words.Length] is ' ' or ',' or ':' ? words : null;
    }

    /// <summary>Without the signs that only hold a line together or say where it may break.</summary>
    private static string Plain(string words) => string.Join(' ', words.Replace("\ufeff", "").Replace("\u200b", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
