using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Calendar = System.Windows.Controls.Calendar;

namespace Jsy.Desktop;

/// <summary>
/// A date that is typed or picked. It takes "24.12.2026", "24/12", "24 dec" and "241226", and keeps what it cannot read, so nothing has to be typed again.
/// F4 opens the calendar, the arrow keys go one day further and the Page keys one month. Links below it offer usual dates, such as "1 year".
/// </summary>
public sealed class DateField : Field
{
    private readonly TextBox box;
    private readonly DropPopup popup = new();
    private readonly Cluster offers = new() { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private Calendar? calendar;
    private DateTime? value;

    /// <param name="label">The visible name, for example "_Valid until". An underscore marks the letter that reaches it with Alt.</param>
    /// <param name="help">Without it the line below the field says the day of the week and how far away the date is.</param>
    public DateField(string label, string help = "") : this(label, help, new TextBox(), new Grid()) { }

    private DateField(string label, string help, TextBox box, Grid place) : base(label, box, help, place)
    {
        this.box = box;
        // The button stands in the field, in the same place as in every date field of Windows.
        box.Padding = new Thickness(9, 5, 42, 5);
        var open = new Opener(popup, Leave) { Tag = "calendar", IsTabStop = false, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(1), ToolTip = $"{Lang.Say("date.open")} (F4)" };
        open.SetResourceReference(StyleProperty, "JsySymbolButton");
        AutomationProperties.SetName(open, $"{Lang.Say("date.open")}, {Label}");
        open.Click += (_, _) => Open();
        popup.PlacementTarget = box;
        popup.Closed += (_, _) =>
        {
            if (calendar is { IsKeyboardFocusWithin: true }) box.Focus();
        };
        foreach (var part in (UIElement[])[box, open, popup]) place.Children.Add(part);
        Children.Insert(2, offers);
        box.PreviewKeyDown += Pressed;
    }

    /// <summary>The first and the last day that are possible.</summary>
    public DateTime? Least { get; set; }
    public DateTime? Most { get; set; }

    /// <summary>It can stay empty.</summary>
    public bool IsOptional { get; set; }

    /// <summary>The day from which the offered dates count, for example the beginning of a certificate. Without it that is today.</summary>
    public DateTime? Start { get; set; }

    /// <summary>The day. Null while the field is empty or holds something that is not possible.</summary>
    public DateTime? Value
    {
        get => value;
        set => box.Text = value is { } day ? Lang.Date(day) : "";
    }

    public event Action? ValueChanged;

    /// <summary>Offer a date with one press.</summary>
    /// <param name="words">For example "End of the year".</param>
    /// <param name="from">The date, seen from <see cref="Start"/>.</param>
    public void Offer(string words, Func<DateTime, DateTime> from)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        ArgumentNullException.ThrowIfNull(from);
        var button = new Button { Content = words };
        Fact.SmallLink(button);
        AutomationProperties.SetName(button, $"{Label}: {words}");
        button.Click += (_, _) => Value = from(Start ?? DateTime.Today);
        offers.Children.Add(button);
        offers.Visibility = Visibility.Visible;
    }

    public void OfferDays(params int[] days) => Offer(days, "time.days", (day, count) => day.AddDays(count));
    public void OfferMonths(params int[] months) => Offer(months, "date.months", (day, count) => day.AddMonths(count));
    public void OfferYears(params int[] years) => Offer(years, "time.years", (day, count) => day.AddYears(count));

    private void Offer(int[] counts, string key, Func<DateTime, int, DateTime> add)
    {
        ArgumentNullException.ThrowIfNull(counts);
        foreach (int count in counts) Offer(Lang.Count(key, count), day => add(day, count));
    }

    private DateTime? Typing => Read(box.Text, Lang.Culture, DateTime.Today, Least);

    private bool IsPossible(DateTime day) => !(day < Least?.Date || day > Most?.Date);

    private protected override bool ChecksItself => true;

