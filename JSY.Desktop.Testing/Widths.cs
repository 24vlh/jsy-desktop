using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop.Testing;

/// <summary>
/// Gives a window every width, first growing and then shrinking, and names what goes wrong between the few sizes that somebody looks at:
/// a layout that never comes to rest, because a part changes itself while it is measured, and one that depends on the width from before.
/// WPF repeats a layout about 150 times and then goes on later, for ever. To a person the window hangs.
/// </summary>
internal static class Widths
{
    // Words are made only for a fault. A page has thousands of parts, and it is looked at some hundred times.
    private readonly record struct Place(UIElement Part, Rect Where);

    /// <param name="Faults">Where the layout never rests, and where it depends on the width before.</param>
    /// <param name="Moves">What changes by itself, for example running work, or empty. Then nobody can say what depends on the width before, and only the rest was checked.</param>
    public sealed record Found(string[] Faults, string Moves);

    public static Found Look(Window window, Action<double> resize, int from, int to, int step)
    {
        List<string> faults = [];
        int[] all = [.. Enumerable.Range(0, Math.Max(1, (to - from) / step + 1)).Select(i => from + i * step)];
        List<string> unsteady = [];
        try
        {
            // The first time only the rest counts. Lists make their rows meanwhile, and what waits for later can change the layout too.
            for (int i = 0; i < all.Length && faults.Count < 4; i++)
                if (At(all[i]) is not null && i % 8 == 0) Checks.Rest(window.Dispatcher);
            var shrunk = new Dictionary<int, List<Place>>();
            if (faults.Count == 0) foreach (int width in all.Reverse()) if (At(width) is { } places) shrunk[width] = places;
            foreach (int width in all)
            {
                if (faults.Count > 3 || unsteady.Count > 2 || !shrunk.TryGetValue(width, out var wider)) break;
                if (At(width) is not { } narrower || Different(narrower, wider) is not { } what) continue;
                // Only what comes out the same twice depends on the way there.
                if (Different(From(all[^1], width), wider) is null && Different(From(all[0], width), narrower) is null) faults.Add($"at {width} it depends on the width before: {what}");
                else unsteady.Add($"at {width} {what}");
            }
            return new Found([.. faults], unsteady.Count > 2 ? string.Join(" | ", unsteady) : "");
        }
        finally
        {
            // A width without rest would keep the window busy.
            resize(to);
            window.UpdateLayout();
        }

        List<Place>? From(int start, int width)
        {
            At(start);
            return At(width);
        }

        List<Place>? At(int width)
        {
            resize(width);
            window.UpdateLayout();
            if (Restless(window) is not { } part)
            {
                if (Broken(window) is { } word && !faults.Exists(fault => fault.EndsWith(word, StringComparison.Ordinal))) faults.Add($"at {width} {word}");
                return Places(window);
            }
            string words = $"at {width} the layout never comes to rest, first in {part}";
            if (!faults.Contains(words)) faults.Add(words);
            return null;
        }
    }

