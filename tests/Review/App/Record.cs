using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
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
    private readonly Dictionary<string, (Tiles Before, Tiles Now)> shown = [];

    /// <summary>Puts a picture from before the screen was opened in place of each right one. So somebody can see that the check below notices it.</summary>
    private static readonly bool TooEarly = Environment.GetEnvironmentVariable("JSY_PICTURES_TOO_EARLY") == "1";

    /// <param name="say">What the window says now for the words of a link.</param>
    public Record(Func<Window> make, Func<string, string> say) => (pictures, this.say) = (new(make), say);

    /// <param name="links">The words of a button and the screen that it opens. A "&lt;" in front of the screen marks the way back.</param>
    public Record Add(string id, Action<Screen> open, Sizes sizes, (string Words, string To)[] links, double width = 1180, double height = 800, bool inEveryColour = false)
    {
        pictures.Add(id, screen =>
        {
            var before = Tiles.Drawn(screen.Window);
            if (TooEarly) Pictures.Save(screen.Window, Early(screen.Shot!));
            open(screen);
            screen.Wait(150);
            InFront(screen.Window);
            Arrive(screen, before);
            Note(screen, links);
        }, sizes, width, height, inEveryColour);
        return this;
    }

    /// <summary>
    /// Windows draws a lighter edge around a window while another program has the keyboard, so the same screen gave two pictures. This one gets the edge of a window in front, whoever is there.
    /// Behind a question the window stays as it is, and the question gets it.
    /// </summary>
    private static void InFront(Window window)
    {
        while (window.OwnedWindows.OfType<Window>().LastOrDefault(owned => owned.IsVisible) is { } above) window = above;
        nint handle = new WindowInteropHelper(window).Handle;
        if (GetForegroundWindow() != handle) SendMessage(handle, 0x0086, 1, 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, int message, nint first, nint second);

    private static string Early(Shot shot) => Path.Combine(Path.GetTempPath(), $"early-{Environment.ProcessId}-{shot}.png");

    /// <summary>
    /// The program can be on the new page while the screen of a busy computer still shows the one before. On 30 December 2026 three pictures of 627 were taken in such a moment.
    /// So this waits until the screen shows what the program draws, at most ten seconds, and says when it had to wait.
    /// </summary>
    private void Arrive(Screen screen, Tiles before)
    {
        string trial = Path.Combine(Path.GetTempPath(), $"trial-{Environment.ProcessId}.png");
        var since = System.Diagnostics.Stopwatch.StartNew();
        for (int looks = 1; ; looks++)
        {
            var now = Tiles.Drawn(screen.Window);
            Pictures.Save(screen.Window, trial);
            var (left, top, width, height) = Place(screen.Window);
            string wrong = Tiles.Of(Cut(trial, left, top, width, height)).Against(before, now, out _);
            if (wrong.Length > 0 && since.ElapsedMilliseconds < 10_000) { screen.Wait(100); continue; }
            if (looks > 1) Console.WriteLine($"  {screen.Shot} {(wrong.Length > 0 ? "is not" : "was")} on the screen after {since.ElapsedMilliseconds} ms");
            shown[screen.Shot + ".png"] = (before, now);
            File.Delete(trial);
            return;
        }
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
        var (left, top, width, height) = Place(window);
        frames.Add(new($"{shot}.png", shot.Name, shot.Size.ToString(), shot.Look.ToString(), shot.Language, (shot.Colour ?? AppStart.Current!.Options.Accent).ToString(), left, top, width, height, [.. found], Parts()));
    }

    /// <summary>Where the window lies in its picture. Pictures.Save begins 20 points outside the window, or at the corner of the screen when the window fills it. Then the edge of the window lies outside the picture.</summary>
    internal static (double Left, double Top, double Width, double Height) Place(Window window)
    {
        var corner = window.PointToScreen(default);
        var start = window.WindowState == WindowState.Maximized ? default : window.PointToScreen(new Point(-20, -20));
        double left = corner.X - Math.Max(0, start.X), top = corner.Y - Math.Max(0, start.Y);
        return (Math.Max(0, left), Math.Max(0, top), window.ActualWidth + Math.Min(0, left) * 2, window.ActualHeight + Math.Min(0, top) * 2);
    }

    private static CroppedBitmap Cut(string file, double left, double top, double width, double height)
    {
        var whole = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        return new CroppedBitmap(whole, new Int32Rect((int)left, (int)top, Math.Min((int)width, whole.PixelWidth - (int)left), Math.Min((int)height, whole.PixelHeight - (int)top)));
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
        var measures = new List<string>();
        foreach (var frame in frames)
        {
            string file = Path.Combine(folder, frame.File), early = Path.Combine(Path.GetTempPath(), $"early-{Environment.ProcessId}-{frame.File}");
            if (!File.Exists(file)) continue;
            if (TooEarly) File.Move(early, file, true);
            var window = Cut(file, frame.Left, frame.Top, frame.Width, frame.Height);
            // The finished picture beside what the program drew. A picture can be sharp and whole and still show the page before, or none.
            string old = Tiles.Of(window).Against(shown[frame.File].Before, shown[frame.File].Now, out string measured);
            measures.Add($"{frame.File}\t{measured}");
            if (old.Length > 0) { wrong++; Console.WriteLine($"OLD PAGE {frame.File}: {old}"); }
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(window) } };
            using var target = File.Create(file);
            encoder.Save(target);
        }
        // A screen with large text comes in a turn of its own, and its list stays beside the first one.
        string mark = part.Replace('/', '-').Replace(',', '-') + (only is [_, "LargeText", ..] ? "-large" : "");
        File.WriteAllText(Path.Combine(folder, $"frames-{mark}.json"), JsonSerializer.Serialize(frames));
        File.WriteAllLines(Path.Combine(folder, $"tiles-{mark}.txt"), measures);
        return wrong;
    }
}

