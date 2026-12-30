using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// A number with a unit and limits, for example a size in GB or a port. The arrow keys change it by one step and the Page keys by ten.
/// A comma and a point both work, and a value outside the limits stays as it was typed and says what is possible.
/// </summary>
public sealed class NumberField : Field
{
    private readonly TextBox box;
    private readonly TextBlock unit = Words.Body("", true);
    private readonly Button less, more;
    private readonly string unitWords;
    private readonly bool saysRange;
    private int decimals;
    private decimal? value;

    /// <param name="label">The visible name, for example "_Port". An underscore marks the letter that reaches it with Alt.</param>
    /// <param name="unit">What stands behind the number, for example "GB". For words with a plural set <see cref="UnitFor"/>.</param>
    /// <param name="help">Without it the line below the field says the limits.</param>
    public NumberField(string label, decimal least, decimal most, string unit = "", string help = "") : this(label, least, most, unit, help, new TextBox(), new Line()) { }

    private NumberField(string label, decimal least, decimal most, string unit, string help, TextBox box, Line row) : base(label, box, help, row)
    {
        if (least > most) throw new ArgumentException("The least number is larger than the most.", nameof(least));
        (this.box, Least, Most, unitWords, saysRange) = (box, least, most, unit, help.Length == 0);
        less = Arrow("chevronDown", "number.less", -1);
        more = Arrow("chevronUp", "number.more", 1);
        foreach (var part in (UIElement[])[box, this.unit, less, more]) row.Children.Add(part);
        if (unit.Length > 0) AutomationProperties.SetName(box, $"{Label}, {unit}");
        InputMethod.SetIsInputMethodEnabled(box, false);
        box.PreviewKeyDown += Pressed;
        Fit();
        Typed();
    }

    /// <summary>The number, its unit and the arrows beside each other. Where there is no room for the arrows they stay away, because the arrow keys do the same.</summary>
    private sealed class Line : Panel
    {
        private const double Room = 8;
        private bool isSplit;

        protected override Size MeasureOverride(Size available)
        {
            foreach (UIElement part in InternalChildren) Bare.Measure(part, new Size(double.PositiveInfinity, double.PositiveInfinity));
            var arrows = InternalChildren.OfType<Button>().ToArray();
            var words = InternalChildren.Cast<UIElement>().Except(arrows).Where(part => part.Visibility != Visibility.Collapsed).ToArray();
            double text = Wide(words), all = text + Room + Wide(arrows);
            bool fits = all <= available.Width + .01;
            foreach (var arrow in arrows) arrow.Visibility = fits ? Visibility.Visible : Visibility.Hidden;
            isSplit = text > available.Width + .01 && words.Length > 1;
            double height = isSplit ? words.Sum(part => Bare.Size(part).Height) : (fits ? words.Concat(arrows) : words).Max(part => Bare.Size(part).Height);
            return new Size(Math.Min(available.Width, fits ? all : isSplit ? words.Max(part => Bare.Size(part).Width) : text), height);
        }

        private static double Wide(UIElement[] parts) => parts.Sum(part => Bare.Size(part).Width) + Math.Max(0, parts.Length - 1) * Room;

        protected override Size ArrangeOverride(Size size)
        {
            double left = 0, top = 0;
            foreach (UIElement part in InternalChildren)
            {
                if (part.Visibility == Visibility.Collapsed) continue;
                var wanted = Bare.Size(part);
                bool shows = part.Visibility == Visibility.Visible;
                Bare.Arrange(part, shows ? new Rect(left, isSplit ? top : (size.Height - wanted.Height) / 2, Math.Min(wanted.Width, size.Width), wanted.Height) : new Rect());
                if (!shows) continue;
                if (isSplit) top += wanted.Height;
                else left += wanted.Width + Room;
            }
            return size;
        }
    }

    /// <summary>For the pointer. The keyboard has its arrow keys, so these are no stops for Tab.</summary>
    private Button Arrow(string glyph, string words, int steps)
    {
        var button = new Button { Tag = glyph, IsTabStop = false };
        button.SetResourceReference(StyleProperty, "JsySymbolButton");
        button.SetResourceReference(MinHeightProperty, "target");
        Accessibility.Name(button, Lang.Say(words), Label);
        button.Click += (_, _) =>
        {
            Move(steps * Step);
            box.Focus();
        };
        return button;
    }

    public decimal Least { get; }
    public decimal Most { get; }

    /// <summary>What an arrow key adds. It leads to round numbers: with 10 the next one after 37 is 40.</summary>
    public decimal Step { get; set => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 1;

    /// <summary>How many digits can follow the comma. 0 takes whole numbers only.</summary>
    public int Decimals
    {
        get => decimals;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            decimals = value;
            Fit();
        }
    }

    /// <summary>It can stay empty.</summary>
    public bool IsOptional { get; set; }

    /// <summary>The unit for a number, for example "day" and "days".</summary>
    public Func<decimal, string>? UnitFor
    {
        get;
        set
        {
            field = value;
            Fit();
            Typed();
        }
    }

    /// <summary>The number. Null while the field is empty or holds something that is not possible.</summary>
    public decimal? Value
    {
        get => value;
        set => box.Text = value is { } number ? Write(number) : "";
    }