    private protected override string? Own(bool typing)
    {
        if (string.IsNullOrWhiteSpace(box.Text)) return typing || IsOptional ? null : Lang.Say("date.empty");
        if (Typing is not { } day) return Lang.Say("date.wrong", Lang.Date(DateTime.Today));
        if (IsPossible(day)) return null;
        return Least is { } least && Most is { } most ? Lang.Say("date.between", Lang.Date(least), Lang.Date(most)) : day < Least?.Date ? Lang.Say("date.least", Lang.Date(Least.Value)) : Lang.Say("date.most", Lang.Date(Most!.Value));
    }

    private protected override void Settle()
    {
        if (value is { } day && box.Text != Lang.Date(day)) box.Text = Lang.Date(day);
    }

    private protected override void Typed()
    {
        var next = Typing is { } day && IsPossible(day) ? day : (DateTime?)null;
        Hint = Help.Length == 0 && next is { } known ? Tell(known) : "";
        if (next == value) return;
        value = next;
        ValueChanged?.Invoke();
    }

    /// <summary>"Friday, in 12 days".</summary>
    private static string Tell(DateTime day)
    {
        int days = (day - DateTime.Today).Days;
        string name = Lang.Culture.DateTimeFormat.GetDayName(day.DayOfWeek);
        name = char.ToUpper(name[0], Lang.Culture) + name[1..];
        return $"{name}, " + (days == 0 ? Lang.Say("date.today") : Lang.Say(days > 0 ? "time.in" : "time.ago", Lang.Duration(TimeSpan.FromDays(days))));
    }

