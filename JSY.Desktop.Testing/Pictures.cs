using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Jsy.Desktop.Testing;

/// <summary>The colours of a picture.</summary>
[Flags]
public enum Looks
{
    /// <summary>Light.</summary>
    Light = 1,
    /// <summary>Dark.</summary>
    Dark = 2,
    /// <summary>High contrast.</summary>
    Contrast = 4,
    /// <summary>All of them.</summary>
    All = 7
}

/// <summary>The window of a picture. Its colours and its language are two other things.</summary>
[Flags]
public enum Sizes
{
    /// <summary>As the application opens on a PC, with the width and height of the screen in <see cref="Pictures.Add"/>.</summary>
    Wide = 1,
    /// <summary>As narrow as a window can be.</summary>
    Narrow = 2,
    /// <summary>The whole screen of the computer.</summary>
    Full = 4,
    /// <summary>Text at 150 percent.</summary>
    LargeText = 8,
    /// <summary>Text at 225 percent, the most that Windows offers.</summary>
    LargestText = 16,
    /// <summary>Everything that every screen has to stand. The whole screen is for those that look different there.</summary>
    Usual = Wide | Narrow | LargeText | LargestText,
    /// <summary>Everything.</summary>
    All = Usual | Full
}

/// <summary>One picture: which screen, and separately in which window, look and language.</summary>
public sealed record Shot(string Name, Sizes Size, Looks Look, string Language)
{
    /// <summary>The colour of the application, when it is another one than <see cref="AppOptions.Accent"/>, with which it starts.</summary>
    public Accent? Colour { get; init; }

    /// <summary>For example "keys-wide-dark-ro", or "keys-wide-dark-ro-blue" in another colour: the name of the file without its ending.</summary>
    public override string ToString() => string.Join('-', [Name, Size switch { Sizes.LargeText => "large-text", Sizes.LargestText => "largest-text", _ => Size.ToString().ToLowerInvariant() }, Look.ToString().ToLowerInvariant(), Language, .. Colour is { } colour ? new[] { colour.ToString().ToLowerInvariant() } : []]);
}

