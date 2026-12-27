using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Takes the pictures for a review: the window alone, and where each button is that leads to another screen.</summary>
internal sealed class Record
{
    public sealed record Link(string Text, string To, double X, double Y, double W, double H, bool Back);
    public sealed record Frame(string File, string Screen, string Size, string Look, string Language, string Colour, double Left, double Top, double Width, double Height, Link[] Links, string[] Parts);

    private readonly List<Frame> frames = [];
    private readonly Pictures pictures;
    private readonly Func<string, string> say;

    /// <param name="say">What the window says now for the words of a link.</param>
    public Record(Func<Window> make, Func<string, string> say) => (pictures, this.say) = (new(make), say);

    /// <param name="links">The words of a button and the screen that it opens. A "&lt;" in front of the screen marks the way back.</param>
    public Record Add(string id, Action<Screen> open, Sizes sizes, (string Words, string To)[] links, double width = 1180, double height = 800, bool inEveryColour = false)
    {
        pictures.Add(id, screen => { open(screen); screen.Wait(150); Note(screen, links); }, sizes, width, height, inEveryColour);
        return this;
    }

    /// <summary>The screens to take: all, those with these IDs, or a share such as "2/3".</summary>
    public static bool IsWanted(string id, int number, string part) => part.Length == 0
        || (part.Split('/') is [var share, var of] ? number % int.Parse(of) == int.Parse(share) - 1 : part.Split(',').Contains(id));

    private void Note(Screen screen, (string Words, string To)[] links)
    {
        var (window, shot) = (screen.Window, screen.Shot!);
        var found = new List<Link>();
        foreach (var (link, to) in links)
        {
            string words = link == Close ? link : say(link.Replace(Tick, "", StringComparison.Ordinal));
            // A row reads all its columns, so its name only begins with these words. The arrow of a panel in a narrow window is called "Back", the cross of a wide one "Close", as the one of the window.
            var part = link.StartsWith(Tick, StringComparison.Ordinal) ? screen.All<CheckBox>().FirstOrDefault(tick => tick.IsVisible && Name(tick) == words)
                : link == Close ? screen.All<SidePanel>().Where(panel => panel.IsVisible).SelectMany(Buttons).FirstOrDefault(button => Name(button) == Lang.Say("panel.close") || Name(button) == Lang.Say("panel.back"))
                : screen.All<Control>().Where(part => part is ButtonBase or TabItem or ListBoxItem).FirstOrDefault(part => Name(part) == words || part is ListBoxItem && Name(part).StartsWith(words + " ", StringComparison.Ordinal));
            if (part is null) { Console.WriteLine($"NO LINK {shot}: {words}"); continue; }
            var at = part.TransformToAncestor(window).TransformBounds(new Rect(part.RenderSize));
            at.Intersect(new Rect(0, 0, window.ActualWidth, window.ActualHeight));
            if (at.IsEmpty || at.Height < 4) { Console.WriteLine($"OUT OF VIEW {shot}: {words}"); continue; }
            found.Add(new(words, to.TrimStart('<'), 100 * at.X / window.ActualWidth, 100 * at.Y / window.ActualHeight, 100 * at.Width / window.ActualWidth, 100 * at.Height / window.ActualHeight, to.StartsWith('<')));
        }
        // Pictures.Save begins 20 points outside the window, or at the corner of the screen when the window fills it. Then the edge of the window lies outside the picture.
        var corner = window.PointToScreen(default);
        var start = window.WindowState == WindowState.Maximized ? default : window.PointToScreen(new Point(-20, -20));
        double left = corner.X - Math.Max(0, start.X), top = corner.Y - Math.Max(0, start.Y);
        frames.Add(new($"{shot}.png", shot.Name, shot.Size.ToString(), shot.Look.ToString(), shot.Language, (shot.Colour ?? AppStart.Current!.Options.Accent).ToString(), Math.Max(0, left), Math.Max(0, top), window.ActualWidth + Math.Min(0, left) * 2, window.ActualHeight + Math.Min(0, top) * 2, [.. found], Parts()));
    }

    /// <summary>The parts of the library that somebody sees now, also in a menu or a question. So a script can say which part has no picture.</summary>
    private static string[] Parts()
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var root in PresentationSource.CurrentSources.OfType<PresentationSource>().Select(source => source.RootVisual).OfType<FrameworkElement>())
        {
            var whole = new Rect(root.RenderSize);
            void Look(DependencyObject part)
            {
                if (part is FrameworkElement { IsVisible: true } element && element.ActualHeight > 0 && element.GetType() is var kind && kind.Assembly == typeof(Theme).Assembly
                    && (element == root || whole.IntersectsWith(element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize))))) names.Add(kind.Name.Split('`')[0]);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) Look(VisualTreeHelper.GetChild(part, i));
            }
            Look(root);
        }
        return [.. names];
    }

    private const string Close = "Close the panel", Tick = "Tick ";

    private static IEnumerable<Control> Buttons(DependencyObject part)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
        {
            var child = VisualTreeHelper.GetChild(part, i);
            if (child is Button { IsVisible: true } button) yield return button;
            foreach (var inner in Buttons(child)) yield return inner;
        }
    }

    private static string Name(Control part) => UIElementAutomationPeer.CreatePeerForElement(part)?.GetName() ?? "";

    /// <param name="only">The looks, sizes and languages to take, each as the words of a list. Without them all.</param>
    public int Run(string folder, string part, params string[] only)
    {
        int wrong = pictures.Run(folder, part, only.Length > 0 ? Enum.Parse<Looks>(only[0]) : Looks.All, only.Length > 1 ? Enum.Parse<Sizes>(only[1]) : Sizes.All, only.Length > 2 ? only[2].Split(',') : []);
        foreach (var frame in frames)
        {
            string file = Path.Combine(folder, frame.File);
            if (!File.Exists(file)) continue;
            var whole = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var window = new CroppedBitmap(whole, new Int32Rect((int)frame.Left, (int)frame.Top, Math.Min((int)frame.Width, whole.PixelWidth - (int)frame.Left), Math.Min((int)frame.Height, whole.PixelHeight - (int)frame.Top)));
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(window) } };
            using var target = File.Create(file);
            encoder.Save(target);
        }
        File.WriteAllText(Path.Combine(folder, $"frames-{part.Replace('/', '-').Replace(',', '-')}.json"), JsonSerializer.Serialize(frames));
        return wrong;
    }
}
