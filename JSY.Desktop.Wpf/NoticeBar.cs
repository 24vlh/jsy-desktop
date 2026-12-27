using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>A page that shows its messages in a place of its own, such as <see cref="ListPage"/> below its tools. <see cref="AppPage.Notices"/> finds them there. Your own kind of page can do the same.</summary>
public interface IHasNotices
{
    NoticeBar Notices { get; }
}

/// <summary>
/// The messages above the content of a page, the most important first. Two show at a time and a button shows the others.
/// <see cref="Tell"/> says a result: the next one takes its place, so results do not pile up. Without a message the bar takes no room.
/// </summary>
public sealed class NoticeBar : StackPanel
{
    private const int Most = 2;
    private readonly Button more = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    private readonly Dictionary<string, Notice> told = [];
    private bool all;

    public NoticeBar()
    {
        Fact.SmallLink(more);
        more.Click += (_, _) =>
        {
            all = !all;
            Order();
        };
        Children.Add(more);
        Order();
    }

    private IEnumerable<Notice> Notices => Children.OfType<Slot>().Select(place => (Notice)place.Child);

    /// <summary>Add a notice that stays the same object, for example one that says that a drive is missing. Hide it with its Visibility.</summary>
    public void Add(Notice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (Notices.Contains(notice)) return;
        notice.Moved += Order;
        Children.Insert(Children.Count - 1, new Slot(0, 0, 0, 8) { Child = notice });
        Order();
        Accessibility.Announce(notice);
    }

    public void Remove(Notice notice)
    {
        if (Children.OfType<Slot>().FirstOrDefault(place => place.Child == notice) is not { } old) return;
        bool held = old.IsKeyboardFocusWithin;
        if (held) Accessibility.FocusPast(old);
        notice.Moved -= Order;
        old.Child = null;
        Children.Remove(old);
        Order();
    }

    /// <summary>
    /// Say a result. With a button it stays 20 seconds, otherwise 8. What went wrong or is uncertain stays until the person dismisses it.
    /// </summary>
    /// <param name="action">For example a command that undoes it or tries again. It ends the message.</param>
    /// <param name="subject">A message about the same subject takes the place of the one before.</param>
    public Notice Tell(Outcome outcome, string message, Command? action = null, string title = "", string details = "", string subject = "")
    {
        if (!told.TryGetValue(subject, out var notice))
        {
            told[subject] = notice = new Notice { CanDismiss = true, Visibility = Visibility.Collapsed };
            Add(notice);
        }
        (notice.Lasts, notice.Outcome, notice.Title, notice.Message, notice.Details) = (null, outcome, title, message, details);
        notice.Action = null;
        if (action is not null)
        {
            var button = action.Button();
            string words = message;
            // The answer can be a new message in the same place. That one stays.
            button.Click += (_, _) => Dispatcher.BeginInvoke(() => { if (notice.Message == words && !action.IsBusy) notice.Visibility = Visibility.Collapsed; });
            notice.Action = button;
        }
        if (outcome is Outcome.Verified or Outcome.Information or Outcome.Cancelled) notice.Lasts = TimeSpan.FromSeconds(action is null ? 8 : 20);
        if (notice.Visibility != Visibility.Visible) Motion.Fade(notice);
        notice.Visibility = Visibility.Visible;
        Accessibility.Announce(notice, news: true);
        // Where the whole page scrolls, the messages scroll too. A result comes into view, and what the application shows after it, such as the wrong field, has the last word.
        Accessibility.Show(notice);
        return notice;
    }

    /// <summary>Take back what <see cref="Tell"/> said about a subject, for example when the person tries again.</summary>
    public void Clear(string subject = "")
    {
        if (told.TryGetValue(subject, out var notice)) notice.Visibility = Visibility.Collapsed;
    }

    private void Order()
    {
        var places = Children.OfType<Slot>().ToArray();
        // One with the keyboard keeps its place until the keyboard has left it.
        if (!places.Any(place => place.IsKeyboardFocusWithin))
        {
            var wanted = places.OrderBy(place => ((Notice)place.Child).Weight).ToArray();
            for (int i = 0; i < wanted.Length; i++)
                if (Children[i] != wanted[i])
                {
                    Children.Remove(wanted[i]);
                    Children.Insert(i, wanted[i]);
                }
            places = wanted;
        }
        int shown = 0;
        foreach (var place in places)
            if (place.Child.Visibility == Visibility.Visible) place.Visibility = ++shown <= Most || all ? Visibility.Visible : Visibility.Collapsed;
        int hidden = shown - Most;
        if (hidden <= 0) all = false;
        more.Content = all ? Lang.Say("notice.fewer") : Lang.Count("notice.more", Math.Max(1, hidden));
        more.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
