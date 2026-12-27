using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>What a list has to say about itself.</summary>
public enum ListState
{
    /// <summary>The records are there.</summary>
    Ready,
    /// <summary>The records are being read. Known ones stay visible below a thin moving line.</summary>
    Loading,
    /// <summary>The records are there and are compared with what is true now. Only a quiet word at the foot says so.</summary>
    Checking,
    /// <summary>There is no record yet. The page offers the first step.</summary>
    Empty,
    /// <summary>The search or the filters let nothing through. The page offers to clear them.</summary>
    NothingFound,
    /// <summary>Reading failed. Known records stay visible below the message.</summary>
    Failed,
    /// <summary>There is no connection. Say what still works.</summary>
    Offline
}

/// <summary>
/// The page around a list: the tools above it, the filters, notices, the list, a line at the foot, and below it what can be done with the ticked records.
/// Every part is optional except the content.
/// All of them begin at the same place, and a <see cref="SearchField"/> in the tools gets a width that fits the page.
/// Only the list scrolls. Where fewer than three rows would show, for example with the largest text, the whole page does,
/// and what can be done with the ticked records comes at its end where it would leave no row beside it.
/// <see cref="Show"/> says that the list is loading, empty, failed or offline.
/// </summary>
public sealed class ListPage : Grid, IHasNotices
{
    private const string Subject = "\0list";
    private readonly Slot tools = new() { Visibility = Visibility.Collapsed, KeepsEdge = true }, filters = new() { Visibility = Visibility.Collapsed, KeepsEdge = true }, notice = new() { KeepsEdge = true }, middle = new();
    private readonly Slot stand = new() { Visibility = Visibility.Collapsed };
    private readonly ProgressBar line = new()
    {
        Height = 3, IsIndeterminate = true, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Focusable = false, Visibility = Visibility.Collapsed
    };
    private readonly DispatcherTimer pause = Clocks.New(TimeSpan.FromMilliseconds(300));
    private readonly TextBlock foot = Words.Small(""), checking = Words.Small("");
    private readonly Slot action = new() { Visibility = Visibility.Collapsed };
    private readonly Border bottom = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 7) };
    private readonly Slot below = new() { KeepsEdge = true, Visibility = Visibility.Collapsed }, over = new() { KeepsEdge = true, IsHitTestVisible = false };
    private readonly Slot ticked = new() { KeepsEdge = true, Visibility = Visibility.Collapsed };
    private readonly PageRows page;
    private UIElement content;
    private bool isAlone;
    private Action? later;

    /// <param name="content">A <see cref="RecordList{T}"/>, an <see cref="EmptyPage"/>, or a <see cref="Stack"/>, which scrolls.</param>
    public ListPage(UIElement content)
    {
        ArgumentNullException.ThrowIfNull(content);
        SearchField.SetRoom(tools, 360);
        notice.Child = Notices;
        (foot.Visibility, checking.Visibility) = (Visibility.Collapsed, Visibility.Collapsed);
        bottom.Child = new Ends(new Beside(foot, checking, 12), action);
        bottom.SetResourceReference(Border.BorderBrushProperty, "border");
        (below.Child, over.Child) = (bottom, line);
        AutomationProperties.SetName(line, Lang.Say("list.loading"));
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        page = new PageRows([tools, filters, notice], [middle, stand, over], below);
        page.LastChanged += InvalidateMeasure;
        page.Turned += Inset;
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SetRow(ticked, 1);
        Children.Add(page.Page);
        Children.Add(ticked);
        // The person looks for something else now, so the list shows what the search finds and no longer only the ticked records.
        tools.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => ShowAll()));
        pause.Tick += (_, _) =>
        {
            pause.Stop();
            later?.Invoke();
        };
        this.content = content;
        Place();
    }

    public UIElement Content
    {
        get => content;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (content == value) return;
            content = value;
            Accessibility.Swap(this, middle, Place);
        }
    }

    /// <summary>
    /// What stands above the list, usually <see cref="Ends"/> with the search and the main button. While an <see cref="EmptyPage"/> with a main button stands in the place of the list,
    /// the one here looks like a usual button.
    /// </summary>
    public UIElement? Tools
    {
        get => tools.Child;
        set
        {
            Accessibility.Swap(this, tools, () => tools.Content = value);
            Inset();
        }
    }

    private readonly HashSet<EmptyPage> leading = [];

    /// <summary>What stands in the place of the list has the main button now, so the tools have none.</summary>
    internal void StepBack(EmptyPage before, bool leads)
    {
        if (leads ? !leading.Add(before) : !leading.Remove(before)) return;
        if (leading.Count > 0) Theme.SetIsBehind(tools, true);
        // A page behind a panel says so to everything in it. A value here would hide that.
        else tools.ClearValue(Theme.IsBehindProperty);
    }

    /// <summary>The filters below the tools.</summary>
    public FilterBar? Filters
    {
        get => filters.Child as FilterBar;
        set
        {
            if (Filters is { } before) before.Changed -= ShowAll;
            if (value is not null) value.Changed += ShowAll;
            Accessibility.Swap(this, filters, () => filters.Content = value);
            Inset();
        }
    }

    /// <summary>
    /// What can be done with the ticked records, from <see cref="RecordList{T}.SelectionBar"/>. It keeps its place at the lower edge of the page and never covers a row.
    /// With the largest text in a low window it can need the whole page. There it stands at the end of what scrolls, after the list.
    /// </summary>
    public SelectionBar? Selection
    {
        get => ticked.Child as SelectionBar;
        set
        {
            if (Selection is { } before) before.Left -= TakeKeyboard;
            if (value is not null) value.Left += TakeKeyboard;
            Accessibility.Swap(this, ticked, () => ticked.Content = value);
        }
    }

    /// <summary>The line of the ticked records went away with the keyboard on it, and the list is not there.</summary>
    private void TakeKeyboard()
    {
        if (!Accessibility.FocusFirst(stand)) Accessibility.Rest(this);
    }

    private void ShowAll() => rows?.ShowOnly(false);

    /// <summary>The messages between the tools and the list. Without one they take no room.</summary>
    public NoticeBar Notices { get; } = new();

    /// <summary>The words at the foot, for example the number of records.</summary>
    public string Foot
    {
        get => foot.Said();
        set
        {
            foot.Text = value ?? "";
            foot.Visibility = foot.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Offer();
        }
    }

    /// <summary>A button at the right of the foot. It gets the look of a link.</summary>
    public Button? FootAction
    {
        get => action.Child as Button;
        set
        {
            if (value is not null) Fact.SmallLink(value);
            Accessibility.Swap(this, action, () => action.Content = value);
            Offer();
        }
    }

    /// <summary>What <see cref="Show"/> said last.</summary>
    public ListState State { get; private set; }

    /// <summary>
    /// Say how the list is. Give the list its records first, because known records decide where a message stands:
    /// they stay visible, and the message goes above them. Without records it takes the place of the list.
    /// </summary>
    /// <param name="words">One or two sentences for the person. Without them there are usual ones.</param>
    /// <param name="retry">The way on: the first step of an empty list, otherwise "Try again".</param>
    /// <param name="details">The exact words of an error, behind "Show details".</param>
    public void Show(ListState state, string words = "", Command? retry = null, string details = "")
    {
        bool rows = HasRows;
        if (state == ListState.Loading && State == state && rows == middle.IsVisible) return;
        bool held = middle.IsKeyboardFocusWithin && middle.IsVisible || stand.IsKeyboardFocusWithin;
        State = state;
        pause.Stop();
        Notices.Clear(Subject);
        line.Visibility = Visibility.Collapsed;
        checking.Text = state != ListState.Checking ? "" : words.Length > 0 ? words : Lang.Say("list.checking");
        checking.Visibility = checking.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Offer();
        bool alone = state is ListState.Empty or ListState.NothingFound || !rows && state is ListState.Loading or ListState.Failed or ListState.Offline;
        var before = stand.Child;
        if (!alone) stand.Content = null;
        else
        {
            var page = StatePage(state, words, retry, details, state == ListState.NothingFound ? ClearButton() : null);
            // Most lists are there at once. Only a longer wait shows that it is one, and until then the message before stays.
            if (state == ListState.Loading) After(() =>
            {
                Accessibility.Swap(this, stand, () => stand.Content = Inside(page));
                Front();
                page.Speak();
            });
            else
            {
                stand.Content = Inside(page);
                if (IsLoaded) page.Speak();
            }
        }
        isAlone = alone;
        Front();
        if (rows && state == ListState.Loading)
            After(() =>
            {
                line.Visibility = Visibility.Visible;
                Accessibility.Announce(line);
            });
        if (rows && state is ListState.Failed or ListState.Offline && !alone)
        {
            string text = words.Length > 0 ? words : Lang.Say(state == ListState.Failed ? "list.failedText" : "list.offlineText");
            Notices.Tell(state == ListState.Failed ? Outcome.Failure : Outcome.Warning, text, retry, Lang.Say(state == ListState.Failed ? "list.failed" : "list.offline"), details, Subject);
        }
        // The keyboard was on something that went away.
        if (!held || alone == (before is not null) && before == stand.Child) return;
        var now = alone ? stand : middle;
        Accessibility.Open(now, () => { if (!Accessibility.Holds(now)) Accessibility.Enter(now, this, orButton: true); });
    }

    /// <summary>The list or what stands in its place. While the person looks only at the ticked records, the list is there also when the search found nothing.</summary>
    private void Front()
    {
        bool list = !isAlone || rows is { IsOnly: true };
        middle.Visibility = list ? Visibility.Visible : Visibility.Hidden;
        stand.Visibility = list || stand.Child is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void After(Action what)
    {
        later = what;
        pause.Start();
    }

    /// <summary>The list has records. Any other content counts as something to see.</summary>
    private bool HasRows => content is Panel panel && panel.Children.OfType<ListBody>().FirstOrDefault() is { } body ? body.Entries.Count > 0 : content is not EmptyPage;

    private Button? ClearButton()
    {
        var search = tools.Child is null ? null : Search(tools.Child);
        bool text = search is { Text.Length: > 0 }, some = Filters is { IsFiltering: true };
        if (!text && !some) return null;
        var button = new Button { Content = Lang.Say(text && some ? "list.clearBoth" : text ? "list.clearSearch" : "list.clearFilters") };
        button.Click += (_, _) =>
        {
            search?.Clear();
            Filters?.Clear();
        };
        return button;
    }

    private static SearchField? Search(DependencyObject part) =>
        part as SearchField ?? Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(part)).Select(i => Search(VisualTreeHelper.GetChild(part, i))).FirstOrDefault(found => found is not null);

    /// <summary>What stands in the place of the list.</summary>
    internal static EmptyPage StatePage(ListState state, string words, Command? action = null, string details = "", Button? clear = null)
    {
        var (glyph, title, usual) = state switch
        {
            ListState.Loading => ("refresh", "list.loading", ""),
            ListState.NothingFound => ("search", "list.nothingFound", clear is null ? "" : "list.nothingFoundText"),
            ListState.Failed => ("warning", "list.failed", "list.failedText"),
            ListState.Offline => ("offline", "list.offline", "list.offlineAlone"),
            _ => (action is { Glyph.Length: > 0 } ? action.Glyph : "add", "list.empty", "")
        };
        Button?[] buttons = [clear, action?.Button(state == ListState.Empty ? Look.Main : Look.Usual)];
        return new EmptyPage(glyph, Lang.Say(title), words.Length > 0 || usual.Length == 0 ? words : Lang.Say(usual), [.. buttons.OfType<Button>()])
        {
            Details = details, IsRunning = state == ListState.Loading
        };
    }

    private void Offer() => below.Visibility = foot.Text.Length > 0 || checking.Text.Length > 0 || action.Child is not null ? Visibility.Visible : Visibility.Collapsed;

    private void Place()
    {
        if (middle.Child is ScrollViewer { Content: Slot before }) before.Child = null;
        middle.Child = null;
        // A list scrolls itself. Around it, all its rows would exist at once.
        middle.Child = content is Stack or Form or EmptyPage ? Inside(content) : content;
        // The scroll bar of a list stands at the edge of the page, as it does on every other page.
        if (rows is not null)
        {
            rows.ItemContainerGenerator.ItemsChanged -= Count;
            rows.OnlyChanged -= Front;
            foreach (var property in (DependencyProperty[])[Theme.IsBarOverProperty, Theme.BarMarginProperty]) rows.ClearValue(property);
        }
        rows = content is Panel panel ? panel.Children.OfType<ListBody>().FirstOrDefault() : null;
        if (rows is not null)
        {
            Theme.SetIsBarOver(rows, true);
            rows.ItemContainerGenerator.ItemsChanged += Count;
            rows.OnlyChanged += Front;
        }
        Count();
        Inset();
    }

    /// <summary>So many rows can all exist without a delay. Such a list never needs a second scroll bar when the whole page scrolls.</summary>
    internal const int Few = 50;

    private void Count(object? sender = null, ItemsChangedEventArgs? e = null) => page.IsList = content is not (Stack or Form or EmptyPage) && rows is not { Items.Count: <= Few };

    /// <summary>How wide a scroll bar is.</summary>
    private const double Bar = 14;

    /// <summary>The list, when it is the content itself.</summary>
    private ListBody? rows;

    private static ScrollViewer Inside(UIElement content) => Scrolling(new Slot(0, 0, 0, 16) { Child = content, KeepsEdge = true });

    private void Inset()
    {
        double top = tools.Child is null && filters.Child is null ? 16 : 0;
        tools.Room = new Thickness(0, 16, 0, 12);
        filters.Room = new Thickness(0, tools.Child is null ? 16 : 0, 0, 12);
        // A list keeps the distance itself. Other content has it inside the part that scrolls, so the scroll bar stands at the edge.
        middle.KeepsEdge = content is not (Stack or Form or EmptyPage);
        foreach (var part in (Slot[])[notice, middle, stand, over]) part.Room = new Thickness(0, top, 0, 0);
        // The bar stands in the free edge. When the whole page scrolls, the bar of the page is there too, and this one stands before it.
        if (rows is not null) Theme.SetBarMargin(rows, new Thickness(0, 0, page.Moves ? Bar - Sheet.GetEdge(this) : -Sheet.GetEdge(this), 0));
    }

    protected override Size MeasureOverride(Size constraint)
    {
        ticked.Room = new Thickness(0, below.Visibility == Visibility.Visible ? 2 : 8, 0, 12);
        ticked.Measure(new Size(constraint.Width, double.PositiveInfinity));
        double line = ticked.DesiredSize.Height;
        bool scrolls = line > 0 && constraint.Height - line < PageRows.Fewest;
        if (scrolls != (page.Last is not null)) PutLine(scrolls);
        (page.Lent, page.View) = scrolls ? (0, constraint.Height) : (line, constraint.Height - line);
        return base.MeasureOverride(constraint);
    }

    /// <summary>The line of the ticked records stands below the page, or it comes last in what scrolls. Its height alone decides, so both can't take turns.</summary>
    private void PutLine(bool scrolls)
    {
        // The keyboard stays on its button. In what scrolls that button can be out of sight now.
        if (scrolls && ticked.IsKeyboardFocusWithin && Keyboard.FocusedElement is FrameworkElement held)
            Dispatcher.BeginInvoke(() => { if (held.IsKeyboardFocused) Accessibility.Show(held); }, DispatcherPriority.Loaded);
        if (scrolls)
        {
            Children.Remove(ticked);
            page.Last = ticked;
        }
        else
        {
            page.Last = null;
            Children.Add(ticked);
        }
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Sheet.EdgeProperty && rows is not null) Inset();
    }

    /// <summary>For content that keeps its own free edge, which has room for the bar.</summary>
    internal static ScrollViewer Scrolling(UIElement content)
    {
        var scroll = new ScrollViewer { Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        Theme.SetIsBarOver(scroll, true);
        return scroll;
    }
}

