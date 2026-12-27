using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// The tabs of a window in one row. Those without room go into a menu at its end, and the open one always shows.
/// The arrow keys reach all of them. Controls.xaml uses it in the style PageTabs.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class TabRow : Panel
{
    private readonly List<TabItem> shown = [], behind = [];
    private MenuButton? more;
    private TabControl? owner;

    public TabRow()
    {
        ClipToBounds = true;
        Loaded += (_, _) =>
        {
            if (owner is not null || TemplatedParent is not TabControl tabs || tabs.Template.FindName("More", tabs) is not Decorator place) return;
            owner = tabs;
            tabs.SelectionChanged += (_, e) => { if (e.OriginalSource == tabs) InvalidateMeasure(); };
            string words = Lang.Say("window.morePages");
            place.Child = more = new MenuButton(words, () => behind.Select(Item)) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
            ContextHelp.Set(more, words);
            InvalidateMeasure();
        };
    }

    private static Control Item(TabItem tab)
    {
        string name = tab.Header as string ?? AutomationProperties.GetName(tab), count = Theme.GetCount(tab);
        return MenuButton.Item("", count.Length > 0 ? $"{name} ({count})" : name, () =>
        {
            tab.IsSelected = true;
            tab.Focus();
        });
    }

    protected override Size MeasureOverride(Size available)
    {
        shown.Clear();
        behind.Clear();
        var tabs = InternalChildren.OfType<TabItem>().ToArray();
        foreach (var tab in tabs) tab.Measure(new Size(double.PositiveInfinity, available.Height));
        tabs = [.. tabs.Where(tab => tab.Visibility != Visibility.Collapsed)];
        double all = tabs.Sum(tab => tab.DesiredSize.Width), high = tabs.Length == 0 ? 0 : tabs.Max(tab => tab.DesiredSize.Height);
        if (more is null || all <= available.Width) shown.AddRange(tabs);
        else
        {
            const double button = 44;
            double room = available.Width - button, used = 0;
            var open = Array.Find(tabs, tab => tab.IsSelected);
            foreach (var tab in tabs)
            {
                double width = tab.DesiredSize.Width, kept = open is null || tab == open || shown.Contains(open) ? 0 : open.DesiredSize.Width;
                if (tab == open || behind.Count == 0 && used + width + kept <= room)
                {
                    shown.Add(tab);
                    used += width;
                }
                else behind.Add(tab);
            }
        }
        if (more is not null) more.Visibility = behind.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return new Size(Math.Min(available.Width, all), high);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double left = 0;
        foreach (var tab in shown)
        {
            tab.Arrange(new Rect(left, 0, tab.DesiredSize.Width, size.Height));
            left += tab.DesiredSize.Width;
        }
        // Out of sight, but still there for the arrow keys, which open them.
        foreach (var tab in behind) tab.Arrange(new Rect(-10000, 0, tab.DesiredSize.Width, size.Height));
        foreach (var tab in shown) AutomationProperties.SetIsOffscreenBehavior(tab, IsOffscreenBehavior.Default);
        foreach (var tab in behind) AutomationProperties.SetIsOffscreenBehavior(tab, IsOffscreenBehavior.Offscreen);
        if (more is not null && behind.Count > 0 && more.Margin.Left != left + 4) more.Margin = new Thickness(left + 4, 0, 0, 0);
        return size;
    }
}

/// <summary>The pages of a window. An application with one page shows no tab for it, and for WPF everything on that page is then out of sight too.</summary>
internal sealed class PageTabs : TabControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(PageTabs tabs) : TabControlAutomationPeer(tabs)
    {
        protected override string GetClassNameCore() => nameof(TabControl);
        protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new PagePeer(item, this);
    }

    /// <summary>
    /// The page lies below its tab for a screen reader. Whoever asks what is under the finger or the pointer gets no answer from an entry that is out of sight,
    /// and the open page is in sight whether its tab shows or not.
    /// </summary>
    private sealed class PagePeer(object page, TabControlAutomationPeer pages) : TabItemAutomationPeer(page, pages)
    {
        protected override bool IsOffscreenCore() => Item is not TabItem { IsSelected: true } && base.IsOffscreenCore();
    }
}
