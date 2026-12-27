using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// Which parts of a page, a panel or a form show now. Every part is made once and says when it shows. One call asks all of them again, so none is forgotten when something changes,
/// and a part that comes back still has what the person typed.
/// <code>
/// var shown = new Shown();
/// panel.Body = new Stack(kind, shown.When(new Field("_Address", address), () =&gt; kind.Value == Kind.Remote));
/// shown.Follows(kind);
/// </code>
/// Several parts whose conditions exclude each other stand in the same place of a <see cref="Stack"/>, because one that does not show takes no room. Use it from the thread of the window.
/// </summary>
public sealed class Shown
{
    private readonly List<Part> parts = [];
    private bool isAsking, again, isAsked;

    /// <summary>Show a part only when this is so. It is asked at once, so what the condition reads has to be there already.</summary>
    /// <returns>The part, to put it into its page.</returns>
    public T When<T>(T part, Func<bool> condition) where T : FrameworkElement
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(condition);
        parts.Add(new Seen(part, condition));
        Refresh();
        return part;
    }

    /// <summary>
    /// One place whose content depends on a value, for example the page of the device that was found. The content is made anew only when the value is another one, so nothing jumps or loses what was typed while the rest changes.
    /// </summary>
    /// <param name="which">The value, for example the state or the ID of a record. Records and texts are compared by what they say.</param>
    /// <param name="make">Makes the content for this value. Null leaves the place empty, and then it takes no room.</param>
    public FrameworkElement Place<TKey>(Func<TKey> which, Func<TKey, UIElement?> make)
    {
        ArgumentNullException.ThrowIfNull(which);
        ArgumentNullException.ThrowIfNull(make);
        var place = new Changing<TKey>(which, make);
        parts.Add(place);
        Refresh();
        return place.Slot;
    }

    /// <summary>Ask again when the person changes one of these fields or something inside them. The change is complete by then, with everything that the application does about it.</summary>
    /// <returns>The same object, to go on.</returns>
    public Shown Follows(params UIElement[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        foreach (var field in fields)
            Inputs.Watch(field, () =>
            {
                if (isAsked) return;
                isAsked = true;
                field.Dispatcher.BeginInvoke(() =>
                {
                    isAsked = false;
                    Refresh();
                }, DispatcherPriority.Normal);
            });
        return this;
    }

    /// <summary>
    /// Ask every part again. When a part goes away with the keyboard in it, the keyboard goes to the part that takes its place, otherwise to the next field, and never to a button that a held key would press.
    /// </summary>
    public void Refresh()
    {
        // What a part does while it is made or shown can change something else. That is asked for afterwards, so no part is made inside another one.
        if (isAsking)
        {
            again = true;
            return;
        }
        isAsking = true;
        try
        {
            do
            {
                again = false;
                Part[] now = [.. parts];
                foreach (var part in now) part.Look();
                // What comes is there before anything goes, so the keyboard has somewhere to go.
                foreach (var part in now) part.Come();
                foreach (var part in now) part.Go(now);
            }
            while (again);
        }
        finally { isAsking = false; }
    }

    private abstract class Part
    {
        public abstract FrameworkElement Element { get; }
        public bool IsNew { get; protected set; }
        public abstract void Look();
        public abstract void Come();
        public abstract void Go(IReadOnlyList<Part> all);
    }

    private sealed class Seen(FrameworkElement element, Func<bool> condition) : Part
    {
        private bool shows;
        public override FrameworkElement Element => element;
        public override void Look() => shows = condition();

        public override void Come()
        {
            IsNew = shows && element.Visibility != Visibility.Visible;
            if (shows) element.Visibility = Visibility.Visible;
        }

        public override void Go(IReadOnlyList<Part> all)
        {
            if (shows || element.Visibility == Visibility.Collapsed) return;
            if (element.IsKeyboardFocusWithin) Leave(all);
            element.Visibility = Visibility.Collapsed;
        }

        private void Leave(IReadOnlyList<Part> all)
        {
            var around = VisualTreeHelper.GetParent(element) as FrameworkElement;
            around?.UpdateLayout();
            foreach (var part in all)
                if (part.IsNew && VisualTreeHelper.GetParent(part.Element) == around && Accessibility.FocusField(part.Element)) return;
            Accessibility.FocusPast(element);
            if (around is not null && (!Accessibility.Holds(around) || Accessibility.Holds(element) || !Accessibility.IsField(Accessibility.Focused()!))) Accessibility.Rest(around);
        }
    }

    private sealed class Changing<TKey>(Func<TKey> which, Func<TKey, UIElement?> make) : Part
    {
        // The value of the content that is there, and the one that was found now. An error elsewhere can come between the two.
        private TKey? made, next;
        private bool isMade, isOther;
        public Slot Slot { get; } = new();
        public override FrameworkElement Element => Slot;

        public override void Look()
        {
            next = which();
            isOther = !isMade || !EqualityComparer<TKey>.Default.Equals(made, next);
        }

        public override void Come()
        {
            IsNew = false;
            if (!isOther) return;
            bool held = Slot.IsKeyboardFocusWithin;
            var value = next;
            var content = make(value!);
            Slot.Content = content;
            // Only now. When this value could not be made, the next call tries again.
            (made, isMade) = (value, true);
            IsNew = content is not null;
            if (!held) return;
            if (content is null)
            {
                if (VisualTreeHelper.GetParent(Slot) is FrameworkElement around) Accessibility.Rest(around);
                return;
            }
            Slot.UpdateLayout();
            Accessibility.Enter(Slot, Slot);
        }

        public override void Go(IReadOnlyList<Part> all) { }
    }
}