    private void Pressed(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool alt = Keyboard.Modifiers == ModifierKeys.Alt;
        if (!box.IsEnabled || Keyboard.Modifiers != ModifierKeys.None && !(alt && key == Key.Down)) return;
        if (key == Key.F4 || alt)
        {
            e.Handled = true;
            Open();
            return;
        }
        if (key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown)) return;
        e.Handled = true;
        var day = Typing ?? DateTime.Today;
        if (Typing is not null) day = key switch { Key.Up => day.AddDays(1), Key.Down => day.AddDays(-1), Key.PageUp => day.AddMonths(1), _ => day.AddMonths(-1) };
        Put(day < Least?.Date ? Least.Value.Date : day > Most?.Date ? Most.Value.Date : day);
    }

    private void Put(DateTime day)
    {
        Value = day;
        box.CaretIndex = box.Text.Length;
    }

    private void Open()
    {
        if (popup.IsOpen) return;
        // A new one each time: it opens at the month of the date and knows the present limits.
        calendar = new Calendar { Language = XmlLanguage.GetLanguage(Lang.Culture.IetfLanguageTag), FirstDayOfWeek = Lang.Culture.DateTimeFormat.FirstDayOfWeek, SelectedDate = value };
        calendar.DisplayDate = value ?? (Least > DateTime.Today ? Least.Value : Most < DateTime.Today ? Most.Value : DateTime.Today);
        (calendar.DisplayDateStart, calendar.DisplayDateEnd) = (Least, Most);
        calendar.SetResourceReference(StyleProperty, "JsyDropCalendar");
        AutomationProperties.SetName(calendar, Label);
        calendar.PreviewKeyDown += Chosen;
        // The calendar keeps the pointer after a press, so the place decides and not the element that hears it.
        calendar.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            for (var part = calendar?.InputHitTest(e.GetPosition(calendar)) as DependencyObject; part is not null; part = VisualTreeHelper.GetParent(part))
                if (part is CalendarDayButton { IsEnabled: true, IsBlackedOut: false })
                {
                    Take();
                    return;
                }
        }), true);
        popup.Child = calendar;
        popup.IsOpen = true;
        Dispatcher.BeginInvoke(() => calendar?.Focus(), DispatcherPriority.Input);
    }

    private void Chosen(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool days = calendar is { DisplayMode: CalendarMode.Month };
        // Up in the months and years, Enter goes back to the days. The calendar does that itself.
        if (days && key is Key.Enter or Key.Space && e.OriginalSource is CalendarDayButton) Take();
        else if (key is Key.Escape or Key.F4 || key == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt) Leave();
        else return;
        e.Handled = true;
    }

    private void Take()
    {
        var day = calendar?.SelectedDate;
        Leave();
        if (day is { } chosen) Put(chosen);
    }

    private void Leave()
    {
        if (Mouse.Captured is DependencyObject held && calendar?.IsAncestorOf(held) == true) Mouse.Capture(null);
        box.Focus();
        popup.Close();
        popup.Child = calendar = null;
    }

    private sealed class Opener(DropPopup popup, Action close) : Button
    {
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (popup.EndsWith(e))
            {
                if (popup.IsOpen) close();
                e.Handled = true;
            }
            else base.OnMouseLeftButtonDown(e);
        }
    }

    /// <summary>Read a date as people write it. Without a year it is this year, or the next one when the day is before the first possible one.</summary>
    internal static DateTime? Read(string text, CultureInfo culture, DateTime today, DateTime? least)
    {
        var parts = new List<string>();
        for (int i = 0; i < text.Length;)
        {
            int end = i;
            if (char.IsAsciiDigit(text[i])) while (end < text.Length && char.IsAsciiDigit(text[end])) end++;
            else if (char.IsLetter(text[i])) while (end < text.Length && char.IsLetter(text[end])) end++;
            else
            {
                if (!char.IsWhiteSpace(text[i]) && text[i] is not ('.' or '/' or '-' or ',')) return null;
                i++;
                continue;
            }
            parts.Add(text[i..end]);
            i = end;
        }
        // The day of the week in front says nothing new.
        if (parts.Count == 4 && char.IsLetter(parts[0][0])) parts.RemoveAt(0);
        // "24122026" and "241226"
        if (parts is [{ Length: 4 or 6 or 8 } one] && char.IsAsciiDigit(one[0])) parts = one.Length == 4 ? [one[..2], one[2..]] : [one[..2], one[2..4], one[4..]];
        if (parts.Count is < 2 or > 3) return null;
        string pattern = culture.DateTimeFormat.ShortDatePattern;
        bool yearFirst = parts[0].Length == 4 && char.IsAsciiDigit(parts[0][0]);
        bool monthFirst = char.IsLetter(parts[0][0]) || !char.IsLetter(parts[1][0]) && pattern.IndexOf('M') < pattern.IndexOf('d') && pattern.IndexOf('M') >= 0;
        if (yearFirst && parts.Count == 2) return null;
        var (first, second) = yearFirst ? (parts[2], parts[1]) : monthFirst ? (parts[1], parts[0]) : (parts[0], parts[1]);
        int month = char.IsLetter(second[0]) ? Month(second, culture) : Number(second), day = Number(first), year = today.Year;
        if (parts.Count == 3)
        {
            string written = yearFirst ? parts[0] : parts[2];
            if (written.Length is not (2 or 4) || (year = Number(written)) < 0) return null;
            if (written.Length == 2) year = culture.Calendar.ToFourDigitYear(year);
        }
        if (Make(year, month, day) is not { } found) return null;
        return parts.Count == 2 && found < least?.Date ? Make(year + 1, month, day) : found;
    }

    private static int Number(string text) => text.Length <= 4 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;

    private static DateTime? Make(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    /// <summary>The month with this name or beginning of a name, in the present language or in English. 0 when there is none.</summary>
    private static int Month(string text, CultureInfo culture)
    {
        if (text.Length < 3) return 0;
        foreach (var names in (CultureInfo[])[culture, CultureInfo.InvariantCulture])
            for (int month = 1; month <= 12; month++)
                if (culture.CompareInfo.IsPrefix(names.DateTimeFormat.GetMonthName(month), text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) ||
                    culture.CompareInfo.Compare(names.DateTimeFormat.GetAbbreviatedMonthName(month).TrimEnd('.'), text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0) return month;
        return 0;
    }
}