    /// <summary>
    /// A word in the name of a record that goes on in the next line, although the row has more than twice its room. Then a column beside it takes too much.
    /// A longer word, a path and a word with a hyphen have to end a line somewhere.
    /// </summary>
    private static string? Broken(DependencyObject part)
    {
        if (part is UIElement { Visibility: not Visibility.Visible }) return null;
        if (part is RecordTitle) return Checks.Parts<TextBlock>(part).FirstOrDefault(text => text.IsVisible && text.Text.Length > 0) is { } name ? Cut(name) : null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            if (Broken(VisualTreeHelper.GetChild(part, i)) is { } inside) return inside;
        return null;

        static string? Cut(TextBlock name)
        {
            if (name.Text.AsSpan().IndexOfAny('/', '\\') >= 0) return null;
            DependencyObject row = name;
            while (row is not (null or ListBoxItem)) row = VisualTreeHelper.GetParent(row);
            if (row is not ListBoxItem { ActualWidth: > 0 } item) return null;
            foreach (System.Text.RegularExpressions.Match word in System.Text.RegularExpressions.Regex.Matches(name.Text, @"[^\s\-\u00AD\u200B]+"))
            {
                Rect At(int letter) => name.ContentStart.GetPositionAtOffset(letter + 1, System.Windows.Documents.LogicalDirection.Forward)?.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward) ?? Rect.Empty;
                var (first, last) = (At(word.Index), At(word.Index + word.Length - 1));
                if (first.IsEmpty || last.IsEmpty || last.Top - first.Top < 1) continue;
                double needs = new FormattedText(word.Value, Lang.Culture, name.FlowDirection, new Typeface(name.FontFamily, name.FontStyle, name.FontWeight, name.FontStretch), name.FontSize, Brushes.Black, 1).Width;
                if (2 * needs < item.ActualWidth) return $"the name \"{name.Text}\" breaks in the middle of \"{word.Value}\"";
            }
            return null;
        }
    }

    /// <summary>The first part that still waits for its layout after the layout ended.</summary>
    private static string? Restless(Visual visual)
    {
        if (visual is UIElement { Visibility: not Visibility.Visible }) return null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
            if (VisualTreeHelper.GetChild(visual, i) is Visual child && Restless(child) is { } inside) return inside;
        return visual is UIElement { IsVisible: true } part && !(part.IsMeasureValid && part.IsArrangeValid) ? Describe(part) : null;
    }

    private static List<Place> Places(Window window)
    {
        var places = new List<Place>();
        Collect(window, default, new Rect(window.RenderSize));
        return places;

        void Collect(Visual visual, Vector at, Rect room)
        {
            if (visual is UIElement { Visibility: not Visibility.Visible }) return;
            at += VisualTreeHelper.GetOffset(visual);
            if (visual is FrameworkElement part && part.RenderSize is { Width: > 0, Height: > 0 } size)
            {
                var where = new Rect(new Point(at.X, at.Y), size);
                // Rows out of view are there or not, as it suits WPF. It also makes some below the end of a list, later, when it has time.
                if (!where.IntersectsWith(room)) return;
                places.Add(new Place(part, where));
                if (part is ScrollContentPresenter || part.ClipToBounds) room.Intersect(where);
            }
            // What turns or slides is somewhere else each time, and so is what somebody scrolled.
            if (visual is UIElement { RenderTransform: { } moved } && !moved.Value.IsIdentity || visual is ScrollViewer { VerticalOffset: > 0 }) return;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                if (VisualTreeHelper.GetChild(visual, i) is Visual child) Collect(child, at, room);
        }
    }

    private static string? Different(List<Place>? one, List<Place>? other)
    {
        if (one is null || other is null) return "nothing to compare";
        for (int i = 0; i < Math.Min(one.Count, other.Count); i++)
        {
            var ((part, a), (second, b)) = (one[i], other[i]);
            // A list gives its rows to other records, so the same kind of part is enough.
            if (part.GetType() != second.GetType()) return $"{Describe(part)} or {Describe(second)}";
            if (Math.Abs(a.X - b.X) > 1 || Math.Abs(a.Y - b.Y) > 1 || Math.Abs(a.Width - b.Width) > 1 || Math.Abs(a.Height - b.Height) > 1) return $"{Describe(part)} {Say(a)} or {Say(b)}";
        }
        return one.Count == other.Count ? null : $"{one.Count} or {other.Count} parts";
    }

    private static string Say(Rect place) => FormattableString.Invariant($"{place.X:0},{place.Y:0} {place.Width:0}x{place.Height:0}");

    /// <summary>The part, the words in it and what stands around it, so somebody finds it in the code.</summary>
    private static string Describe(UIElement part)
    {
        string words = part is TextBlock text ? RunningText.Plain(text.Text) : System.Windows.Automation.AutomationProperties.GetName(part), around = "";
        int named = 0;
        for (var parent = VisualTreeHelper.GetParent(part); parent is not null and not Window && named < 2; parent = VisualTreeHelper.GetParent(parent))
            if (parent.GetType().Assembly != typeof(FrameworkElement).Assembly) (around, named) = ($"{around} in {parent.GetType().Name}", named + 1);
        return part.GetType().Name + (words.Length == 0 ? "" : $" \"{(words.Length > 40 ? words[..40] + "…" : words)}\"") + around;
    }
}
