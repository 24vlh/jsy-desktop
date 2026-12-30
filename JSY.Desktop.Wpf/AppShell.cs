using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Jsy.Desktop;

/// <summary>
/// The window of an application: the header in the title bar, pages as tabs, a side panel, messages, files that are dropped, and running work.
/// An application adds its pages and commands. Everything else that a window needs is here: moving, sizing, text size, colours, shortcuts,
/// where the keyboard is, and one question when work still runs at closing time.
/// </summary>
public class AppShell : Window
{
    private readonly PageTabs tabs = new();
    private readonly Slot front = new();
    private readonly Sheet cover = new() { Visibility = Visibility.Collapsed };
    private readonly Grid below = new();
    private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid whole = new();
    private readonly Button size = new();
    private readonly Symbol sizeSign = new("maximise", 16);
    private readonly TitleFrame frame;
    private readonly List<AppPage> pages = [];
    private SidePanel? asked;
    private AppPage? page;
    private string? place;
    private bool leaving, leavesLater;
    private UIElement? before;
    private const double HeaderHeight = 56, ButtonWidth = 46, LeastWidth = 480, LeastHeight = 400;

    /// <param name="name">The name of the application, in the header and in the taskbar.</param>
    /// <param name="icon">Leave it out: the icon of the program shows, which is ApplicationIcon in its project. Another one costs the start some hundredths of a second.</param>
    public AppShell(string name, ImageSource? icon = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        SetResourceReference(StyleProperty, "JsyWindow");
        SetResourceReference(BackgroundProperty, "surface-soft");
        SetResourceReference(WindowFrame.CaptionProperty, "surface-soft");
        (Title, Icon, Width, Height) = (name, icon, 1090, 754);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Header = new AppHeader(name, icon) { End = 3 * ButtonWidth };
        if (icon is null) Header.IsOfProgram = true;
        Jobs = new JobList();
        Jobs.StateChanged += Follow;

        tabs.SetResourceReference(StyleProperty, "PageTabs");
        AutomationProperties.SetName(tabs, Lang.Say("window.pages"));
        tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource == tabs) Turn(pages.Find(page => page.Tab == tabs.SelectedItem));
        };
        Layout = new PanelLayout(tabs);
        below.Children.Add(Layout);
        cover.Child = front;
        below.Children.Add(cover);

        var minimise = Caption("minimise", new Symbol("minimise", 16), () => SystemCommands.MinimizeWindow(this));
        var close = Caption("close", new Symbol("close", 16), () => SystemCommands.CloseWindow(this));
        Caption("maximise", sizeSign, Resize, size);
        close.Tag = "close";
        foreach (var button in (Button[])[minimise, size, close]) buttons.Children.Add(button);

        DockPanel.SetDock(Header, Dock.Top);
        Content = whole;
        whole.Children.Add(new DockPanel { Children = { Header, below } });
        whole.Children.Add(buttons);
        whole.SizeChanged += (_, _) => Edge();
        Edge();
        frame = new TitleFrame(this);
        Theme.TextZoomChanged += Fit;
        Fit();
    }

    /// <summary>The name, what is open, and the buttons at the right. <see cref="SetCommands"/> gives it the buttons.</summary>
    public AppHeader Header { get; }

    /// <summary>The place for panels beside the pages.</summary>
    public PanelLayout Layout { get; }

    /// <summary>All running work of the application. The window shows it in the taskbar, keeps the PC awake and asks before it closes.</summary>
    public JobList Jobs { get; }

    /// <summary>What works everywhere in the window: shortcuts and the command search. <see cref="SetCommands"/> adds the buttons of the header.</summary>
    public IList<Command> Commands { get; } = [];
    private Command[] head = [];
    private Command? settings, helps;

    /// <summary>
    /// The buttons at the right of the title: what this application does from everywhere, then Settings and Help, which every application has with the same words, symbols and keys, Ctrl+Comma and F1.
    /// They work from the command search too. Settings and Help are not there while <see cref="Front"/> covers the pages, and Help only with <see cref="Help"/>.
    /// </summary>
    /// <param name="settings">
    /// Makes the panel, usually with a <see cref="SettingsPage"/>. It is asked at each opening, so the panel shows what counts then. As long as the panel is open somewhere it is the same one, and it comes along to another page.
    /// </param>
    public void SetCommands(Func<SidePanel>? settings, params Command[] own)
    {
        ArgumentNullException.ThrowIfNull(own);
        foreach (var command in head) Commands.Remove(command);
        SidePanel? panel = null;
        this.settings = settings is null ? null : new Command(Lang.Say("settings.title"), () =>
        {
            if (panel is not { IsOpen: true }) panel = settings();
            var wanted = panel;
            // On another page something may have been opened from them, with things typed into it. Only there it can be asked and can stay, so the settings open there.
            if (Reachable().FirstOrDefault(other => other.Panel != wanted && PanelLayout.Chain(other.Panel).Contains(wanted)) is { } place) Page = place;
            // A panel of this page can refuse, and then they stay where they were.
            if (!Open(wanted)) return;
            foreach (var other in pages)
                if (PanelLayout.LetGo(other.Panel, wanted)) other.Panel = null;
        }, "adjustments", "Ctrl+,");
        helps = new Command(Lang.Say("help.title"), () => ShowHelp(), "help", "F1");
        head = [.. own, .. this.settings is { } first ? (Command[])[first] : [], helps];
        foreach (var command in head) Commands.Add(command);
        Arrange();
        Header.SetCommands(head);
    }

    /// <summary>Open the settings that <see cref="SetCommands"/> got, for example from the sign beside the clock. Without them, or while <see cref="Front"/> covers the pages, nothing happens.</summary>
    public void OpenSettings() => _ = settings?.Run();

    private void Arrange()
    {
        settings?.IsHidden = Front is not null;
        helps?.IsHidden = Front is not null || Help is null && helpRequested is null;
    }

    /// <summary>F1 was pressed. The words are the subject of the open panel or page. Without a handler F1 does nothing.</summary>
    public event Action<string>? HelpRequested
    {
        add
        {
            helpRequested += value;
            Arrange();
        }
        remove
        {
            helpRequested -= value;
            Arrange();
        }
    }
    private Action<string>? helpRequested;

    /// <summary>The texts of the help, read when somebody asks for help for the first time: <c>shell.Help = () => new HelpSubjects(app.Options.From)</c>.</summary>
    public Func<HelpSubjects>? Help
    {
        get;
        set
        {
            field = value;
            Arrange();
        }
    }
    private HelpPanel? help;

    /// <summary>Open the help, as F1 does. Without a subject that is the one of the open panel or page.</summary>
    public void ShowHelp(string? subject = null)
    {
        subject ??= Panel is { HelpSubject.Length: > 0 } panel ? panel.HelpSubject : page?.HelpSubject ?? "";
        if (Help is { } read) (help ??= new HelpPanel(read())).Show(this, subject);
        else helpRequested?.Invoke(subject);
    }

    /// <summary>The shell in front, or the first one.</summary>
    public static AppShell? Current => Application.Current?.Windows.OfType<AppShell>().OrderByDescending(shell => shell.IsActive).FirstOrDefault();

    // ---- Pages

    public IReadOnlyList<AppPage> Pages => pages;

    /// <summary>The page that shows. Setting it opens it.</summary>
    public AppPage? Page
    {
        get => page;
        set
        {
            if (value is not null && pages.Contains(value)) tabs.SelectedItem = value.Tab;
        }
    }

    public event Action? PageChanged;

    /// <summary>Add a page. With one page only there are no tabs.</summary>
    /// <param name="make">Makes the content when the page opens for the first time, so the window does not wait for it. Usually a <see cref="ListPage"/>.</param>
    public AppPage AddPage(string name, Func<UIElement> make)
    {
        var added = new AppPage(name, make);
        added.Hidden += ShowTabs;
        pages.Add(added);
        tabs.Items.Add(added.Tab);
        ShowTabs();
        if (pages.Count == 1) tabs.SelectedIndex = 0;
        return added;
    }

    /// <summary>Everything begins at the same distance from the left edge: the mark, the first tab and the work. A narrow window keeps less.</summary>
    private void Edge()
    {
        if (whole.ActualWidth is > 0 and < 640) whole.SetValue(Sheet.EdgeProperty, 16d);
        else whole.SetResourceReference(Sheet.EdgeProperty, "sheet");
        double before = Sheet.GetEdge(whole) - 12;
        Theme.SetTabsInset(tabs, new Thickness(before, 0, before, 0));
    }

    private void ShowTabs()
    {
        bool several = Reachable().Count() > 1;
        foreach (var page in pages) page.Tab.Visibility = several && !page.IsHidden ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Turn(AppPage? next)
    {
        if (next is null || next == page) return;
        // Every page keeps its own panel, with everything typed in it. Coming back shows it again.
        if (page is not null) page.Panel = Layout.TakeAway();
        page = next;
        next.Open();
        Motion.Fade(next.Content);
        Layout.PutBack(next.Panel);
        next.Panel = null;
        PageChanged?.Invoke();
    }

    /// <summary>
    /// One thing in place of all pages, for example a <see cref="TaskPage"/> that unlocks the application or an <see cref="EmptyPage"/> when nothing is open.
    /// Pages and panels stay as they are and come back with null. Meanwhile nobody can see or reach them.
    /// </summary>
    public UIElement? Front
    {
        get => front.Child;
        set
        {
            if (front.Child == value) return;
            if (front.Child is null) before = Accessibility.Focused();
            bool held = below.IsKeyboardFocusWithin || Keyboard.FocusedElement is null or Window;
            front.Content = value;
            cover.Visibility = front.Visibility;
            Layout.Visibility = value is null ? Visibility.Visible : Visibility.Hidden;
            Arrange();
            if (!held) return;
            if (value is not null) Accessibility.Open(front, () => Accessibility.Enter(front, below, orButton: true));
            else
            {
                UpdateLayout();
                Return(before);
            }
        }
    }

    private void Return(UIElement? target)
    {
        if (target is { IsVisible: true } and not Window && target.Focus()) return;
        if (Layout.Panel is { } panel) panel.FocusInside();
        else if (!Accessibility.FocusField(tabs)) Accessibility.FocusFirst(tabs);
    }

    // ---- Panels and messages

    /// <summary>The panel that is open beside the page, or null.</summary>
    public SidePanel? Panel => Layout.Panel;

    /// <summary>Open a panel with the keyboard in it. False when another one refused to close.</summary>
    public bool Open(SidePanel panel) => Layout.Open(panel);

    /// <summary>Show the details of a chosen row while the keyboard stays in the list. See <see cref="PanelLayout.Show"/>.</summary>
    public bool Show(SidePanel panel) => Layout.Show(panel);

    /// <summary>Close the open panel, or go back to the one it came from, without asking it.</summary>
    public void ClosePanel() => Layout.Close();

    /// <summary>
    /// Close every panel of every page, and the ones that they lead back to, without asking any of them. For an application that locks:
    /// nothing that was typed or shown is left on a page that does not show either. The open page stays, and work that a panel started goes on.
    /// </summary>
    public void ClosePanels()
    {
        foreach (var other in pages)
        {
            var panel = other.Panel;
            other.Panel = null;
            PanelLayout.End(panel);
        }
        Layout.EndAll();
    }

    /// <summary>The messages of the open page.</summary>
    public NoticeBar? Notices => page?.Notices;

    /// <summary>Say a result above the open page. See <see cref="NoticeBar.Tell"/>.</summary>
    public Notice? Tell(Outcome outcome, string message, Command? action = null, string title = "", string details = "") =>
        Notices?.Tell(outcome, message, action, title, details);

    /// <summary>Ask before something that cannot be undone. The answer is true only when the person pressed the button with the verb.</summary>
    public async Task<bool> Ask(ConfirmPanel question)
    {
        ArgumentNullException.ThrowIfNull(question);
        // A question from inside a panel leads back to it.
        if (Panel is { } open && open != question) question.Previous = open;
        question.Decided += () => { if (Panel == question) Layout.Close(); };
        if (!Layout.Open(question)) return false;
        return await Command.Wait(question);
    }

    /// <summary>
    /// Bring an error to the panel that the control is in, or to the page when that panel is closed or there is none. Null when there is no shell.
    /// It has the same words as in a job, see <see cref="Job.Explain"/>, and the message itself stands in its details.
    /// </summary>
    /// <param name="subject">A message about the same subject takes the place of the one before.</param>
    internal static Notice? Report(UIElement? from, string title, Exception problem, string subject = "") =>
        PlaceOf(from)?.Tell(Outcome.Failure, Job.InWords(problem), title: title, details: problem.ToString(), subject: subject);

    /// <summary>The messages of the open panel around this control, or those of the page.</summary>
    internal static NoticeBar? PlaceOf(UIElement? from)
    {
        for (DependencyObject? part = from; part is not null; part = VisualTreeHelper.GetParent(part) ?? LogicalTreeHelper.GetParent(part))
            if (part is SidePanel { IsOpen: true } panel) return panel.Notices;
        return (from is null ? Current : GetWindow(from) as AppShell ?? Current)?.Notices;
    }

    /// <summary>
    /// Take files anywhere in the window by their paths. The area shows only while they are held over it. Use <see cref="TakeContent"/> when a name and a content are enough,
    /// because it takes attachments from a mail program too.
    /// </summary>
    /// <param name="accepts">May these be dropped? It is asked while they are held, so answer from the names alone.</param>
    public DropArea TakeFiles(string title, string detail, Action<IReadOnlyList<string>> take, Func<IReadOnlyList<string>, bool>? accepts = null)
    {
        ArgumentNullException.ThrowIfNull(take);
        var area = Around(title, detail, accepts);
        area.Dropped += take;
        return area;
    }

    /// <summary>
    /// The same with the content: files of a folder, attachments from a mail program, files from a browser and out of a ZIP folder. What has no path stays in memory.
    /// </summary>
    /// <param name="take">Look at <see cref="TakenFile.Problem"/> first. The other program can refuse a file.</param>
    public DropArea TakeContent(string title, string detail, Action<IReadOnlyList<TakenFile>> take, Func<IReadOnlyList<string>, bool>? accepts = null)
    {
        ArgumentNullException.ThrowIfNull(take);
        var area = Around(title, detail, accepts);
        area.Taken += take;
        return area;
    }

    private DropArea Around(string title, string detail, Func<IReadOnlyList<string>, bool>? accepts)
    {
        var area = new DropArea(title, detail) { Surface = below, Cover = true, Accepts = paths => IsEnabled && accepts?.Invoke(paths) != false };
        below.Children.Add(area);
        return area;
    }

    // ---- Keys

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // The control with the keyboard had the key first, for example a field that uses Delete itself.
        if (e.Handled || Accessibility.Turn(e, front, page?.Content, Panel) || e.IsRepeat) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var keys = Keyboard.Modifiers;
        var from = Accessibility.Focused();
        IEnumerable<Command> here = Front is null && page is not null ? page.Commands.Concat(Commands) : Commands;
        if (here.FirstOrDefault(command => command.Fits(e)) is { } wanted)
        {
            e.Handled = true;
            _ = wanted.Run(from);
        }
        else if (key == Key.Escape && keys == ModifierKeys.None && Front is null && Panel is not null)
        {
            // The keyboard is outside of the page, for example on a tab.
            e.Handled = true;
            Layout.Leave();
        }
        else if (key == Key.F6 && keys is ModifierKeys.None or ModifierKeys.Shift) e.Handled = Step(keys == ModifierKeys.None);
        else if (key == Key.P && keys == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            CommandSearch.Open(this);
        }
        else if (key == Key.F1 && keys == ModifierKeys.None && (Help is not null || helpRequested is not null))
        {
            e.Handled = true;
            ShowHelp();
        }
        else if (key == Key.F5 && keys == ModifierKeys.None && Front is null && page?.Refresh is { } refresh)
        {
            e.Handled = true;
            _ = refresh.Run(from);
        }
        else if (key is Key.K or Key.F && keys == ModifierKeys.Control && Front is null) e.Handled = Search();
        else if (keys == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9 && Front is null && Reachable().ElementAtOrDefault(key - Key.D1) is { } other)
        {
            e.Handled = true;
            Page = other;
            other.Tab.Focus();
        }
    }

    private IEnumerable<AppPage> Reachable() => pages.Where(page => !page.IsHidden);

    /// <summary>Go to the next large part of the window: header, page, panel.</summary>
    private bool Step(bool forward)
    {
        List<UIElement> parts = [Header, Front is null ? tabs : front];
        if (Front is null && Panel is { } panel)
        {
            if (panel.Covers) parts.Remove(tabs);
            parts.Add(panel);
        }
        int now = parts.FindIndex(part => part.IsKeyboardFocusWithin);
        for (int i = 1; i <= parts.Count; i++)
        {
            var next = parts[(now + (forward ? i : parts.Count - i) + parts.Count) % parts.Count];
            if (next is SidePanel side) side.FocusInside();
            else if (next == Header ? !Accessibility.FocusFirst(next) : !Accessibility.FocusField(next) && !Accessibility.FocusFirst(next)) continue;
            return true;
        }
        return false;
    }

    /// <summary>Put the keyboard into the search of the page. A panel that covers the page is left open and keeps the keyboard.</summary>
    private bool Search()
    {
        if (Panel is { Covers: true } || Find(tabs) is not { } field) return false;
        field.SelectAll();
        return field.Focus();

        static SearchField? Find(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                if (VisualTreeHelper.GetChild(parent, i) is var child && child is not UIElement { IsVisible: false } && (child as SearchField ?? Find(child)) is { } found) return found;
            return null;
        }
    }

    // ---- The frame

    /// <summary>
    /// Where the window is and how wide its panel is, as a text to save. Set it before the window shows. When that screen is gone, the window opens
    /// in the middle in its usual size.
    /// </summary>
    public string Place
    {
        get
        {
            nint handle = new WindowInteropHelper(this).Handle;
            if (handle == 0) return place ?? "";
            var now = Native.Where(handle).Normal;
            return string.Create(CultureInfo.InvariantCulture, $"{now.Left} {now.Top} {now.Right} {now.Bottom} {(WindowState == WindowState.Maximized ? 1 : 0)} {Layout.PanelWidth:0}");
        }
        set => place = value;
    }

    /// <summary>The same without the window: only the width of the side panel. A rectangle without a size leaves the window where it opens usually.</summary>
    internal static string OnlyPanel(string place) => place.Length == 0 ? "" : "0 0 0 0 0 " + place.Split(' ')[^1];

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        // Windows shows its choice of layouts only over a button that it knows as its own. This has to come before the frame answers.
        HwndSource.FromHwnd(handle)?.AddHook(Listen);
        Fit();
        int[] saved = [.. (place ?? "").Split(' ').Select(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : int.MinValue)];
        if (saved.Length == 6 && !saved.Contains(int.MinValue))
        {
            if (Native.Move(handle, new Native.Box { Left = saved[0], Top = saved[1], Right = saved[2], Bottom = saved[3] })) WindowStartupLocation = WindowStartupLocation.Manual;
            if (saved[4] == 1) WindowState = WindowState.Maximized;
            Layout.PanelWidth = saved[5];
        }
        // WPF has it in the middle now, also when it is larger than the screen. Then its header would be above the edge.
        if (WindowStartupLocation == WindowStartupLocation.CenterScreen) Native.Move(handle, Native.Where(handle).Normal);
        Fit();
    }

    private nint Listen(nint window, int message, nint wide, nint exact, ref bool handled)
    {
        switch (message)
        {
            case Native.NonClientHitTest when size.IsVisible:
                var point = size.PointFromScreen(new Point((short)(exact & 0xFFFF), (short)(exact >> 16 & 0xFFFF)));
                bool over = point.X >= 0 && point.Y >= 0 && point.X < size.ActualWidth && point.Y < size.ActualHeight;
                WindowFrame.SetIsOver(size, over);
                if (!over)
                {
                    WindowFrame.SetIsDown(size, false);
                    break;
                }
                handled = true;
                return Native.MaximiseButton;
            case Native.NonClientLeave:
                WindowFrame.SetIsOver(size, false);
                WindowFrame.SetIsDown(size, false);
                break;
            case Native.NonClientDown or Native.NonClientDouble when wide == Native.MaximiseButton:
                WindowFrame.SetIsDown(size, true);
                handled = true;
                break;
            case Native.NonClientUp when wide == Native.MaximiseButton:
                handled = true;
                if (!WindowFrame.GetIsDown(size)) break;
                WindowFrame.SetIsDown(size, false);
                Resize();
                break;
        }
        return 0;
    }

    private void Resize()
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private Button Caption(string name, Symbol sign, Action press, Button? button = null)
    {
        button ??= new Button();
        button.SetResourceReference(StyleProperty, "JsyCaption");
        (button.Content, button.Width, button.Height, button.Focusable) = (sign, ButtonWidth, HeaderHeight - 1, false);
        AutomationProperties.SetName(button, Lang.Say("window." + name));
        button.ToolTip = Lang.Say("window." + name);
        TitleFrame.SetIsPressable(button, true);
        button.Click += (_, _) => press();
        return button;
    }

    protected override void OnStateChanged(EventArgs e)
    {
        Fit();
        base.OnStateChanged(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Fit();
    }

    /// <summary>The place to hold the window, its least size and its edge fit the text size, the screen and whether it is maximised.</summary>
    private void Fit()
    {
        double zoom = Theme.TextZoom;
        nint handle = new WindowInteropHelper(this).Handle;
        bool whole = WindowState == WindowState.Maximized;
        // Windows makes a maximised window a little larger than the screen, so that its edges for sizing are outside.
        Padding = new Thickness(whole && handle != 0 ? Native.Overlap(handle) / VisualTreeHelper.GetDpi(this).DpiScaleY : 0);
        frame.Height = HeaderHeight * zoom + Padding.Top;
        var room = Native.Room(this);
        (MinWidth, MinHeight) = (Math.Min(LeastWidth * zoom, room.Width), Math.Min(LeastHeight, room.Height));
        sizeSign.Glyph = whole ? "restoreDown" : "maximise";
        AutomationProperties.SetName(size, Lang.Say(whole ? "window.restore" : "window.maximise"));
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Header.IsBehind = false;
        if (TaskbarItemInfo is not null) ShowProgress();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        Header.IsBehind = true;
    }

    // ---- Running work and closing

    private TraySign? sign;
    private bool waits;
    private bool gone;
    private bool quits;

    /// <summary>
    /// The sign beside the clock, for an application that goes on working without its window. While it is there, closing the window only hides it,
    /// with everything as it is. A press on the sign brings it back, and <see cref="Quit"/> ends the application.
    /// Set it where the window is made. A start with <see cref="AppStart.Quietly"/> then shows only the sign.
    /// </summary>
    public TraySign? Sign
    {
        get => sign;
        set
        {
            if (sign == value) return;
            if (sign is not null)
            {
                sign.Pressed -= BringBack;
                sign.Dispose();
            }
            sign = value;
            if (sign is not null) sign.Pressed += BringBack;
            else if (!IsVisible && (IsLoaded || waits) && !gone) BringBack();
        }
    }

    /// <summary>The application has started and its window is still to come. Only its sign shows.</summary>
    internal void Wait()
    {
        waits = true;
        Waits?.Invoke();
    }

    /// <summary>The window begins its life beside the clock, without being shown.</summary>
    internal event Action? Waits;

    /// <summary>Show the window again and bring it to the front. A press on the sign does it too.</summary>
    public void BringBack()
    {
        Show();
        if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
        Activate();
    }

    /// <summary>Close the window for good, also with a <see cref="Sign"/>. Open forms and running work are asked about as always.</summary>
    public void Quit()
    {
        quits = true;
        // Only a question needs the window. Without one it would light up just to go away.
        if (!IsVisible && (Panel is not null || Jobs.Active.Count > 0)) BringBack();
        Close();
        quits = false;
    }

    private Job[] running = [];

    private void Follow()
    {
        Job[] active = [.. Jobs.Active], ended = [.. running.Except(active)];
        foreach (var job in ended) job.Changed -= ShowProgress;
        foreach (var job in active.Except(running)) job.Changed += ShowProgress;
        if (active.Length > 0 != running.Length > 0) Native.StayAwake(active.Length > 0);
        running = active;
        ShowProgress();
        if (active.Length > 0) return;
        if (ended.Length > 0 && !IsActive)
        {
            // Someone who went on with other work sees that this one ended, and whether it needs them.
            if (ended.Any(job => job.State is JobState.Failed or JobState.Unknown or JobState.Partly)) TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Error;
            if (ended.Any(job => job.Elapsed.TotalSeconds > 5) && new WindowInteropHelper(this).Handle is not 0 and var handle) Native.Flash(handle);
        }
        if (leavesLater) Leave();
    }

    private void ShowProgress()
    {
        var button = TaskbarItemInfo ??= new TaskbarItemInfo();
        int?[] parts = [.. running.Where(job => job.State != JobState.Waiting).Select(job => job.Percent)];
        button.ProgressState = parts.Length == 0 ? TaskbarItemProgressState.None : parts.Contains(null) ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;
        button.ProgressValue = parts.Length == 0 ? 0 : parts.Average(part => part ?? 0) / 100;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || leaving) return;
        if (sign is not null && !quits)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        for (var panel = Panel; panel is not null; panel = panel.Previous)
            if (panel != asked && !panel.MayClose())
            {
                e.Cancel = true;
                return;
            }
        if (Jobs.Active.Count == 0) return;
        e.Cancel = true;
        AskToLeave();
    }

    /// <summary>Close without the question about running work, for example when a new window takes the place of this one.</summary>
    internal void Leave()
    {
        leaving = true;
        Close();
    }

    private void AskToLeave()
    {
        if (asked is not null && Panel == asked) return;
        var question = asked = new SidePanel { Title = Lang.Say("leave.title") };
        var now = new Command(Lang.Say("leave.now"), StopAndClose) { IsDanger = true };
        var later = new Command(Lang.Say("leave.later"), CloseLater);
        var stay = new Command(Lang.Say("leave.stay"), Layout.Close);
        var lines = new Stack();
        var message = Words.Body(Lang.Say("leave.message"));
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        void List()
        {
            var active = Jobs.Active;
            lines.Children.Clear();
            foreach (var job in active) lines.Children.Add(new PanelLine("runHistory", job.Title, job.Now, job.Percent is { } percent ? Lang.Percent(percent) : null));
            // One work is stopped with its own words, for example "Stop copying and close".
            now.Words = active is [{ StopWords: { Length: > 0 } stop }] ? Lang.Say("leave.one", stop) : Lang.Say("leave.now");
            now.Off = active.FirstOrDefault(job => job.StopWords.Length == 0) is { } solid ? $"{Lang.Say("leave.fixed", solid.Title)} {solid.MustFinishWords}".TrimEnd() : null;
            // Work can lose its stop while the question is open. Then closing stops nothing, and the hint of a button that is off reaches no keyboard.
            string words = now.Off ?? Lang.Say("leave.message");
            if (message.Text != words)
            {
                message.Text = words;
                Accessibility.Announce(message);
            }
            if (active.Count == 0 && Panel == question && !leavesLater) Layout.Close();
        }
        question.Body = new Stack(message, lines);
        question.SetCommands(stay, later, now);
        Jobs.Changed += List;
        question.Closed += (_, _) => Jobs.Changed -= List;
        List();
        Front = null;
        Layout.Open(question);
    }

    private async Task StopAndClose()
    {
        await Jobs.StopAll();
        Leave();
    }

    private void CloseLater()
    {
        leavesLater = true;
        Layout.Close();
        Tell(Outcome.Information, Lang.Say("leave.waiting"), new Command(Lang.Say("leave.open"), () => { leavesLater = false; }))!.Lasts = null;
    }

    protected override void OnClosed(EventArgs e)
    {
        gone = true;
        Sign = null;
        Theme.TextZoomChanged -= Fit;
        Jobs.StateChanged -= Follow;
        foreach (var job in running) job.Changed -= ShowProgress;
        if (running.Length > 0) Native.StayAwake(false);
        base.OnClosed(e);
    }
}