/// <summary>One task in the middle of the window, for example to open a vault. What does not fit scrolls.</summary>
public sealed class TaskPage : Border
{
    private readonly Slot place = new(24, 16, 24, 28);

    /// <param name="content">Usually a <see cref="Stack"/> with a <see cref="PageTitle"/>, fields and the main button.</param>
    public TaskPage(UIElement content)
    {
        ArgumentNullException.ThrowIfNull(content);
        place.Child = content;
        place.MaxWidth = 480 + 48;
        place.VerticalAlignment = VerticalAlignment.Center;
        Child = ListPage.Scrolling(place);
    }

    public UIElement Content
    {
        get => place.Child;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            bool held = place.IsKeyboardFocusWithin;
            place.Child = value;
            Accessibility.Open(place, held ? () => { if (!Accessibility.Holds(this)) Accessibility.Enter(place, this); } : null);
        }
    }
}

/// <summary>The title of a page beside the icon of the application, with an optional sentence below it. It usually begins a <see cref="TaskPage"/>.</summary>
public sealed class PageTitle : DockPanel
{
    private readonly AppIcon image;
    private readonly TextBlock title = Words.Title(""), lead = Words.Lead("");

    /// <param name="lead">What the page is for. Empty shows none.</param>
    /// <param name="icon">The icon of the application. Without it the icon of the window shows.</param>
    public PageTitle(string title, string lead = "", ImageSource? icon = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        image = new AppIcon(44, icon) { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        this.lead.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
        Children.Add(image);
        Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { this.title, this.lead } });
        (Title, Lead) = (title, lead);
    }

    public string Title { get => title.Said(); set => title.Text = value ?? ""; }

    /// <summary>The muted sentence below the title. Empty shows none.</summary>
    public string Lead
    {
        get => lead.Said();
        set
        {
            lead.Text = value ?? "";
            lead.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public ImageSource? Icon { get => image.Icon; set => image.Icon = value; }
}