/// <summary>
/// Photographs the screens of an application from the desktop, in every size, look and language. It names words that are cut off or squeezed, controls without a name, a second main button and words that a language lacks.
/// Beside each picture it writes what a person can press there, see <see cref="Pressable"/>.
/// Run it in a virtual machine with a screen of at least 1920 by 1080. <c>pictures.Run("folder")</c> makes all, <c>pictures.Run("folder", "1/3")</c> the first third.
/// </summary>
/// <param name="make">Makes the window of the application with sample data. It is asked for a new one for each picture.</param>
/// <param name="look">Applies a look and a text size, for an application that keeps them somewhere else than in <see cref="AppStart.Current"/>.</param>
public sealed class Pictures(Func<Window> make, Action<Appearance, double>? look = null)
{
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int left, int top, int how);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint SetActiveWindow(nint window);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint key, nint data);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window, out uint how);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint how);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Frame value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Frame { public int Left, Top, Right, Bottom; }

    private readonly List<(string Name, Action<Screen> Do, Sizes Sizes, Size Size, bool InEveryColour)> screens = [];

    /// <summary>Add a screen. It is photographed in every look and language: a person can choose each of them, so no screen is left out.</summary>
    /// <param name="name">The name of the screen, for example "keys-panel". The file is called after it, the size, the look and the language.</param>
    /// <param name="open">Leads to the screen in a new window: open a page, choose a row, press a button. The words of the application are there in several languages, so take them from <see cref="Lang.Say"/>.</param>
    /// <param name="sizes">The first one is photographed in every look, the others in the first look, because only the room is different there.</param>
    /// <param name="width">The usual width of the window. A narrow one and large text have their own.</param>
    /// <param name="inEveryColour">
    /// Also in every other colour that a person can choose for the application, in light and in dark. High contrast has its own colours. Three screens show enough: the first page, the one with the most controls, and the settings.
    /// </param>
    public Pictures Add(string name, Action<Screen> open, Sizes sizes = Sizes.Usual, double width = 1090, double height = 754, bool inEveryColour = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfEqual((int)sizes, 0, nameof(sizes));
        screens.Add((name, open ?? throw new ArgumentNullException(nameof(open)), sizes, new Size(width, height), inEveryColour));
        return this;
    }

    /// <summary>The pictures of one screen. Its first size shows every look that was asked for, each other size only the first one.</summary>
    private static IEnumerable<Shot> Shots(string name, Sizes own, bool inEveryColour, Looks looks, Sizes sizes, string[] languages)
    {
        Looks[] each = [.. new[] { Looks.Light, Looks.Dark, Looks.Contrast }.Where(one => looks.HasFlag(one))];
        Sizes[] all = [.. new[] { Sizes.Wide, Sizes.Narrow, Sizes.Full, Sizes.LargeText, Sizes.LargestText }.Where(one => own.HasFlag(one))];
        var usual = from language in languages
                    from size in all where sizes.HasFlag(size)
                    from look in size == all[0] ? each : each[..1]
                    select new Shot(name, size, look, language);
        if (!inEveryColour || !sizes.HasFlag(all[0])) return usual;
        var app = AppStart.Current ?? throw new InvalidOperationException($"\"{name}\" in every colour needs AppStart.Begin, because the application keeps its colour there.");
        // Words are no different in another colour, so the first language is enough.
        return usual.Concat(from colour in Enum.GetValues<Accent>() where colour != app.Options.Accent
                            from look in each where look != Looks.Contrast
                            select new Shot(name, all[0], look, languages[0]) { Colour = colour });
    }

    /// <summary>Make the pictures and print what is wrong. The number of screens with a mistake is the exit code of the program.</summary>
    /// <param name="part">For example "2/3", to share the work between three virtual machines, or words such as "keys,help" for the screens whose names contain one.</param>
    /// <param name="looks">Only these looks, for example with another scale of the screen.</param>
    /// <param name="sizes">Only these sizes, as far as the screen has them.</param>
    /// <param name="languages">Only these languages. Without one all that the library speaks.</param>
    public int Run(string folder, string part = "1/1", Looks looks = Looks.All, Sizes sizes = Sizes.All, params string[] languages)
    {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentOutOfRangeException.ThrowIfEqual((int)(looks & Looks.All), 0, nameof(looks));
        if (languages.Length == 0) languages = [.. Lang.Offered is { Count: > 0 } offered ? offered : Lang.Known];
        folder = Directory.CreateDirectory(folder).FullName;
        Checks.CatchHere();
        using var watch = new HangWatch(30);
        string before = AppStart.Current?.LanguageCode ?? Lang.Current;
        var colour = AppStart.Current?.Accent;
        int wrong = 0;
        var taken = new Dictionary<string, string>();
        // A share has whole screens, so what a screen says in two languages can be compared.
        foreach (var screen in Share(screens, screen => screen.Name, part))
        {
            var said = new Dictionary<string, HashSet<string>>();
            foreach (var shot in Shots(screen.Name, screen.Sizes, screen.InEveryColour, looks, sizes, languages))
            {
                watch.Begin(shot.ToString());
                List<string> faults = [];
                try
                {
                    string[] lacking = [.. Lang.Unknown];
                    In(screen.Do, screen.Size, shot, shown =>
                    {
                        string file = Path.Combine(folder, shot + ".png");
                        Save(shown.Window, file);
                        // Two screens can be alike on purpose. More often one of them was taken before it was there, or shows nothing of what it is named after.
                        string print = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
                        if (!taken.TryAdd(print, shot.ToString())) Console.WriteLine($"ALIKE   {shot} is the same picture as {taken[print]}");
                        var covered = new HashSet<string>();
                        File.WriteAllText(Path.Combine(folder, shot + Pressable.Ending), Pressable.Write(Pressable.In(shown.Window, covered)));
                        if (covered.Count > 0) faults.Add($"COVERED {shot}: {string.Join(" | ", covered)}");
                        // A question is a window of its own and stands in the picture too.
                        foreach (var window in Checks.Shown())
                        {
                            if (Cut(window) is { Length: > 0 } cut) faults.Add($"CUT     {shot}: {string.Join(" | ", cut)}");
                            if (Nameless(window) is { Length: > 0 } nameless) faults.Add($"NO NAME {shot}: {string.Join(" | ", nameless)}");
                            if (Deaf(window) is { Length: > 0 } deaf) faults.Add($"DEAF    {shot}: {string.Join(" | ", deaf)}");
                            if (Rivals(window) is { Length: > 0 } rivals) faults.Add($"MAIN    {shot}: {string.Join(" | ", rivals)}");
                        }
                        said.TryAdd(shot.Language, [.. Checks.Parts<TextBlock>(shown.Window).Where(text => text.IsVisible).Select(text => text.Text).Where(IsSentence)]);
                    });
                    if (Lang.Unknown.Except(lacking).ToArray() is { Length: > 0 } unknown) faults.Add($"NO WORDS {shot}: {string.Join(" | ", unknown)}");
                }
                catch (Exception error) { faults.Add($"FAILED  {shot}: {error}"); }
                if (faults.Count > 0) wrong++;
                Console.WriteLine(faults.Count > 0 ? string.Join(Environment.NewLine, faults) : "Saved   " + shot);
            }
            // Names and paths are the same everywhere. A sentence that is the same was not translated, and only a person can tell them apart.
            if (said.Count > 1 && said.Values.Aggregate((one, other) => [.. one.Intersect(other)]) is { Count: > 0 } same) Console.WriteLine($"SAME    {screen.Name} says in every language: {string.Join(" | ", same)}");
        }
        Speak(before);
        if (AppStart.Current is { } app && colour is { } own) app.Accent = own;
        Console.WriteLine($"{wrong} pictures have a mistake.");
        return wrong;
    }

    /// <summary>Several words, at least two of them written small.</summary>
    private static bool IsSentence(string text) => text.Split(' ').Count(word => word.Length > 1 && word.All(char.IsLower)) > 1;

    /// <summary>What is made from now on speaks this language. The settings of the application say so too.</summary>
    private static void Speak(string language)
    {
        if (AppStart.Current is { } app) app.LanguageCode = language;
        else Lang.Use(language);
    }

    /// <summary>
    /// Go through every screen with Tab, as a person without a pointer does, and print what is wrong: a control that Tab never reaches, one without a visible ring,
    /// one that stays out of view and one without a name. The way through each screen goes into the file, so somebody can read whether its order makes sense.
    /// </summary>
    /// <param name="part">The same as in <see cref="Run"/>.</param>
    public int Tour(string file, string part = "1/1")
    {
        Checks.CatchHere();
        using var watch = new HangWatch(60);
        int wrong = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, "");
        foreach (var screen in Share(screens, screen => screen.Name, part))
        {
            watch.Begin("keyboard in " + screen.Name);
            List<string> way = [], faults = [];
            try { In(screen.Do, screen.Size, Usual(screen.Name), shown => Walk(shown, way, faults)); }
            catch (Exception error) { faults.Add(error.Message); }
            File.AppendAllLines(file, [screen.Name, .. way.Select(step => "    " + step), ""]);
            if (faults.Count > 0) wrong++;
            Console.WriteLine(faults.Count == 0 ? $"Reached {screen.Name}, {way.Count} steps" : $"KEYS    {screen.Name}: {string.Join(" | ", faults.Distinct().Take(12))}");
        }
        Console.WriteLine($"{wrong} screens have a mistake for the keyboard.");
        return wrong;
    }

    /// <summary>
    /// Give every screen every width, growing and shrinking, and print where the layout never comes to rest, so that the window would hang, and where it depends on the width from before.
    /// It needs neither the keyboard nor the pointer, so several can run side by side. <see cref="Screen.Row"/> presses its row here without them.
    /// </summary>
    /// <param name="part">The same as in <see cref="Run"/>.</param>
    public int Widths(string part = "1/1", int from = 320, int to = 1440, int step = 8)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        Checks.CatchHere();
        using var watch = new HangWatch(120);
        int wrong = 0;
        foreach (var screen in Share(screens, screen => screen.Name, part))
        {
            watch.Begin("widths of " + screen.Name);
            string[] faults = [];
            string moves = "";
            var time = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                In(screen.Do, screen.Size, Usual(screen.Name), shown =>
                {
                    // The window stays as wide as the widest. Windows draws a window again for each new size, and that takes longer than the layout.
                    var content = (FrameworkElement)shown.Window.Content;
                    (shown.Window.WindowState, shown.Window.Left, shown.Window.Width, content.HorizontalAlignment) = (WindowState.Normal, 0, to + 40, HorizontalAlignment.Left);
                    (faults, moves) = Testing.Widths.Look(shown.Window, width => content.Width = width, from, to, step);
                }, true);
            }
            catch (Exception error) { faults = [.. faults, error.Message]; }
            if (faults.Length > 0) wrong++;
            Console.WriteLine(faults.Length == 0 ? $"Rests   {screen.Name}, {time.Elapsed.TotalSeconds:0} s{(moves.Length > 0 ? $", but this moves by itself: {moves}" : "")}" : $"WIDTH   {screen.Name}: {string.Join(" | ", faults)}");
        }
        Console.WriteLine($"{wrong} screens have a mistake at some width.");
        return wrong;
    }

    private static T[] Share<T>(IEnumerable<T> all, Func<T, string> name, string part)
    {
        if (!part.Contains('/'))
        {
            string[] words = part.Split(',');
            // Without a screen there is no mistake either.
            if (words.FirstOrDefault(word => !all.Any(one => name(one).Contains(word))) is { } strange) throw new ArgumentException($"No screen has \"{strange}\" in its name.", nameof(part));
            return [.. all.Where(one => words.Any(name(one).Contains))];
        }
        int[] share = [.. part.Split('/').Select(int.Parse)];
        return [.. all.Where((_, i) => i % share[1] == share[0] - 1)];
    }

    private static void Walk(Screen shown, List<string> way, List<string> faults)
    {
        // A question is a window of its own. While another program has the keyboard, it waits for the person to come to it.
        var window = Checks.Shown().LastOrDefault() ?? shown.Window;
        if (window != shown.Window)
        {
            if (!window.IsActive) SetActiveWindow(new WindowInteropHelper(window).Handle);
            // It lets no key count in its first moment.
            shown.Wait(700);
            if (!window.IsKeyboardFocusWithin) faults.Add($"\"{window.Title}\" does not take the keyboard");
        }
        var seen = new HashSet<DependencyObject>();
        bool elsewhere = false;
        nint handle = new WindowInteropHelper(window).Handle;
        for (int step = 0; step < 250; step++)
        {
            PostMessage(handle, 0x100, 9, 1);
            PostMessage(handle, 0x101, 9, unchecked((nint)0xc0000001));
            shown.Wait(15);
            if (Keyboard.FocusedElement is not DependencyObject now || !seen.Add(now)) break;
            string what = Describe(now);
            way.Add(what);
            if (now is System.Windows.Documents.Hyperlink link && Name(link).Length == 0) faults.Add("no name: " + what);
            if (now is not FrameworkElement element) continue;
            if (Name(element).Length == 0) faults.Add("no name: " + what);
            if (!Checks.HasOutline(element) && !HasRing(element)) faults.Add("no ring: " + what);
            // A menu is a window of its own, and Windows keeps it on the screen.
            if (!window.IsAncestorOf(element))
            {
                elsewhere = true;
                continue;
            }
            var place = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
            // A long list or log is higher than the window. Its top or its end is enough.
            if (place.Bottom < 0 || place.Top > window.ActualHeight || place.Right < 0 || place.Left > window.ActualWidth) faults.Add("out of view: " + what);
        }
        // A path holds signs that say where it may go on in the next line. Nobody should hear or copy them.
        foreach (var part in Checks.Parts<FrameworkElement>(window).Where(part => part.IsVisible))
        {
            if (RunningText.HasSigns(Name(part))) faults.Add("signs for the lines in the name: " + Describe(part));
            if (part is TextBlock text) faults.AddRange(text.Inlines.OfType<System.Windows.Documents.Hyperlink>().Where(link => RunningText.HasSigns(Name(link))).Select(link => "signs for the lines in the name: " + Describe(link)));
        }
        // An open menu keeps the keyboard until it closes.
        if (elsewhere) return;
        foreach (var missed in Stops(window).Where(stop => !seen.Contains(stop))) faults.Add("never reached: " + Describe(missed));
    }

    /// <summary>What Tab should reach. One of a group is enough where the arrow keys go on: choices, tabs, rows, menus.</summary>
    private static IEnumerable<Control> Stops(Window window) => Checks.Parts<Control>(window).Where(control =>
        control is not (RadioButton or TabItem or ListBoxItem or ListBox or TabControl or ScrollViewer or MenuItem or ContentControl { Focusable: false }) && IsStop(control) &&
        KeyboardNavigation.GetTabNavigation(control) != KeyboardNavigationMode.None && !Inside(control));

    private static bool IsStop(Control control) => control.Focusable && control.IsTabStop && control.IsEnabled && control.IsVisible && control.ActualWidth > 0 && control.TemplatedParent is not Control;

    /// <summary>A control in a list has the arrow keys, and a group may keep Tab out.</summary>
    private static bool Inside(DependencyObject control)
    {
        for (var part = VisualTreeHelper.GetParent(control); part is not null and not Window; part = VisualTreeHelper.GetParent(part))
            if (part is ListBoxItem || KeyboardNavigation.GetTabNavigation(part) is KeyboardNavigationMode.None or KeyboardNavigationMode.Once) return true;
        return false;
    }

    /// <summary>A field has its ring in its own drawing, because it also shows after a click.</summary>
    private static bool HasRing(FrameworkElement field)
    {
        var brush = field.TryFindResource("focus");
        return Checks.Parts<Border>(field).Any(border => border.IsVisible && border.BorderBrush == brush && border.BorderThickness.Top > 0);
    }

    internal static string Name(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element)?.GetName() ?? "";
    internal static string Name(System.Windows.Documents.Hyperlink link) => ContentElementAutomationPeer.CreatePeerForElement(link)?.GetName() ?? "";

    private static string Describe(DependencyObject part)
    {
        string name = part is UIElement element ? Name(element) : part is System.Windows.Documents.Hyperlink link ? Name(link) : "";
        return $"{part.GetType().Name} \"{(name.Length > 70 ? name[..70] + "…" : name)}\"";
    }

    /// <summary>The controls that a person can use and that have no name for a screen reader.</summary>
    public static string[] Nameless(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return [.. Checks.Parts<Control>(window).Where(control => IsStop(control) && control is not (ScrollViewer or ListBoxItem) && Name(control).Length == 0).Select(control =>
        {
            // What stands around it leads to it in the code.
            var around = control.Parent as FrameworkElement;
            return control.GetType().Name + (around is null ? "" : " in " + around.GetType().Name);
        }).Distinct()];
    }

    /// <summary>
    /// The tick boxes, switches and radio buttons that hear only the click. A screen reader changes them without one, and then nothing happens.
    /// A choice takes what follows from it with it, see Choice.Tick, or its Checked and Unchecked are heard.
    /// </summary>
    public static string[] Deaf(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return [.. Checks.Parts<ToggleButton>(window).Where(choice => choice.TemplatedParent is null && Hears(choice, ButtonBase.ClickEvent) && !Hears(choice, ToggleButton.CheckedEvent)).Select(Describe).Distinct()];
    }

    /// <summary>
    /// The main buttons of a window that shows more than one. A main button says what the person came for, and with two of them the person has to find out which one goes on.
    /// One behind an open panel looks like a usual one and does not count. One that is out of view or switched off does. A red button counts apart, because its colour says something else. The two parts of a <see cref="SplitButton"/> are one.
    /// </summary>
    public static string[] Rivals(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        string[] main = [.. Checks.Parts<Button>(window).Where(button => button.IsVisible && !Theme.GetIsBehind(button) && ButtonLook.IsMain(button)).DistinctBy(button => button.Parent is SplitButton split ? (object)split : button).Select(button => $"\"{Name(button)}\"")];
        return main.Length > 1 ? main : [];
    }

    /// <summary>WPF keeps the handlers of an element to itself, and nothing public says whether there is one.</summary>
    private static bool Hears(UIElement part, RoutedEvent which)
    {
        var kept = typeof(UIElement).GetProperty("EventHandlersStore", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new NotSupportedException("This WPF keeps its handlers in another way. Correct Pictures.Hears.");
        if (kept.GetValue(part) is not { } store) return false;
        var find = store.GetType().GetMethod("GetRoutedEventHandlers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new NotSupportedException("This WPF keeps its handlers in another way. Correct Pictures.Hears.");
        return find.Invoke(store, [which]) is RoutedEventHandlerInfo[] { Length: > 0 };
    }

    /// <summary>The window as it opens, in the language in use, for what is no picture.</summary>
    private static Shot Usual(string name) => new(name, Sizes.Wide, Looks.Light, Lang.Current);

    /// <param name="quietly">Another window may lie over this one, so a row is pressed without the pointer.</param>
    private void In(Action<Screen> open, Size size, Shot shot, Action<Screen> use, bool quietly = false)
    {
        var appearance = shot.Look switch { Looks.Dark => Appearance.Dark, Looks.Contrast => Appearance.Contrast, _ => Appearance.Light };
        double text = shot.Size switch { Sizes.LargeText => 1.5, Sizes.LargestText => 2.25, _ => 1 };
        if (shot.Language != Lang.Current) Speak(shot.Language);
        if (AppStart.Current is { } started && started.Accent != (shot.Colour ?? started.Options.Accent)) started.Accent = shot.Colour ?? started.Options.Accent;
        if (look is not null) look(appearance, text);
        else if (AppStart.Current is { } app) (app.Look, app.TextSize) = (appearance, text);
        else
        {
            Theme.TextSize = text;
            Theme.Apply(Application.Current.Resources, appearance);
        }
        // A picture in the wrong colour looks right, so nobody would notice it.
        if (shot.Colour is { } asked && !Theme.Shows(Application.Current.Resources, asked, shot.Look == Looks.Dark)) throw new InvalidOperationException($"The application did not take the colour {asked}. It has to keep its look in AppStart.Current.");
        if (shot.Size == Sizes.Narrow) size = new Size(480, 700);
        if (text > 1) size = new Size(1500, 980);
        // At 200 percent the screen has room for half as much.
        var room = SystemParameters.WorkArea;
        size = new Size(Math.Min(size.Width, room.Width - 40), Math.Min(size.Height, room.Height - 30));
        var window = make();
        // At 300 percent the least height of a window is all the room there is. If it began further down, it would end behind the taskbar.
        double top = Math.Clamp(room.Height - Math.Max(size.Height, 400), 0, 20);
        (window.WindowStartupLocation, window.Left, window.Top, window.Width, window.Height) = (WindowStartupLocation.Manual, 30, top, size.Width, size.Height);
        SetCursorPos(1905, 1000);
        window.Show();
        window.Activate();
        if (shot.Size == Sizes.Full) window.WindowState = WindowState.Maximized;
        var screen = new Screen(window) { Shot = shot, Quietly = quietly };
        screen.Wait(250);
        try
        {
            open(screen);
            screen.Wait(450);
            use(screen);
        }
        finally
        {
            if (window is AppShell shell) foreach (var job in shell.Jobs.Active.ToArray()) job.Stop();
            screen.Wait(60);
            Checks.Close(Checks.Shown().Where(other => other != window));
            window.Close();
            if (window.IsVisible)
            {
                // Work that was stopped may still end.
                screen.Wait(400);
                window.Close();
                screen.Wait(60);
                if (window.IsVisible) window.Hide();
            }
        }
        Checks.Rethrow();
    }

    /// <summary>The words that a person cannot read whole: cut by their place, or squeezed so that a part is missing. Words that end with dots and have a hint are left out.</summary>
    public static string[] Cut(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return [.. Checks.Parts<TextBlock>(window).Where(text => text.IsVisible && text.ActualWidth > 0 && text.Text.Length > 0 && IsCut(text)).Select(text => $"\"{(text.Text.Length > 60 ? text.Text[..60] + "…" : text.Text)}\"").Distinct()];
    }

    private static bool IsCut(TextBlock text)
    {
        // Such as a tab without room, which is in a menu instead.
        for (DependencyObject? part = text; part is not null and not Window; part = VisualTreeHelper.GetParent(part))
            if (System.Windows.Automation.AutomationProperties.GetIsOffscreenBehavior(part) == System.Windows.Automation.IsOffscreenBehavior.Offscreen) return false;
        // A line that ends with dots on purpose. The library shows the whole of it under the pointer.
        if (text.TextTrimming != TextTrimming.None) return false;
        if (LayoutInformation.GetLayoutClip(text) is { } clip && (clip.Bounds.Width < text.RenderSize.Width - 1 || clip.Bounds.Height < text.RenderSize.Height - 1)) return true;
        for (DependencyObject? part = VisualTreeHelper.GetParent(text); part is not null and not ScrollContentPresenter and not Window; part = VisualTreeHelper.GetParent(part))
        {
            if (part is not FrameworkElement around) continue;
            // Only what cuts its content counts: a clip of its own or one from the room it got.
            var seen = around.ClipToBounds ? new Rect(around.RenderSize) : LayoutInformation.GetLayoutClip(around)?.Bounds ?? Rect.Empty;
            if (seen.IsEmpty) continue;
            var place = text.TransformToAncestor(around).TransformBounds(new Rect(text.RenderSize));
            if (place.Left < seen.Left - 1 || place.Right > seen.Right + 1 || place.Top < seen.Top - 2 || place.Bottom > seen.Bottom + 2) return true;
        }
        return false;
    }

    /// <summary>The part of the screen that the picture of this window shows, in the points of the screen.</summary>
    internal static (int Left, int Top, int Width, int Height) Area(Window window)
    {
        bool whole = window.WindowState == WindowState.Maximized;
        var corner = whole ? default : window.PointToScreen(new Point(-20, -20));
        var end = whole ? new Point(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight) : window.PointToScreen(new Point(window.ActualWidth + 20, window.ActualHeight + 30));
        // A window with the title bar of Windows begins above its content.
        const int visibleFrame = 9;
        if (!whole && DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, visibleFrame, out Frame frame, Marshal.SizeOf<Frame>()) == 0)
        {
            corner = new Point(Math.Min(corner.X, frame.Left - 20), Math.Min(corner.Y, frame.Top - 20));
            end = new Point(Math.Max(end.X, frame.Right + 20), Math.Max(end.Y, frame.Bottom + 20));
        }
        int left = Math.Max(0, (int)corner.X), top = Math.Max(0, (int)corner.Y);
        return (left, top, (int)end.X - left, (int)end.Y - top);
    }

    /// <summary>
    /// Photograph a window with its shadow, its open menus and hints on a quiet ground, which covers the desktop meanwhile. A window that keeps a secret out of screen pictures is open to this one picture:
    /// it belongs to the test, and so does its data. No other program can do that.
    /// </summary>
    public static void Save(Window window, string file)
    {
        ArgumentNullException.ThrowIfNull(window);
        const int copy = 0x00CC0020 | 0x40000000;
        bool whole = window.WindowState == WindowState.Maximized;
        var (left, top, width, height) = Area(window);
        nint[] closed = [.. Checks.Shown().Append(window).Distinct().Select(each => new WindowInteropHelper(each).Handle).Where(handle => handle != 0 && GetWindowDisplayAffinity(handle, out uint how) && how != 0)];
        foreach (nint each in closed) SetWindowDisplayAffinity(each, 0);
        // A window that fills the screen leaves nothing of the desktop to see.
        using var ground = whole ? null : new Ground(new WindowInteropHelper(window).Handle, left, top, width, height);
        // Windows needs a new picture of the desktop before all of that is in it.
        for (int i = 0; i < 6; i++) _ = DwmFlush();
        FormatConvertedBitmap Copy()
        {
            nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height), before = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, width, height, screen, left, top, copy);
            SelectObject(memory, before);
            var found = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr24, null, 0);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
            return found;
        }
        static byte[] Points(BitmapSource picture)
        {
            int line = (picture.PixelWidth * 3 + 3) / 4 * 4;
            byte[] points = new byte[line * picture.PixelHeight];
            picture.CopyPixels(points, line, 0);
            return points;
        }
        // A busy computer shows a new screen late and in parts. So a copy counts only when the next one is equal. Where something turns or runs, no two are, and the last one counts.
        var picture = Copy();
        byte[] points = Points(picture);
        for (int tries = 0; tries < 12; tries++)
        {
            Checks.Wait(TimeSpan.FromMilliseconds(40));
            _ = DwmFlush();
            var next = Copy();
            byte[] now = Points(next);
            bool rests = points.AsSpan().SequenceEqual(now);
            (picture, points) = (next, now);
            if (rests) break;
        }
        foreach (nint each in closed) SetWindowDisplayAffinity(each, 1);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var target = File.Create(file);
        encoder.Save(target);
    }
}