/// <summary>One page of an <see cref="AppShell"/>. Its content is made when it opens for the first time.</summary>
public sealed class AppPage
{
    private readonly Func<UIElement> make;
    private readonly NoticeBar own = new();
    private UIElement? content;

    internal AppPage(string name, Func<UIElement> make)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.make = make ?? throw new ArgumentNullException(nameof(make));
        Tab = new TabItem { Header = name };
    }

    internal TabItem Tab { get; }

    /// <summary>The panel that was open when the person went to another page.</summary>
    internal SidePanel? Panel { get; set; }

    public string Name { get => (string)Tab.Header; set => Tab.Header = value; }

    /// <summary>A small number after the name, for example how many records need attention. Empty shows none.</summary>
    public string Count { get => Theme.GetCount(Tab); set => Theme.SetCount(Tab, value); }

    /// <summary>The page has no place now, for example without a list that it needs. Open another page before you hide the open one.</summary>
    public bool IsHidden
    {
        get;
        set
        {
            field = value;
            Hidden?.Invoke();
        }
    }

    internal event Action? Hidden;

    /// <summary>The content, or null before the page was open.</summary>
    public UIElement? Content => content;

    /// <summary>The messages of this page. One with a place of its own for them, such as <see cref="ListPage"/>, shows them there, and every other one above its content.</summary>
    public NoticeBar Notices => content is IHasNotices page ? page.Notices : own;

    /// <summary>Read the data again. F5 does it.</summary>
    public Command? Refresh { get; set; }

    /// <summary>What works only on this page. Its shortcuts come before those of the window.</summary>
    public IList<Command> Commands { get; } = [];

    /// <summary>The subject of the help that F1 opens here.</summary>
    public string HelpSubject { get; set; } = "";

    /// <summary>The page opened, also when it opens again.</summary>
    public event Action? Opened;

    internal void Open()
    {
        if (content is null)
        {
            content = make();
            if (content is IHasNotices) Tab.Content = content;
            else
            {
                var bar = new Slot { Room = new Thickness(0, 12, 0, 0), KeepsEdge = true, Child = own };
                DockPanel.SetDock(bar, Dock.Top);
                Tab.Content = new DockPanel { Children = { bar, content } };
            }
        }
        Opened?.Invoke();
    }
}