/// <summary>
/// The colours of a window in tiles of ten by ten points. Letters that Windows and WPF smooth in different ways have nearly the same tile, another page has not.
/// Measured with 588 pictures of Windows beside drawings of Wine, whose letters differ most: three that showed the wrong page differed in 24.6 to 29.8 of 100 tiles, right ones in 17.8 at most.
/// Of the tiles that changed with the page, 70 to 100 of 100 were as before in the wrong ones, and 11 at most in the right ones.
/// </summary>
internal sealed class Tiles
{
    private const int Size = 10, Near = 8, Most = 21;
    private readonly int wide, high;
    private readonly double[] colours;
    private readonly bool[] covered;

    private Tiles(BitmapSource picture, IEnumerable<Rect> above)
    {
        var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        (wide, high) = (plain.PixelWidth / Size, plain.PixelHeight / Size);
        (colours, covered) = (new double[wide * high * 3], new bool[wide * high]);
        int line = plain.PixelWidth * 4;
        byte[] points = new byte[line * plain.PixelHeight];
        plain.CopyPixels(points, line, 0);
        for (int y = 0; y < high * Size; y++)
            for (int x = 0; x < wide * Size; x++)
                for (int colour = 0; colour < 3; colour++) colours[(y / Size * wide + x / Size) * 3 + colour] += points[y * line + x * 4 + colour] / (double)(Size * Size);
        foreach (var part in above)
            for (int tile = 0; tile < covered.Length; tile++)
                if (part.IntersectsWith(new Rect(tile % wide * Size, tile / wide * Size, Size, Size))) covered[tile] = true;
    }

    public static Tiles Of(BitmapSource picture) => new(picture, []);

    /// <summary>
    /// What the program draws now, without the screen. A menu, a hint and a question are windows of their own, so what lies under them does not count.
    /// A window that fills the screen has its edge outside it. The picture lacks this edge, so it is cut off here too.
    /// </summary>
    public static Tiles Drawn(Window window)
    {
        window.UpdateLayout();
        var picture = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(window);
        var (_, _, width, height) = Record.Place(window);
        var edge = new Int32Rect((int)((window.ActualWidth - width) / 2), (int)((window.ActualHeight - height) / 2), (int)width, (int)height);
        var corner = window.PointToScreen(new Point(edge.X, edge.Y));
        return new(new CroppedBitmap(picture, edge), PresentationSource.CurrentSources.OfType<HwndSource>().Select(source => source.RootVisual).OfType<FrameworkElement>()
            .Where(root => root != window && root is { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 })
            .Select(root => { var at = new Rect((Point)(root.PointToScreen(default) - corner), root.RenderSize); at.Inflate(30, 30); return at; }));
    }

    private double Apart(Tiles other, int tile) => Enumerable.Range(tile * 3, 3).Max(colour => Math.Abs(colours[colour] - other.colours[colour]));

    /// <summary>Empty when this picture shows <paramref name="now"/>, otherwise what is wrong.</summary>
    public string Against(Tiles before, Tiles now, out string measured)
    {
        measured = "another size";
        if ((wide, high) != (now.wide, now.high)) return $"it has {wide} by {high} tiles and the window {now.wide} by {now.high}";
        int[] open = [.. Enumerable.Range(0, covered.Length).Where(tile => !now.covered[tile])];
        double other = 100.0 * open.Count(tile => Apart(now, tile) > Near) / Math.Max(1, open.Length);
        // Where the page changed, the picture has to be nearer to the new one. So a small change counts too.
        int[] changed = (before.wide, before.high) == (now.wide, now.high) ? [.. open.Where(tile => !before.covered[tile] && before.Apart(now, tile) > Near)] : [];
        int old = changed.Count(tile => Apart(before, tile) < Apart(now, tile));
        measured = FormattableString.Invariant($"{other:0.00} % of {open.Length} tiles are not as drawn, {old} of {changed.Length} changed tiles are as before");
        return other > Most || changed.Length >= 10 && old * 2 > changed.Length ? $"the screen did not show what the program drew. {measured}" : "";
    }
}

/// <summary>Two turns of one program should give the same pictures. So the time stands still and nothing moves while they are taken.</summary>
internal static class Steady
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SystemParametersInfo(int what, int number, nint value, int how);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SystemParametersInfo(int what, int number, out int value, int how);

    public static int Run(Func<int> take)
    {
        // The invented data of the example fits a day in December. In January most of its copies of this year would still lie ahead.
        Validity.Today = Lang.Clock = new DateTime(2026, 12, 24, 10, 0, 0);
        // WPF keeps the first answer that it got and hears of a change only once it has a window. So Windows is asked, and WPF later finds what holds then.
        bool moved = SystemParametersInfo(0x1042, 0, out int moves, 0) && moves != 0;
        if (moved) Move(false);
        // The text cursor blinks, so it would be in one picture and not in the next. Only a field that has the keyboard shows one, also in a popup that opens late.
        EventManager.RegisterClassHandler(typeof(TextBoxBase), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((field, _) => ((TextBoxBase)field).CaretBrush = Brushes.Transparent), true);
        EventManager.RegisterClassHandler(typeof(PasswordBox), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((field, _) => ((PasswordBox)field).CaretBrush = Brushes.Transparent), true);
        try { return take(); }
        finally { if (moved) Move(true); }
    }

    /// <summary>It is not written into the settings of Windows, so a program that ends too early leaves it only until the person signs out.</summary>
    private static void Move(bool value) => SystemParametersInfo(0x1043, 0, value ? 1 : 0, 2);
}
