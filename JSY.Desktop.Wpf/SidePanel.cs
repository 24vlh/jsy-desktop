using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// Details or a form at the right of a list, shown by <see cref="PanelLayout"/>. Keep the object to keep what was typed:
/// opened again, it goes on in the field where the person stopped. Only a secret is gone: every <see cref="SecretField"/> and <see cref="PaperCodeField"/> in it is emptied when it closes.
/// </summary>
public class SidePanel : Border
{
    private readonly RunningText title = new() { FontSize = 22, LineHeight = 30, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock detail = Words.Small("");
    private readonly Button leave = new() { Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Symbol sign = new("close", 18);
    private readonly DockPanel header = new();
    private readonly Grid top = Column(), middle = Column(), bottom = Column();
    private readonly StackPanel words;
    private readonly ScrollViewer scroll = new() { Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Cluster buttons = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Strip footer = new();
    private readonly NoticeBar notices = new();
    private readonly Slot status = new();
    private MenuButton? menu;
    private string? closeText, backText;
    private string name = "";
    private SidePanel? previous;
    private bool covers, wide;
    private double contentWidth = 760;
    private UIElement? body, field;

    public SidePanel()
    {
        words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Ends(title, status), detail } };
        leave.Content = sign;
        leave.SetResourceReference(StyleProperty, "JsyBareButton");
        leave.SetResourceReference(MinWidthProperty, "target");
        leave.Click += (_, _) => LeaveRequested?.Invoke(this, EventArgs.Empty);
        header.Children.Add(leave);
        header.Children.Add(words);
        // The three parts end at the same place, but the scroll bar and the line above the buttons reach the edge.
        top.Children.Add(header);
        bottom.Children.Add(new StackPanel { Children = { notices, buttons } });
        scroll.Content = middle;
        Theme.SetIsBarOver(scroll, true);
        FillsHeight = false;
        footer.Child = bottom;
        detail.Visibility = Visibility.Collapsed;
        var content = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        foreach (var part in (UIElement[])[top, footer, scroll]) content.Children.Add(part);
        Child = content;
        // Not a button: the one that was used last, such as Remove, should not be ready for the next record.
        scroll.GotKeyboardFocus += (_, e) =>
        {
            if (Accessibility.IsField(e.NewFocus)) field = (UIElement)e.NewFocus;
        };
        Fit();
    }

    private static Grid Column() => new() { ColumnDefinitions = { new ColumnDefinition() } };

    private void Fit()
    {
        foreach (var part in (Grid[])[top, bottom]) part.ColumnDefinitions[0].MaxWidth = contentWidth;
        Draw();
    }

    public string Title
    {
        get => title.Said();
        set
        {
            title.Text = value;
            Accessibility.Name(this, ref name, value ?? "");
        }
    }

    /// <summary>One line below the title. Empty shows none.</summary>
    public string Detail
    {
        get => detail.Said();
        set
        {
            detail.Text = value;
            detail.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>The state of the thing that the panel shows, beside its title: a <see cref="StateLabel"/> or a short text. Below the title when there is no room.</summary>
    public object? Status { get => status.Content; set => status.Content = value; }

    /// <summary>What else can be done with the thing that the panel shows, in the header beside the button that closes.</summary>
    public MenuButton? Menu
    {
        get => menu;
        set
        {
            if (menu is not null) header.Children.Remove(menu);
            menu = value;
            if (menu is null) return;
            menu.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(menu, Dock.Right);
            header.Children.Insert(1, menu);
            Draw();
        }
    }

    /// <summary>
    /// The content is as high as the panel and scrolls itself, for example a <see cref="RecordList{T}"/> with thousands of lines or a log. Otherwise the panel scrolls all of it.
    /// </summary>
    public bool FillsHeight
    {
        get => scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled;
        set
        {
            scroll.VerticalScrollBarVisibility = value ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            // Other content begins at the top, also when it is short and would centre itself in a high place.
            middle.VerticalAlignment = value ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        }
    }

    /// <summary>The content, usually a <see cref="Stack"/>. It scrolls when it is too long. New content starts at its top.</summary>
    public UIElement? Body
    {
        get => body;
        set
        {
            // The panel itself has the keyboard while its content has no field.
            bool held = scroll.IsKeyboardFocusWithin || IsKeyboardFocused;
            middle.Children.Clear();
            body = value;
            Draw();
            if (value is not null) middle.Children.Add(value);
            scroll.ScrollToTop();
            if (held && (IsKeyboardFocused || !Accessibility.Holds(this))) FocusInside();
        }
    }

    /// <summary>What a screen reader calls the button that closes the panel.</summary>
    public string CloseText { get => closeText ?? Lang.Say("panel.close"); set { closeText = value; Draw(); } }

    /// <summary>What a screen reader calls the arrow that leads back.</summary>
    public string BackText { get => backText ?? Lang.Say("panel.back"); set { backText = value; Draw(); } }

    /// <summary>What went wrong or what matters now, directly above the buttons, so it is in view wherever the content is scrolled to.</summary>
    public NoticeBar Notices => notices;

    /// <summary>The subject of the help that F1 opens while this panel is open. Without one it is the subject of the page.</summary>
    public string HelpSubject { get; set; } = "";

    /// <summary>Cover the list also in a wide window, for a long task.</summary>
    public bool IsWide
    {
        get => wide;
        set
        {
            if (wide == value) return;
            wide = value;
            WidthChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// The widest that title, content and buttons become when the panel covers the list, so lines stay easy to read.
    /// Raise it for content that needs the room, for example a table.
    /// </summary>
    public double ContentWidth
    {
        get => contentWidth;
        set
        {
            contentWidth = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
            Fit();
        }
    }

    /// <summary>The panel this one was opened from. Leaving this one leads back to it.</summary>
    public SidePanel? Previous
    {
        get => previous;
        set
        {
            for (var panel = value; panel is not null; panel = panel.previous)
                if (panel == this) throw new ArgumentException("A panel cannot lead back to itself.", nameof(value));
            previous = value;
            Draw();
        }
    }

    /// <summary>The person wants to leave, or another panel should take the place. Set Cancel to keep this one open.</summary>
    public event EventHandler<CancelEventArgs>? Closing;

    /// <summary>The panel is gone. Work that it started goes on.</summary>
    public event EventHandler? Closed;

    /// <summary>
    /// The buttons below the content, from left to right. The main one comes last, and Enter in a field presses it. A red one needs its own press. A <see cref="SplitButton"/> counts as its main part.
    /// </summary>
    public void SetButtons(params FrameworkElement[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        bool held = buttons.IsKeyboardFocusWithin;
        buttons.Children.Clear();
        foreach (var action in actions) buttons.Children.Add(action);
        if (held && !Accessibility.Holds(this)) FocusInside();
    }

    /// <summary>The same from commands. The last one gets the look of the main button, or the red one when it removes something.</summary>
    public void SetCommands(params Command[] commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        SetButtons([.. commands.Select((command, i) => command.Button(i < commands.Length - 1 ? Look.Usual : command.IsDanger ? Look.Danger : Look.Main))]);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Accessibility.Turn(e, scroll) || !Inputs.IsEnter(e) || buttons.Children.Count == 0 || SplitButton.Lead(buttons.Children[^1]) is not { IsEnabled: true, IsVisible: true } main) return;
        if (main is BusyButton { IsDeliberate: true } || main.Style == TryFindResource("Danger")) return;
        e.Handled = true;
        // What the field does when it is left, such as a check, comes first. The keyboard stays in it.
        (e.OriginalSource as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (UIElementAutomationPeer.CreatePeerForElement(main)?.GetPattern(PatternInterface.Invoke) is IInvokeProvider press) press.Invoke();
    }

    internal event EventHandler? LeaveRequested, WidthChanged;

    /// <summary>The element that had the keyboard before, and the lists around it.</summary>
    internal List<UIElement> CameFrom { get; } = [];

    internal bool Covers
    {
        get => covers;
        set
        {
            covers = value;
            Draw();
        }
    }

    internal bool MayClose()
    {
        var question = new CancelEventArgs();
        Closing?.Invoke(this, question);
        return !question.Cancel;
    }

    /// <summary>Somebody sees it, now or on the way back: from another page, or from the panel that was opened from this one.</summary>
    internal bool IsOpen { get; private set; }

    internal void Came() => IsOpen = true;

    internal void Left()
    {
        IsOpen = false;
        CameFrom.Clear();
        Closed?.Invoke(this, EventArgs.Empty);
        // A form does this too, to say that the secret has to be entered again. But it learns its panel only when it shows, and a lock can come before that. A field can also stand without a form.
        foreach (var secret in Inputs.Secrets(this)) secret.Forget();
    }

    /// <summary>
    /// The field where the person stopped, otherwise the first one, otherwise the panel itself, which a screen reader then names.
    /// Never a button: the key that led here would press it when it is held or pressed twice.
    /// </summary>
    internal void FocusInside()
    {
        UpdateLayout();
        // The person comes back to the field that they left, wherever it is. A first field further down waits for Tab: going there would hide the words above it.
        if (field is { IsVisible: true } && scroll.IsAncestorOf(field) && field.Focus()) return;
        Accessibility.Enter(middle, this);
    }

    /// <summary>The panel comes again with something new in the same content, so it begins at its top.</summary>
    private protected void Begin()
    {
        field = null;
        scroll.ScrollToTop();
    }

    private void Draw()
    {
        bool back = covers || previous is not null;
        double inset = covers ? Sheet.GetEdge(this) : 20;
        // Beside the list it stands on the ground, as the tabs do. Over the list it is the sheet itself.
        Sheet.Lay(this, covers);
        if (!covers)
        {
            BorderThickness = new Thickness(1, 0, 0, 0);
            SetResourceReference(BorderBrushProperty, "quiet-line");
        }
        sign.Glyph = back ? "arrowLeft" : "close";
        AutomationProperties.SetName(leave, back ? BackText : CloseText);
        leave.ToolTip = back ? BackText : CloseText;
        DockPanel.SetDock(leave, back ? Dock.Left : Dock.Right);
        leave.Margin = back ? new Thickness(-10, 0, 8, 0) : new Thickness(menu is null ? 8 : 0, 0, -10, 0);
        if (menu is not null) menu.Margin = new Thickness(8, 0, back ? -10 : 0, 0);
        top.Margin = new Thickness(inset, 10, inset, 10);
        // Inside the part that scrolls, which would cut off the ring around a field at its edge. A whole page keeps that distance itself, and its scroll bar stands in it.
        bool page = body is IHasNotices;
        middle.Margin = page ? default : new Thickness(inset, 4, inset, 20);
        middle.SetValue(Sheet.EdgeProperty, page ? inset : 0);
        middle.ColumnDefinitions[0].MaxWidth = contentWidth + (page ? 2 * inset : 0);
        footer.Padding = new Thickness(inset, 11, inset, 12);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Sheet.EdgeProperty && covers) Draw();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>
/// A list with a <see cref="SidePanel"/> at its right. In a narrow window the panel covers the list and has an arrow back.
/// Escape leaves the panel, and the keyboard returns to where it was. The person can drag the edge between both, or double-click it for the usual width.
/// </summary>
public sealed class PanelLayout : Grid
{
    private readonly Border main = new(), side = new();
    private readonly ColumnDefinition place = new() { Width = new GridLength(0) };
    private readonly Thumb edge = new() { Width = 8, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4, 0, 0, 0), Cursor = Cursors.SizeWE, Focusable = false, OverridesDefaultStyle = true, Visibility = Visibility.Collapsed };
    private const double UsualWidth = 400, LeastWidth = 340, LeastList = 480;
    private double panelWidth = UsualWidth, narrowBelow = 900;
    private long covered;

    /// <param name="content">The list with its tools, or any other content.</param>
    public PanelLayout(UIElement content)
    {
        ArgumentNullException.ThrowIfNull(content);
        main.Child = content;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(place);
        Children.Add(main);
        Children.Add(side);
        SetColumn(side, 1);
        // Nothing to see: the line of the panel is there already, and the pointer changes above it.
        // A template that is in use cannot change, so its tree is complete before the edge gets it.
        var unseen = new FrameworkElementFactory(typeof(Border));
        unseen.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        edge.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = unseen };
        AutomationProperties.SetName(edge, Lang.Say("panel.width"));
        SetColumn(edge, 1);
        Children.Add(edge);
        edge.DragDelta += (_, e) => PanelWidth = Room(panelWidth) - e.HorizontalChange;
        edge.MouseDoubleClick += (_, _) => PanelWidth = UsualWidth;
        SizeChanged += (_, _) => Fit();
        // The second press of a double click on a row is not meant for the panel that now covers the row.
        side.PreviewMouseLeftButtonDown += (_, e) => e.Handled = e.ClickCount > 1 && Environment.TickCount64 - covered < 1000;
    }

    /// <summary>The panel that is open, or null.</summary>
    public SidePanel? Panel => side.Child as SidePanel;

    /// <summary>The width of a panel beside the list, 400 at first. The person can change it.</summary>
    public double PanelWidth { get => panelWidth; set { panelWidth = Math.Max(LeastWidth, value); Fit(); } }

    /// <summary>The list keeps enough room, whatever width the panel should have.</summary>
    private double Room(double wanted) => Math.Max(LeastWidth, Math.Min(wanted, ActualWidth - LeastList));

    /// <summary>Below this width the panel covers the list.</summary>
    public double NarrowBelow { get => narrowBelow; set { narrowBelow = value; Fit(); } }

    public bool IsNarrow { get; private set; }
    public event EventHandler? IsNarrowChanged;

    /// <summary>
    /// Open a panel and move the keyboard to its first field, or to the one where the person stopped before.
    /// A panel without fields takes the keyboard itself. False when a panel refused to close.
    /// </summary>
    public bool Open(SidePanel panel) => Put(panel, true);

    /// <summary>
    /// Show details of a chosen row. Beside the list the keyboard stays in the list.
    /// The arrow keys only go on in a panel that is open already. They open none and take the place of none.
    /// The answer is then false, as when a panel refused to close.
    /// </summary>
    public bool Show(SidePanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!(Panel != panel && InputManager.Current.MostRecentInputDevice is KeyboardDevice) && Put(panel, Covering(panel))) return true;
        Stayed?.Invoke(panel);
        return false;
    }

    /// <summary>The panel of a chosen row did not open. A step of a test listens to it, because the answer of <see cref="Show"/> goes only to the application.</summary>
    internal static event Action<SidePanel>? Stayed;

    /// <summary>
    /// Close the open panel, or go back to the one it came from. This does not ask <see cref="SidePanel.Closing"/>:
    /// use it when the task is done.
    /// </summary>
    public void Close()
    {
        if (Panel is not { } panel) return;
        bool held = panel.Covers || panel.IsKeyboardFocusWithin;
        UIElement[] from = [.. panel.CameFrom];
        if (panel.Previous is { } previous) Place(previous);
        else Remove(panel);
        if (held) Return(from);
        panel.Left();
    }

    /// <summary>Close every panel, also the ones that this one leads back to. False when one refused and stays open.</summary>
    public bool CloseAll()
    {
        while (Panel is { } panel)
        {
            if (!panel.MayClose()) return false;
            Close();
        }
        return true;
    }

    /// <summary>Close the open panel and the ones that it leads back to, without asking them. What opens another one meanwhile keeps it.</summary>
    internal void EndAll()
    {
        foreach (var panel in Chain(Panel).ToArray())
            if (Panel == panel) Close();
    }

    /// <summary>The same for a panel that was taken away and shows nowhere.</summary>
    internal static void End(SidePanel? panel)
    {
        foreach (var each in Chain(panel).ToArray()) each.Left();
    }

    /// <summary>A panel that shows on no page now should show elsewhere. What was opened from it there closes. False when it is not among them.</summary>
    internal static bool LetGo(SidePanel? top, SidePanel wanted)
    {
        if (!Chain(top).Contains(wanted)) return false;
        foreach (var panel in Chain(top).TakeWhile(panel => panel != wanted).ToArray()) panel.Left();
        return true;
    }

    /// <summary>Take the panel away without closing it, for example while another page shows. <see cref="PutBack"/> brings it back as it was.</summary>
    internal SidePanel? TakeAway()
    {
        var panel = Panel;
        if (panel is not null) Remove(panel);
        return panel;
    }

    internal void PutBack(SidePanel? panel)
    {
        if (panel is not null) Place(panel);
    }

    private bool Put(SidePanel next, bool focus)
    {
        ArgumentNullException.ThrowIfNull(next);
        var open = Panel;
        if (open != next)
        {
            // Everything that would go away is asked, also a form below the panel that was opened from it.
            var left = Chain(open).Except(Chain(next)).ToArray();
            int refused = Array.FindIndex(left, panel => !panel.MayClose());
            if (refused >= 0)
            {
                // The form that wants to stay comes forward, so the person sees why nothing else opened.
                for (int i = 0; i < refused; i++) Close();
                return false;
            }
            Remember(next, open);
            bool held = open is { IsKeyboardFocusWithin: true };
            if (held) focus = true;
            Place(next);
            Motion.Slide(next);
            if (focus) next.FocusInside();
            foreach (var panel in left) panel.Left();
        }
        else
        {
            if (main.IsKeyboardFocusWithin) Remember(next, null);
            if (focus && !next.IsKeyboardFocusWithin) next.FocusInside();
        }
        Fit();
        return true;
    }

    /// <summary>A panel and the ones that it leads back to.</summary>
    internal static IEnumerable<SidePanel> Chain(SidePanel? panel)
    {
        for (; panel is not null; panel = panel.Previous) yield return panel;
    }

    private void Remember(SidePanel next, SidePanel? open)
    {
        // A panel that takes the place of another one leads back to where that one came from.
        if (open is { IsKeyboardFocusWithin: true } && next.Previous != open)
        {
            UIElement[] same = [.. open.CameFrom];
            next.CameFrom.Clear();
            next.CameFrom.AddRange(same);
            return;
        }
        if (Accessibility.Focused() is not { } focused || focused is Window) return;
        next.CameFrom.Clear();
        next.CameFrom.Add(focused);
        // A list can make its rows again. Then the list itself knows the row to go to.
        for (DependencyObject? parent = focused; parent is not null and not Window; parent = VisualTreeHelper.GetParent(parent))
            if (parent is ItemsControl list && list != focused) next.CameFrom.Add(list);
    }

    private void Place(SidePanel next)
    {
        if (Panel is { } open)
        {
            open.LeaveRequested -= Leave;
            open.WidthChanged -= Refit;
        }
        if (next.Parent is Border { Child: not null } other && other != side) other.Child = null;
        next.LeaveRequested += Leave;
        next.WidthChanged += Refit;
        next.Covers = Covering(next);
        side.Child = next;
        next.Came();
        Fit();
    }

    private void Remove(SidePanel panel)
    {
        panel.LeaveRequested -= Leave;
        panel.WidthChanged -= Refit;
        side.Child = null;
        Fit();
    }

    private void Return(IEnumerable<UIElement> from)
    {
        UpdateLayout();
        // A tab comes forward when it gets the keyboard. One that the person left meanwhile stays behind.
        foreach (var element in from.Where(element => element is not (TabControl or TabItem { IsSelected: false } or SidePanel)))
            if (element is ListBody list ? list.FocusCurrent() : element.IsVisible && (element.Focus() && element.IsKeyboardFocusWithin || Accessibility.FocusFirst(element))) return;
        if (Panel is { } panel) panel.FocusInside();
        else if (List(main)?.FocusCurrent() != true) Accessibility.FocusFirst(main);
    }

    /// <summary>The first list that the person can see.</summary>
    private static ListBody? List(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false }) continue;
            if ((child as ListBody ?? List(child)) is { } found) return found;
        }
        return null;
    }

    private void Leave(object? sender, EventArgs e) => Leave();

    /// <summary>The person leaves the panel, which may refuse.</summary>
    internal void Leave()
    {
        if (Panel?.MayClose() == true) Close();
    }

    private void Refit(object? sender, EventArgs e) => Fit();

    private bool Covering(SidePanel panel) => IsNarrow || panel.IsWide;

    private void Fit()
    {
        bool narrow = ActualWidth > 0 && ActualWidth < narrowBelow, changed = narrow != IsNarrow;
        IsNarrow = narrow;
        Theme.SetIsBehind(main, Panel is not null);
        if (Panel is { } panel)
        {
            bool covers = Covering(panel);
            if (covers && main.Visibility == Visibility.Visible)
            {
                covered = Environment.TickCount64;
                if (main.IsKeyboardFocusWithin)
                {
                    Remember(panel, null);
                    panel.FocusInside();
                }
            }
            if (panel.Covers != covers) panel.Covers = covers;
            // Hidden and not gone, so the list keeps its rows and its place.
            main.Visibility = covers ? Visibility.Hidden : Visibility.Visible;
            SetColumn(side, covers ? 0 : 1);
            // The line of the sheet stays visible beside the panel.
            side.Margin = new Thickness(covers ? 0 : 1, 0, 0, 0);
            SetColumnSpan(side, covers ? 2 : 1);
            place.Width = new GridLength(covers ? 0 : Room(panelWidth) + 1);
            edge.Visibility = covers ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            main.Visibility = Visibility.Visible;
            place.Width = new GridLength(0);
            edge.Visibility = Visibility.Collapsed;
        }
        if (changed) IsNarrowChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // An open menu or a drop-down takes Escape first.
        if (e.Handled || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None || Panel is null) return;
        e.Handled = true;
        Leave();
    }
}