/// <summary>A window on the way to its picture or in a check, and the steps that a person would take. A check gets it from <see cref="TestWindow.Steps"/>.</summary>
public sealed class Screen
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot at);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, int message, nint keys, nint place);
    [DllImport("user32.dll")] private static extern int GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, System.Text.StringBuilder text, int most);
    private static long pressed;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Spot(int X, int Y);

    internal Screen(Window window) => Window = window;

    /// <summary>Press without the pointer, because another window may lie over this one.</summary>
    internal bool Quietly { get; init; }

    /// <summary>The window, to set anything that has no step here.</summary>
    public Window Window { get; }

    /// <summary>The picture that this window is on the way to, for example to note where its buttons are. Null in a check.</summary>
    public Shot? Shot { get; internal init; }

    /// <summary>Let the window live for so many milliseconds.</summary>
    public Screen Wait(int milliseconds = 100)
    {
        Checks.Wait(TimeSpan.FromMilliseconds(milliseconds));
        Checks.Rest(Window);
        return this;
    }

    /// <summary>Open a page of an <see cref="AppShell"/> by its name.</summary>
    public Screen Page(string name)
    {
        var shell = Window as AppShell ?? throw new InvalidOperationException("Only an AppShell has pages.");
        shell.Page = shell.Pages.FirstOrDefault(page => page.Name == name) ?? throw new InvalidOperationException($"There is no page \"{name}\".");
        return Wait();
    }

    /// <summary>Press the button that shows these words or has them as its name, or choose the option. An open panel is what the person works in, so its button comes before one with the same words on the page.</summary>
    public Screen Press(string words)
    {
        var button = All<SidePanel>().SelectMany(Checks.Parts<ButtonBase>).Concat(All<ButtonBase>()).FirstOrDefault(button => button.IsVisible && Says(button, words)) ?? throw new InvalidOperationException($"There is no button \"{words}\".");
        // As a screen reader presses it, so a button that is off fails here too.
        var peer = UIElementAutomationPeer.CreatePeerForElement(button);
        if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider press) press.Invoke();
        else if (peer?.GetPattern(PatternInterface.Toggle) is IToggleProvider flip) flip.Toggle();
        else if (peer?.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider option) option.Select();
        else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        return Wait();
    }

    /// <summary>
    /// Press a row of the list by its place. The first one is 0. The press goes the way of a real one, so the row does what it does for a person, also after the keyboard was used.
    /// The step fails when nothing was chosen or when the panel of the row stayed closed.
    /// </summary>
    public Screen Row(int place)
    {
        var row = Rows().ElementAtOrDefault(place) ?? throw new InvalidOperationException($"There is no row {place}.");
        var list = ItemsControl.ItemsControlFromItemContainer(row) as ListBox;
        row.BringIntoView();
        Wait(20);
        // Two presses in a short time are a double click.
        if (Environment.TickCount64 - pressed is var since && since < GetDoubleClickTime()) Wait((int)(GetDoubleClickTime() - since) + 20);
        SidePanel? closed = null;
        void Stay(SidePanel panel) => closed = panel;
        // A press that chose nothing is explained by what it met.
        string met = "It met nothing in this window";
        void Meet(object sender, MouseButtonEventArgs e) => met = $"It met {e.OriginalSource.GetType().Name}{(Keyboard.Modifiers == ModifierKeys.None ? "" : " while " + Keyboard.Modifiers + " was held down")}";
        PanelLayout.Stayed += Stay;
        Window.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, (MouseButtonEventHandler)Meet, true);
        try
        {
            if (Quietly)
            {
                foreach (var what in (RoutedEvent[])[Mouse.MouseDownEvent, Mouse.MouseUpEvent]) row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what });
                if (Mouse.Captured is not null) Mouse.Capture(null);
                Wait();
            }
            else
            {
                var source = (HwndSource)PresentationSource.FromVisual(row)!;
                var free = Free(row, source.RootVisual);
                var at = source.CompositionTarget.TransformToDevice.Transform(row.TransformToAncestor(source.RootVisual).Transform(free));
                var real = row.PointToScreen(free);
                bool IsThere() => TestWindow.IsInFront(source.Handle, (int)real.X, (int)real.Y);
                // A menu or a hint that closes just now is gone in a moment.
                for (int tries = 0; tries < 10 && !IsThere(); tries++) Wait();
                if (!IsThere()) throw new InvalidOperationException($"Another window covers row {place}: {TestWindow.InFrontAt((int)real.X, (int)real.Y)}.");
                nint spot = (int)at.Y << 16 | (int)at.X & 0xFFFF;
                const int move = 0x200, down = 0x201, up = 0x202;
                // WPF ignores a press while the real pointer is not over the window. So the pointer goes to the row, as with a person, and then back to where it was.
                GetCursorPos(out var before);
                SetCursorPos((int)real.X, (int)real.Y);
                foreach (var (message, keys) in ((int, nint)[])[(move, 0), (down, 1), (up, 0)]) PostMessageW(source.Handle, message, keys, spot);
                pressed = Environment.TickCount64;
                Wait();
                // The list holds the pointer until it moves.
                if (Mouse.Captured is not null) Mouse.Capture(null);
                SetCursorPos(before.X, before.Y);
                Wait(60);
            }
        }
        finally
        {
            PanelLayout.Stayed -= Stay;
            Window.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, (MouseButtonEventHandler)Meet);
        }
        if (list?.SelectedItem is null)
        {
            var front = new System.Text.StringBuilder(200);
            GetWindowTextW(GetForegroundWindow(), front, front.Capacity);
            throw new InvalidOperationException($"The press on row {place} chose nothing. {met}. The keyboard is on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}, the window is {(Window.IsActive ? "" : "not ")}active, and in front is \"{front}\".");
        }
        if (closed is not null) throw new InvalidOperationException($"The panel \"{closed.Title}\" of row {place} did not open, because another one refused to close.");
        return this;
    }

    /// <summary>A place in the row that belongs to nothing else, such as a tick with the cell around it, a button or a link, and that nothing covers.</summary>
    private static Point Free(FrameworkElement row, Visual window)
    {
        foreach (double part in (double[])[.5, .25, .75, .1, .9])
            for (double x = 6; x < row.ActualWidth; x += 6)
            {
                var place = new Point(x, row.ActualHeight * part);
                var hit = ((UIElement)window).InputHitTest(row.TransformToAncestor(window).Transform(place)) as DependencyObject;
                while (hit is not null && hit != row && hit is not (ButtonBase or TextBoxBase or PasswordBox or System.Windows.Documents.Hyperlink or Border { Child: OwnedTick })) hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
                if (hit == row) return place;
            }
        throw new InvalidOperationException("Something covers the whole row.");
    }

    /// <summary>Tick rows, or take their ticks away, as a screen reader does. The first row is 0.</summary>
    public Screen Tick(params int[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        foreach (int row in rows)
        {
            var box = Checks.Parts<CheckBox>(Rows().ElementAtOrDefault(row) ?? throw new InvalidOperationException($"There is no row {row}.")).FirstOrDefault() ?? throw new InvalidOperationException($"Row {row} has no tick box.");
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(box).GetPattern(PatternInterface.Toggle)).Toggle();
        }
        return Wait();
    }

    /// <summary>Open the menu of a row and leave it open. The first row is 0.</summary>
    public Screen Menu(int row)
    {
        var menu = Checks.Parts<MenuButton>(Rows().ElementAtOrDefault(row) ?? throw new InvalidOperationException($"There is no row {row}.")).FirstOrDefault() ?? throw new InvalidOperationException($"Row {row} has no menu.");
        menu.Open();
        return Wait(250);
    }

    /// <summary>Press an item of the menu that is open. One that is off refuses it with the reason that it shows.</summary>
    public Screen Item(string words)
    {
        var item = PresentationSource.CurrentSources.OfType<HwndSource>().Select(source => source.RootVisual).Where(root => root is not null and not System.Windows.Window)
            .SelectMany(Checks.Parts<MenuItem>).FirstOrDefault(item => Says(item, words)) ?? throw new InvalidOperationException($"The menu has no \"{words}\".");
        if (!item.IsEnabled) throw new InvalidOperationException($"\"{words}\" is off in the menu. {System.Windows.Automation.AutomationProperties.GetHelpText(item)}".TrimEnd());
        // The row with the menu may be gone afterwards.
        MenuButton[] menus = [.. All<MenuButton>()];
        // WPF changes the tick first and tells the press afterwards.
        if (item.IsCheckable) item.SetCurrentValue(MenuItem.IsCheckedProperty, !item.IsChecked);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        foreach (var menu in menus) menu.Close();
        return Wait(150);
    }

    /// <summary>Write into the field with this label.</summary>
    public Screen Type(string label, string text)
    {
        var field = All<Control>().FirstOrDefault(box => box is TextBox or PasswordBox && System.Windows.Automation.AutomationProperties.GetName(box) == label) ?? throw new InvalidOperationException($"There is no field \"{label}\".");
        if (field is TextBox box) box.Text = text;
        else ((PasswordBox)field).Password = text;
        return Wait();
    }

    /// <summary>Hold the pointer over something, for example to show its hint.</summary>
    public Screen Over(FrameworkElement part)
    {
        ArgumentNullException.ThrowIfNull(part);
        var at = part.PointToScreen(new Point(part.ActualWidth / 2, part.ActualHeight / 2));
        SetCursorPos((int)at.X, (int)at.Y);
        return Wait(700);
    }

    /// <summary>Scroll until the heading with these words stands at the top, to show a part further down.</summary>
    public Screen To(string heading)
    {
        var part = All<TextBlock>().FirstOrDefault(text => RunningText.Plain(text.Text) == heading) ?? throw new InvalidOperationException($"There is no heading \"{heading}\".");
        DependencyObject? around = part;
        while (around is not null and not ScrollViewer { ScrollableHeight: > 0 }) around = VisualTreeHelper.GetParent(around);
        if (around is not ScrollViewer view) throw new InvalidOperationException($"Nothing scrolls around \"{heading}\".");
        view.ScrollToVerticalOffset(view.VerticalOffset + part.TranslatePoint(default, view).Y - 16);
        return Wait();
    }

    /// <summary>Scroll the page or the panel to its end.</summary>
    public Screen End()
    {
        (All<ScrollViewer>().Where(view => view.ScrollableHeight > 0).MaxBy(view => view.ActualHeight) ?? throw new InvalidOperationException("Nothing scrolls here.")).ScrollToEnd();
        return Wait();
    }

    /// <summary>Everything of one kind that shows now.</summary>
    public IEnumerable<T> All<T>() where T : FrameworkElement => Checks.Parts<T>(Window).Where(part => part.IsVisible);

    private IEnumerable<ListBoxItem> Rows() => All<ListBoxItem>().Where(row => row.Focusable);

    /// <summary>By the words that stand on it, or by the name that a screen reader says. What a button is made of makes no difference.</summary>
    private static bool Says(ContentControl control, string words) => control.Content as string == words || control.Content is SymbolText { } text && text.Text == words || Pictures.Name(control) == words;
    private static bool Says(MenuItem item, string words) => item.Header as string == words || System.Windows.Automation.AutomationProperties.GetName(item) == words;
}
