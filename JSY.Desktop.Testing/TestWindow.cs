using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static Jsy.Desktop.Testing.Checks;

namespace Jsy.Desktop.Testing;

/// <summary>
/// One window on the desktop that a person sees, used with real keys and the real pointer and read like a screen reader does.
/// Run it in a virtual machine, because it takes over keyboard and pointer. It works on the thread of the window.
/// </summary>
public sealed partial class TestWindow : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr key, IntPtr data);
    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, int which);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] keys);
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Spot point);
    [DllImport("user32.dll")]
    private static extern void mouse_event(int action, int x, int y, int data, IntPtr extra);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Spot(int X, int Y);

    private readonly ConcurrentQueue<string> heard = new();
    private readonly AutomationEventHandler listener;
    private readonly AutomationElement root;
    private readonly UIElement known;
    private readonly int copies;
    private int marks;
    private Key down = Key.None;
    /// <summary>The window itself.</summary>
    public Window Window { get; }

    /// <summary>The same steps as on the way to a picture, for example <c>window.Steps.Page("Keys").Row(2)</c>, for what leads to the thing that is checked. For the thing itself use the keys and the pointer.</summary>
    public Screen Steps => new(Window);

    /// <summary>The buttons before and after a part that has a window of its own.</summary>
    public Button Before { get; } = null!;
    /// <inheritdoc cref="Before"/>
    public Button After { get; } = null!;

    /// <summary>Put a part into a window of its own, between two buttons that Tab leads to.</summary>
    public TestWindow(FrameworkElement content, double width = 760, double height = 560) : this(Around(content, width, height, out var before, out var after), before) => (Before, After) = (before, after);

    private static Window Around(FrameworkElement content, double width, double height, out Button before, out Button after)
    {
        (before, after) = (new Button { Content = "Before" }, new Button { Content = "After" });
        // The tab order follows the order of the children.
        var panel = new Grid { Margin = new Thickness(12), Children = { before, content, after } };
        foreach (var size in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) panel.RowDefinitions.Add(new() { Height = size });
        Grid.SetRow(content, 1);
        Grid.SetRow(after, 2);
        var window = new Window { Width = width, Height = height, ShowInTaskbar = false, Content = panel };
        // On a screen with less room it fills what the taskbar leaves. Behind the taskbar nobody could press anything.
        var room = SystemParameters.WorkArea;
        if (width > room.Width || height > room.Height)
            (window.WindowStartupLocation, window.Left, window.Top, window.Width, window.Height) = (WindowStartupLocation.Manual, room.Left, room.Top, Math.Min(width, room.Width), Math.Min(height, room.Height));
        window.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
        return window;
    }

    /// <summary>Use a window of the application.</summary>
    public TestWindow(Window window) : this(window, window) { }

    /// <param name="known">Any element of the window. It speaks for the test, see <see cref="Marked{T}"/>.</param>
    private TestWindow(Window window, UIElement known)
    {
        Window = window;
        Window.ShowInTaskbar = false;
        Window.Show();
        Window.Activate();
        Render();
        // The pointer waits at the empty edge of the window. Elsewhere it could change a colour or show a hint.
        Point((FrameworkElement)Window.Content, Window is AppShell ? new Point(4, 70) : new Point(-6, -6));
        var handle = new WindowInteropHelper(Window).Handle;
        // The name comes with the announcement, as it was in that moment. Whoever asks the element later hears what it says by then.
        // A window that closes while something in it speaks leaves only the call, without the part. An error here is on a thread of UI Automation and would end the whole test.
        listener = (sender, _) =>
        {
            if (sender is AutomationElement part) heard.Enqueue(part.Cached.Name);
            else Console.WriteLine("  Something was announced by a part that was gone before anybody could read it.");
        };
        var name = new CacheRequest();
        name.Add(AutomationElement.NameProperty);
        root = Client(() => AutomationElement.FromHandle(handle));
        this.known = known;
        // For the first window of a program the way to a listener can be late, for example right after Windows has started. What is said before that is lost for good.
        // So nothing counts before a known announcement has arrived, and when none does, Windows is asked for the way again.
        int arrived = 0;
        for (int tries = 1; arrived == 0; tries++)
        {
            Client(() =>
            {
                using var active = name.Activate();
                Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, root, TreeScope.Subtree, listener);
                return true;
            });
            Wait(Quiet);
            arrived = Known();
            if (arrived > 0 && tries > 1) Console.WriteLine($"  Announcements reached the test only after {tries} attempts.");
            if (arrived > 0) break;
            Check(tries < 6, "Announcements do not reach the test. The window " + (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged) ? "knows" : "does not know") + " that somebody listens.");
            Client(() =>
            {
                Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, root, listener);
                return true;
            });
        }
        copies = arrived / 3;
        // What the window said until now belongs to its start and not to a check.
        Arrived();
    }

    /// <summary>Windows has an announcement now and has not given the window back yet. Wine never does.</summary>
    internal static volatile bool Announces;

    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(350);

    private const string Mark = "Announcement of the test ";

    /// <summary>
    /// The window can say something of its own at any time. So the test speaks under words that no application says, and with a number, so that a late one from before does not count either.
    /// The words stay until the announcement has arrived, because a busy listener may ask for them later.
    /// </summary>
    private T Marked<T>(Func<string, AutomationPeer, T> use)
    {
        string mark = Mark + ++marks;
        object own = known.ReadLocalValue(AutomationProperties.NameProperty);
        AutomationProperties.SetName(known, mark);
        try { return use(mark, UIElementAutomationPeer.CreatePeerForElement(known)); }
        finally
        {
            if (own is BindingExpressionBase bound) BindingOperations.SetBinding(known, AutomationProperties.NameProperty, bound.ParentBindingBase);
            else if (own == DependencyProperty.UnsetValue) known.ClearValue(AutomationProperties.NameProperty);
            else known.SetValue(AutomationProperties.NameProperty, own);
        }
    }

    /// <summary>
    /// A listener in the program it listens to can receive every event more than once. Three known events tell how often.
    /// </summary>
    /// <returns>How many arrived, or 0 when nobody hears anything.</returns>
    private int Known() => Marked((mark, peer) =>
    {
        Announces = true;
        for (int i = 0; i < 3; i++) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        Announces = false;
        int arrived = 0;
        for (long begin = Environment.TickCount64; ;)
        {
            Wait(Quiet);
            int now = heard.Count(each => each == mark);
            if (now == arrived && arrived > 0 && arrived % 3 == 0) return arrived;
            arrived = now;
            long passed = Environment.TickCount64 - begin;
            if (arrived == 0 && passed > 4000) return 0;
            Check(passed < 10_000, "Announcements reach the test incomplete.");
        }
    });

    /// <summary>
    /// Everything that the window has said until now, as often as it arrived. Windows hands announcements on in their order: when the one of the test has arrived, all before it have too, however busy the PC is.
    /// </summary>
    private string[] Arrived() => Taken(heard, () =>
    {
        if (Window.IsVisible)
            Marked((mark, peer) =>
            {
                peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                Until(() => heard.Count(each => each == mark) >= copies, "Announcements do not reach the test.");
                return true;
            });
    });

    /// <summary>
    /// Take out what has arrived. A window can speak while the announcement of the test is on its way. Then one copy of that is here and the other one still comes, and each half would belong to another call.
    /// So the test asks again until nothing comes after its own announcement. What arrives after the look stays for the next call.
    /// </summary>
    internal static string[] Taken(ConcurrentQueue<string> heard, Action ask)
    {
        static bool IsMark(string name) => name.StartsWith(Mark, StringComparison.Ordinal);
        var names = new List<string>();
        for (int tries = 0; tries < 20; tries++)
        {
            ask();
            string[] now = [.. heard];
            for (int i = 0; i < now.Length; i++) heard.TryDequeue(out _);
            names.AddRange(now.Where(name => !IsMark(name)));
            if (now.SkipWhile(name => !IsMark(name)).All(IsMark)) break;
        }
        return [.. names];
    }

    /// <summary>Let the window do everything that waits, and lay it out. A panel that slides in has arrived then.</summary>
    public void Render()
    {
        Checks.Rest(Window);
        Window.UpdateLayout();
    }

    /// <summary>Let the window live for this time.</summary>
    public void Wait(TimeSpan time)
    {
        Checks.Wait(time);
        Checks.Rest(Window);
    }

    /// <summary>Wait until this is so, at most ten seconds.</summary>
    public void Until(Func<bool> met, string otherwise)
    {
        for (int i = 0; i < 100 && !met(); i++) Wait(TimeSpan.FromMilliseconds(100));
        Check(met(), otherwise);
    }

    /// <summary>A UI Automation client calls back into the window, so it needs its own thread while this one keeps running.</summary>
    public T Client<T>(Func<T> read)
    {
        var frame = new DispatcherFrame();
        var task = Task.Run(read);
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Everything a screen reader was asked to read since the last call.</summary>
    public string[] Heard()
    {
        Render();
        Wait(Quiet);
        return Said(Arrived(), copies);
    }

    /// <summary>
    /// What was said, when every announcement arrives so many times. Two at almost the same time arrive in turns: A, B, A, B. So every name is counted for itself.
    /// On a busy PC one of the copies can be read only after the words have changed, so an announcement of A arrives as A, B. What is left over belongs together, and the first of it is closest to its moment.
    /// </summary>
    internal static string[] Said(string[] names, int copies)
    {
        var all = names.CountBy(name => name).ToDictionary(StringComparer.Ordinal);
        var arrived = new Dictionary<string, int>(StringComparer.Ordinal);
        var said = new List<string>();
        int late = 0;
        foreach (string name in names)
        {
            int number = arrived[name] = arrived.GetValueOrDefault(name) + 1;
            bool whole = number <= all[name] - all[name] % copies;
            if ((whole ? number - 1 : late) % copies == 0) said.Add(name);
            if (!whole) late++;
        }
        Check(late % copies == 0, "An announcement arrived incomplete: " + string.Join('|', names));
        if (late > 0) Console.WriteLine("  A copy of an announcement was read late: " + string.Join('|', names));
        return [.. said];
    }

    /// <summary>What a screen reader knows about one thing.</summary>
    public sealed record Node(string Name, string Type, string Status, bool Enabled, string[] Children);

    /// <summary>A number and its unit, or a day and its month, stand together with a space that does not part them. A check writes them with an ordinary one.</summary>
    private static System.Windows.Automation.Condition Named(string name)
    {
        // Some of the numbers can come from the application itself, with an ordinary space, so every mixture counts.
        List<string> ways = [name];
        string months = string.Join('|', Lang.Culture.DateTimeFormat.AbbreviatedMonthGenitiveNames.Where(month => month.Length > 0).Select(Regex.Escape));
        foreach (var unit in Regex.Matches(name, $@"(?<=\d) (?=%|[KMGTP]?B\b|(?:{months})(?!\p{{L}}))").Take(4)) ways.AddRange([.. ways.Select(way => way.Remove(unit.Index, 1).Insert(unit.Index, "\u00a0"))]);
        System.Windows.Automation.Condition[] names = [.. ways.Select(way => new PropertyCondition(AutomationElement.NameProperty, way))];
        return names.Length == 1 ? names[0] : new OrCondition(names);
    }

    /// <summary>
    /// The first thing with this name. The button of a settings line says its line too, "Open, Licence", and "Open" finds it. UI Automation has the words on it as a text of their own, and here they stand for the button.
    /// </summary>
    private AutomationElement? Called(string name, ControlType? type = null)
    {
        var named = Named(name);
        var first = root.FindFirst(TreeScope.Descendants, type is null ? named : new AndCondition(named, new PropertyCondition(AutomationElement.ControlTypeProperty, type)));
        if (type is not null && type != ControlType.Button) return first;
        if (first is null) return Longer(name).FirstOrDefault();
        if (type is null && first.Current.ControlType == ControlType.Text && TreeWalker.ControlViewWalker.GetParent(first) is { } around && around.Current.ControlType == ControlType.Button && GoesOn(around.Current.Name, name)) return around;
        return first;
    }

    private static bool GoesOn(string words, string name) => words.StartsWith(name + ", ", StringComparison.Ordinal);

    /// <summary>The buttons whose name goes on after these words with what they belong to. All names come in one answer, because a panel can close meanwhile and take its buttons along.</summary>
    private AutomationElement[] Longer(string name)
    {
        var names = new CacheRequest();
        names.Add(AutomationElement.NameProperty);
        using var _ = names.Activate();
        return [.. root.FindAll(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty, true)))
            .Cast<AutomationElement>().Where(one => GoesOn(one.Cached.Name, name))];
    }

    /// <summary>
    /// What a screen reader finds under this name, or null. A label and its input share a name, so ask for the type there.
    /// The button of a settings line says its line too, "Open, Licence". "Open" finds the first of them when nothing is called just that.
    /// </summary>
    public Node? Find(string name, ControlType? type = null) => Client(() =>
    {
        if (Called(name, type) is not { } element) return null;
        var parts = new List<string>();
        for (var child = TreeWalker.ControlViewWalker.GetFirstChild(element); child != null; child = TreeWalker.ControlViewWalker.GetNextSibling(child))
            parts.Add(child.Current.Name);
        var now = element.Current;
        return new Node(now.Name, now.ControlType.ProgrammaticName.Replace("ControlType.", ""), now.ItemStatus, now.IsEnabled, [.. parts]);
    });

    /// <summary>Press the button with this name as a screen reader does. Where several of a kind stand on a page, a name goes on with what the button belongs to: "Open" finds "Open, Letters" when it is the only one.</summary>
    public void Invoke(string name)
    {
        Client(() => Pressed(name));
        // The window answers a screen reader first and does the work after it.
        Render();
    }

    private bool Pressed(string name)
    {
        // A panel can have the same name as its button.
        var canPress = new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty, true);
        var element = root.FindFirst(TreeScope.Descendants, new AndCondition(Named(name), canPress));
        if (element is null)
        {
            var longer = Longer(name);
            element = longer is [var only] ? only : throw new InvalidOperationException(longer.Length == 0 ? $"There is no button \"{name}\"." : $"There is more than one button \"{name}\": {string.Join("; ", longer.Select(one => one.Current.Name))}.");
        }
        ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        return true;
    }

    /// <summary>
    /// Turn the switch or the tick box with this name as a screen reader does. WPF then changes the box without a click, so this finds a program that only hears the click.
    /// </summary>
    public void Toggle(string name)
    {
        Client(() =>
        {
            // The words beside a box have the same name.
            var element = root.FindFirst(TreeScope.Descendants, new AndCondition(Named(name), new PropertyCondition(AutomationElement.IsTogglePatternAvailableProperty, true)))
                ?? throw new InvalidOperationException($"There is no switch and no tick box \"{name}\".");
            ((TogglePattern)element.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            return true;
        });
        Render();
    }

    /// <summary>Ask a UI Automation client about the element with this name. It finds the button of a settings line as <see cref="Find"/> does.</summary>
    public T Ask<T>(string name, Func<AutomationElement, T> read) => Client(() =>
    {
        // Right after a menu closed the client can still see the window without its parts.
        for (int tries = 0; ; tries++)
        {
            if (Called(name) is { } element) return read(element);
            if (tries == 20) throw new InvalidOperationException($"Nothing has the name \"{name}\".");
            Thread.Sleep(50);
        }
    });

    /// <summary>Post a key to this window, or to its open menu. No other program receives it. Pressed again before it is let go, it counts as held.</summary>
    public void Press(Key key, bool down = true, bool up = true, ModifierKeys with = ModifierKeys.None)
    {
        // Only a window of this thread can be the answer. An open menu is a window of its own.
        var handle = GetFocus();
        if (handle == 0) handle = new WindowInteropHelper(Window).Handle;
        int code = KeyInterop.VirtualKeyFromKey(key);
        // Windows sends F10 and every key with Alt as a system key.
        bool alt = with.HasFlag(ModifierKeys.Alt);
        int message = alt || key == Key.F10 ? 0x104 : 0x100, held = alt ? 1 << 29 : 0, again = down && this.down == key ? 1 << 30 : 0;
        this.down = up ? Key.None : key;
        var before = new byte[256];
        GetKeyboardState(before);
        if (with != ModifierKeys.None)
        {
            // Only this thread sees these keys as pressed.
            var keys = (byte[])before.Clone();
            foreach (var (modifier, both, left) in new[] { (ModifierKeys.Control, 0x11, 0xa2), (ModifierKeys.Shift, 0x10, 0xa0), (ModifierKeys.Alt, 0x12, 0xa4) })
                if (with.HasFlag(modifier)) keys[both] = keys[left] = 0x80;
            SetKeyboardState(keys);
        }
        Check((!down || PostMessage(handle, message, code, 1 | held | again)) && (!up || PostMessage(handle, message + 1, code, unchecked((int)0xc0000001) | held)), $"Unable to deliver {key} to the test window.");
        Render();
        if (down && up && !IsWindow(handle))
        {
            // The press closed its window, and the release went with it. Windows gives a release to the window that has the keyboard then. Without it the next press of this key would count as held.
            handle = GetFocus();
            if (handle == 0) handle = new WindowInteropHelper(Window).Handle;
            if (handle != 0 && PostMessage(handle, message + 1, code, unchecked((int)0xc0000001) | held)) Render();
        }
        if (with != ModifierKeys.None) SetKeyboardState(before);
    }

    /// <summary>This window is what a press at this place of the screen would reach.</summary>
    internal static bool IsInFront(nint window, int x, int y)
    {
        const int topmost = 2;
        return WindowFromPoint(new Spot(x, y)) is not 0 and var found && (found == window || GetAncestor(found, topmost) == window);
    }

    /// <summary>What stands there instead, for the message of a check. Without the title, because that can be the name of a private document.</summary>
    internal static string InFrontAt(int x, int y)
    {
        nint found = GetAncestor(WindowFromPoint(new Spot(x, y)), 2);
        if (found == 0) return $"no window at all is at {x}, {y} of the screen";
        var kind = new System.Text.StringBuilder(256);
        _ = GetClassName(found, kind, kind.Capacity);
        _ = GetWindowThreadProcessId(found, out int id);
        string program;
        try { using var process = System.Diagnostics.Process.GetProcessById(id); program = process.ProcessName; }
        catch (ArgumentException) { program = "a program that has ended"; }
        return $"{kind} of {program} is at {x}, {y} of the screen";
    }

    private static Spot Pixel(FrameworkElement element, Point? at)
    {
        var spot = element.PointToScreen(at ?? new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        return new Spot((int)Math.Round(spot.X), (int)Math.Round(spot.Y));
    }

    /// <summary>The place of an element on the screen. It is refused unless the window of this element is there, so nothing else can be pressed.</summary>
    private static Spot Place(FrameworkElement element, Point? at = null)
    {
        Check(element.IsVisible, $"Nobody can see {element}, so nobody can press it.");
        // WPF calls a row visible that is scrolled out of its list. The press would go to what stands there.
        for (var up = VisualTreeHelper.GetParent(element); up is not null; up = VisualTreeHelper.GetParent(up))
            Check(up is not ScrollContentPresenter view || new Rect(view.RenderSize).Contains(element.TranslatePoint(at ?? new Point(element.ActualWidth / 2, element.ActualHeight / 2), view)), $"{element} is scrolled out of view, so nobody can press it.");
        var pixel = Pixel(element, at);
        var source = (HwndSource)PresentationSource.FromVisual(element)!;
        bool IsThere() => IsInFront(source.Handle, pixel.X, pixel.Y);
        // A menu or a hint that closes just now is gone in a moment.
        for (int i = 0; i < 10 && !IsThere(); i++) Checks.Wait(TimeSpan.FromMilliseconds(100));
        Check(IsThere(), $"Another window covers {element}: {InFrontAt(pixel.X, pixel.Y)}.");
        return pixel;
    }

    /// <summary>Move the real pointer over the element. When the element moves meanwhile, the pointer follows, as the hand of a person does, and a line says so.</summary>
    public void Point(FrameworkElement element, Point? at = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        // What the step before changed has its new place only after the layout.
        Render();
        var spot = Place(element, at);
        for (int way = 1; ; way++)
        {
            SetCursorPos(spot.X, spot.Y);
            // Windows counts only what comes from a device as use of the PC.
            mouse_event(Move, 0, 0, 0, 0);
            Wait(TimeSpan.FromMilliseconds(60));
            Render();
            // On a busy computer WPF hears of the pointer later than Windows. What nothing can point at, such as a label, never hears of it.
            for (int i = 0; i < 20 && element.IsVisible && !element.IsMouseOver && Takes(element, at); i++) Wait(TimeSpan.FromMilliseconds(50));
            // It may go away as soon as the pointer comes.
            if (!element.IsVisible || Pixel(element, at) is var now && now == spot) return;
            Console.WriteLine($"  {element} went from {spot.X}, {spot.Y} to {now.X}, {now.Y} while the pointer came.");
            if (way == 5) return;
            spot = Place(element, at);
        }
    }

    /// <summary>A pointer at this place belongs to the element or to something in it.</summary>
    private static bool Takes(FrameworkElement element, Point? at)
    {
        if (PresentationSource.FromVisual(element)?.RootVisual is not UIElement root) return false;
        var hit = root.InputHitTest(element.TranslatePoint(at ?? new Point(element.ActualWidth / 2, element.ActualHeight / 2), root)) as DependencyObject;
        while (hit is not null && hit != element) hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
        return hit is not null;
    }

    private const int Move = 1, Down = 2, Up = 4, Turn = 0x800;

    /// <summary>Move the real pointer at the edge of the screen, as a person does who works in another program. The window hears nothing of it.</summary>
    public static void Elsewhere()
    {
        int right = (int)SystemParameters.PrimaryScreenWidth;
        var scale = VisualTreeHelper.GetDpi(Application.Current.Windows[0]).DpiScaleX;
        SetCursorPos((int)(right * scale) - 6, (int)(SystemParameters.PrimaryScreenHeight * scale / 3));
        mouse_event(Move, Environment.TickCount % 2 == 0 ? 1 : -1, 0, 0, 0);
    }

    /// <summary>Press with the real pointer.</summary>
    public void Click(FrameworkElement element, Point? at = null, int times = 1)
    {
        Point(element, at);
        // A press that lands elsewhere looks like a control that does nothing. This line in the log tells them apart.
        if (at is null && element.IsHitTestVisible && !element.IsMouseOver)
            Console.WriteLine($"  The pointer is over {Mouse.DirectlyOver?.GetType().Name ?? "nothing"} and not over {element}{(element.IsVisible ? $" at {Pixel(element, at)} with {element.ActualWidth:0} by {element.ActualHeight:0}" : ", which is gone")}.");
        Deliver(Mouse.PreviewMouseUpEvent, times, () =>
        {
            for (int i = 0; i < times; i++)
            {
                mouse_event(Down, 0, 0, 0, 0);
                mouse_event(Up, 0, 0, 0, 0);
            }
        });
        Wait(TimeSpan.FromMilliseconds(120));
        Render();
    }

    /// <summary>Turn the wheel with the pointer over an element, down for a positive number of steps and up for a negative one.</summary>
    public void Wheel(FrameworkElement element, int steps)
    {
        Point(element);
        Deliver(Mouse.PreviewMouseWheelEvent, Math.Abs(steps), () =>
        {
            for (int i = 0; i < Math.Abs(steps); i++) mouse_event(Turn, 0, 0, steps > 0 ? -120 : 120, 0);
        });
        Wait(TimeSpan.FromMilliseconds(120));
        Render();
    }

    /// <summary>Send something with the pointer and wait until this window has it. On a busy PC that takes longer.</summary>
    private void Deliver(RoutedEvent last, int times, Action send)
    {
        int heard = 0;
        void Hear(object sender, ProcessInputEventArgs e)
        {
            if (e.StagingItem.Input.RoutedEvent == last) heard++;
        }
        InputManager.Current.PostProcessInput += Hear;
        try
        {
            send();
            // The frame of a window keeps a press for itself, so there is an end.
            for (long end = Environment.TickCount64 + 2000; heard < times && Environment.TickCount64 < end;) Wait(TimeSpan.FromMilliseconds(20));
            if (heard < times) Console.WriteLine($"  The window heard {heard} of {times} {last.Name}. {(Window.IsActive ? "It" : "It is not in front, but it")} waited 2 seconds.");
        }
        finally { InputManager.Current.PostProcessInput -= Hear; }
        Render();
    }

    /// <summary>Drag files with the real pointer from one element over another, and let them go there or on a third one.</summary>
    public void Drag(FrameworkElement from, FrameworkElement over, FrameworkElement to, params string[] files) => Drag(from, over, to, new DataObject(DataFormats.FileDrop, files));

    /// <summary>The same with files that have no path, as a mail program or a ZIP folder hands them over.</summary>
    public void DragContent(FrameworkElement from, FrameworkElement over, FrameworkElement to, params (string Name, byte[] Content)[] files) => Drag(from, over, to, new DataObject(new HandedOver(files)));

    private void Drag(FrameworkElement from, FrameworkElement over, FrameworkElement to, DataObject what)
    {
        // The drag holds this thread, so the way is known before it starts.
        Spot[] way = [Place(over), Place(to)];
        Point(from);
        Deliver(Mouse.PreviewMouseDownEvent, 1, () => mouse_event(Down, 0, 0, 0, 0));
        var move = Task.Run(() =>
        {
            foreach (var spot in way)
                for (int step = 0; step < 6; step++)
                {
                    // A target hears about files only while the pointer moves.
                    Thread.Sleep(60);
                    SetCursorPos(spot.X + step, spot.Y);
                }
            Thread.Sleep(60);
            mouse_event(Up, 0, 0, 0, 0);
        });
        DragDrop.DoDragDrop(from, what, DragDropEffects.Copy);
        move.GetAwaiter().GetResult();
        Wait(TimeSpan.FromMilliseconds(150));
        Render();
    }

    /// <summary>Close the window.</summary>
    public void Dispose()
    {
        Client(() => { Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, root, listener); return true; });
        Window.Close();
    }
}