    public event Action? ValueChanged;

    private string Write(decimal number) => number.ToString("0." + new string('#', decimals), Lang.Culture);

    /// <summary>As wide as its longest number, so the size of the field already says what belongs into it.</summary>
    private void Fit()
    {
        int longest = Math.Max(Write(Least).Length, Write(Most).Length) + (decimals > 0 ? decimals + 1 : 0);
        box.Width = Math.Clamp(24 + 10 * longest, 64, 160);
        if (saysRange && Range is { Length: > 0 } range) Help = string.Concat(char.ToUpper(range[0], Lang.Culture).ToString(), range.AsSpan(1), ".");
    }

    private string Range
    {
        get
        {
            string last = UnitFor?.Invoke(Most) ?? unitWords;
            // An amount is easier to read in groups. A number without a unit can be a name, such as a port or a year, and stays as it is written.
            string Said(decimal number) => last.Length > 0 ? number.ToString("#,0." + new string('#', decimals), Lang.Culture) : Write(number);
            string words = Least > decimal.MinValue && Most < decimal.MaxValue ? Lang.Say("number.between", Said(Least), Said(Most))
                : Least > decimal.MinValue ? Lang.Say("number.least", Said(Least)) : Most < decimal.MaxValue ? Lang.Say("number.most", Said(Most)) : "";
            return words.Length > 0 && last.Length > 0 ? $"{words} {last}" : words;
        }
    }

    private decimal? Typing => Read(box.Text, unitWords, Lang.Culture);

    private bool IsPossible(decimal number) => number >= Least && number <= Most && decimal.Round(number, decimals) == number;

    private protected override bool ChecksItself => true;

    private protected override string? Own(bool typing)
    {
        if (string.IsNullOrWhiteSpace(box.Text) && (IsOptional || typing)) return null;
        return Typing is { } number && IsPossible(number) ? null : Lang.Say(decimals == 0 ? "number.whole" : "number.any", Range).Replace(" .", ".");
    }

    private protected override void Settle()
    {
        if (value is { } number && box.Text != Write(number)) box.Text = Write(number);
    }

    private protected override void Typed()
    {
        var typed = Typing;
        unit.Text = UnitFor?.Invoke(typed ?? 0) ?? unitWords;
        unit.Visibility = unit.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        (less.IsEnabled, more.IsEnabled) = (typed is null || typed > Least, typed is null || typed < Most);
        var next = typed is { } number && IsPossible(number) ? typed : null;
        if (next == value) return;
        value = next;
        ValueChanged?.Invoke();
    }

    private void Pressed(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || !box.IsEnabled || box.IsReadOnly) return;
        decimal by = e.Key switch { Key.Up => Step, Key.Down => -Step, Key.PageUp => 10 * Step, Key.PageDown => -10 * Step, _ => 0 };
        if (by == 0) return;
        e.Handled = true;
        Move(by);
    }

    private void Move(decimal by)
    {
        decimal next;
        if (Typing is not { } now) next = Math.Clamp(0, Least, Most);
        else
        {
            decimal step = Math.Abs(by);
            next = by > 0 ? (Math.Floor(now / step) + 1) * step : (Math.Ceiling(now / step) - 1) * step;
        }
        box.Text = Write(Math.Clamp(next, Least, Most));
        box.CaretIndex = box.Text.Length;
    }

    /// <summary>
    /// Read what a person writes: "1,5" and "1.5", "1.000" and "1 000", and also with the unit behind it. Null when it is no number.
    /// Only a sign that can mean both, as in "1.500", follows the language.
    /// </summary>
    internal static decimal? Read(string text, string unit, CultureInfo culture)
    {
        text = text.Trim();
        if (unit.Length > 0 && text.EndsWith(unit, StringComparison.CurrentCultureIgnoreCase)) text = text[..^unit.Length];
        text = string.Concat(text.Where(sign => !char.IsWhiteSpace(sign))).Replace('−', '-');
        bool negative = text.StartsWith('-');
        if (negative || text.StartsWith('+')) text = text[1..];
        if (text.Length == 0 || text.Any(sign => !char.IsAsciiDigit(sign) && sign is not (',' or '.'))) return null;
        int last = text.LastIndexOfAny([',', '.']);
        if (last >= 0)
        {
            char sign = text[last], other = sign == ',' ? '.' : ',';
            bool alone = text.IndexOf(sign) == last && !text.Contains(other);
            // Groups have three digits each and never begin with a zero.
            bool grouped = text.Length - last == 4 && last is > 0 and <= 3 && text[0] != '0';
            bool isDecimal = text.IndexOf(sign) == last && (!alone || !grouped || culture.NumberFormat.NumberDecimalSeparator == sign.ToString());
            string whole = isDecimal ? text[..last] : text, rest = isDecimal ? text[(last + 1)..] : "";
            string[] groups = whole.Split(isDecimal ? other : sign);
            if (groups.Length > 1 && (groups[0].Length is 0 or > 3 || groups.Skip(1).Any(group => group.Length != 3))) return null;
            if (whole.Length == 0 && rest.Length == 0) return null;
            text = string.Concat(groups) + "." + rest;
        }
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number) ? negative ? -number : number : null;
    }
}
