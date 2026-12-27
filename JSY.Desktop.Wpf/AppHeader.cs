using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// The top of a window: the icon and the name of the application at the left, a few buttons at the right.
/// When the window is too narrow, buttons with a <see cref="SymbolText"/> keep only their symbol. Then what is open gets a row of its own below, whole, and at last buttons go into a menu.
/// </summary>
public sealed class AppHeader : Border
{
    private readonly AppIcon image;
    private readonly TextBlock name = Words.Lead("");
    private readonly Slot context = new() { Visibility = Visibility.Collapsed };
    private readonly Line line;
    private Button[] given = [];
    private KeyButton? keys;
    private const double Mark = 28, RowHeight = 56;

    /// <param name="icon">The icon of the application. Without it the icon of the window shows.</param>
    public AppHeader(string name, ImageSource? icon = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        (this.name.FontWeight, this.name.TextWrapping, this.name.TextTrimming) = (FontWeights.SemiBold, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        image = new AppIcon(Mark, icon);
        line = new Line(image, this.name, context);
        Child = line;
        VerticalAlignment = VerticalAlignment.Top;
        Pad();
        SetResourceReference(BackgroundProperty, "surface-soft");
        Title = name;
    }

    /// <summary>The room at the right for the buttons of the window, when the header is in the title bar.</summary>
    internal double End { get; set { field = value; Pad(); } }

    /// <summary>The mark stands above the tabs and the work. The buttons of the title go nearer to the right edge.</summary>
    private void Pad()
    {
        double edge = Sheet.GetEdge(this);
        Padding = new Thickness(edge, 0, edge, 0);
        line.End = 8 + End - edge;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Sheet.EdgeProperty) Pad();
    }

    /// <summary>The window is not the one in front. As in Windows itself, its name is then muted.</summary>
    internal bool IsBehind { set => name.SetResourceReference(TextBlock.ForegroundProperty, value ? "text-muted" : "text"); }

    /// <summary>The name of the application.</summary>
    public string Title
    {
        get => name.Said();
        set
        {
            name.Text = value ?? "";
            line.InvalidateMeasure();
        }
    }

    public ImageSource? Icon { get => image.Icon; set => image.Icon = value; }

    /// <summary>Without an icon of its own it shows that of the program.</summary>
    internal bool IsOfProgram { set => image.IsOfProgram = value; }

    /// <summary>
    /// What is open now, after the name and a thin line, for example a <see cref="MenuButton"/> with the name of a vault. It is never cut:
    /// without enough room beside the name it stands in a row of its own above the pages, on several lines when it is long.
    /// </summary>
    public UIElement? Context
    {
        get => context.Child;
        set
        {
            if (value is Button button) Quiet(button);
            if (value is MenuButton menu) menu.IsWhole = true;
            else if (value is Button { Content: SymbolText words }) words.IsWhole = true;
            else if (value is TextBlock text) text.TextWrapping = TextWrapping.Wrap;
            if (value is not null) TitleFrame.SetIsPressable(value, true);
            Accessibility.Swap(this, context, () => context.Content = value);
            line.InvalidateMeasure();
        }
    }

    /// <summary>The padlock before the other buttons, for an application whose keys lock while the rest stays readable.</summary>
    public KeyButton? Keys
    {
        get => keys;
        set
        {
            if (value is not null) Quiet(value);
            keys = value;
            Fill();
        }
    }

    private void Fill() => Accessibility.Swap(this, line, () => line.Set(keys is null ? given : [keys, .. given]));

    /// <summary>The buttons at the right, from left to right. They get the quiet look, except one with a style of its own.</summary>
    public void SetButtons(params Button[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (var action in actions) Quiet(action);
        given = [.. actions];
        Fill();
    }

    /// <summary>The same from commands, each with its symbol and words.</summary>
    public void SetCommands(params Command[] commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        SetButtons([.. commands.Select(command => command.Button(Look.Quiet, symbol: true))]);
    }

    private static void Quiet(Button button)
    {
        // In a title bar everything else moves the window.
        TitleFrame.SetIsPressable(button, true);
        if (button is MenuButton { IsOnlySymbol: false } || button.ReadLocalValue(StyleProperty) == DependencyProperty.UnsetValue) button.SetResourceReference(StyleProperty, "Quiet");
        button.SetResourceReference(MinWidthProperty, "target");
    }

    /// <summary>
    /// The title in one row, and what is open beside the name or in a row of its own below. When room runs out, the words of the buttons go first. Then what is open gets its own row,
    /// whole and with the same menu. Then the last buttons go into a menu. The name of the application is cut only when nothing else can give way any more.
    /// Every choice comes from the widths that the parts have with all their words. What shows now says nothing about them, so the same room always gives the same header.
    /// </summary>
    private sealed class Line : Panel
    {
        private const double Gap = 12, Beside = 4, Up = 4, Rest = 8;
        private readonly Image image;
        private readonly TextBlock name;
        private readonly Slot context;
        private readonly Border divider = new() { Width = 1, Height = 24 };
        private readonly MenuButton more;
        private Place[] places = [];
        private bool isBelow;

        public Line(Image image, TextBlock name, Slot context)
        {
            (this.image, this.name, this.context) = (image, name, context);
            divider.SetResourceReference(BackgroundProperty, "border");
            string words = Lang.Say("window.more");
            more = new MenuButton(words, () => places.Where(place => place.IsBehind).SelectMany(place => place.Items())) { Visibility = Visibility.Collapsed };
            ContextHelp.Set(more, words);
            Quiet(more);
            foreach (var part in (UIElement[])[image, name, divider, context, more]) Children.Add(part);
            // Tab goes the way of the eye: what stands in the second row comes after the buttons of the first.
            foreach (var part in (UIElement[])[this, context]) KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(more, 1);
        }

        /// <summary>The room at the right that only the title row leaves free.</summary>
        public double End
        {
            get;
            set
            {
                if (field == value) return;
                field = value;
                InvalidateMeasure();
            }
        }

        public void Set(Button[] next)
        {
            foreach (var place in places)
            {
                place.Free();
                Children.Remove(place);
            }
            places = [.. next.Select(button => new Place(button))];
            foreach (var place in places) Children.Insert(Children.IndexOf(more), place);
        }

        private bool HasContext => context.Child is { Visibility: not Visibility.Collapsed };
        private double Before => image.Visibility == Visibility.Collapsed ? 0 : Mark + Gap;
        private IEnumerable<UIElement> Buttons => ((IEnumerable<UIElement>)places).Append(more).Where(part => part.Visibility == Visibility.Visible && (part as Place)?.IsGone != true);

        protected override Size MeasureOverride(Size available)
        {
            var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
            var held = Children.Cast<UIElement>().FirstOrDefault(part => part.IsKeyboardFocusWithin);
            foreach (var part in (UIElement[])[image, divider, .. places]) part.Measure(endless);
            Place[] seen = [.. places.Where(place => !place.IsGone)];
            double called = Math.Ceiling(Trimmed.Width(name)) + 1, open = Math.Ceiling(Bare.Measure(context, endless).Width) + 1;
            double full = seen.Sum(place => place.Full + Beside), least = seen.Sum(place => place.Least + Beside);

            // The room beside the name, first for what is open and then for the buttons.
            double room = available.Width - End - Before - called - (seen.Length > 0 ? Gap : 0), beside = HasContext ? 2 * Gap + 1 + open : 0;
            isBelow = beside + least > room && HasContext;
            if (!isBelow) room -= beside;
            // The padlock never goes into the menu. Everybody has to see whether the keys are open.
            double left = least <= room ? double.PositiveInfinity : room - more.MinWidth - Beside - seen.Where(place => place.Stays).Sum(place => place.Least + Beside);
            foreach (var place in seen)
            {
                place.Shorten(full > room);
                if (!place.Stays) left -= place.Least + Beside;
                place.IsBehind = left < 0 && !place.Stays;
                place.Measure(endless);
            }
            more.Visibility = seen.Any(place => place.IsBehind) ? Visibility.Visible : Visibility.Collapsed;
            more.Measure(endless);
            divider.Visibility = HasContext && !isBelow ? Visibility.Visible : Visibility.Hidden;
            KeyboardNavigation.SetTabIndex(context, isBelow ? 2 : 0);

            // The name and what is open may both use what is left over. With exactly the width of now, longer words could not ask for more.
            left = room - Buttons.Sum(part => Bare.Size(part).Width + Beside);
            name.Measure(new Size(Math.Max(0, called + left), RowHeight));
            double below = 0;
            if (isBelow) below = Bare.Measure(context, new Size(available.Width + 2 * Hang, double.PositiveInfinity)).Height + Rest - Up;
            else if (HasContext) Bare.Measure(context, new Size(open + Math.Max(0, left), RowHeight));
            if (held is Place { IsBehind: true } or MenuButton { Visibility: not Visibility.Visible }) Dispatcher.BeginInvoke(Return, DispatcherPriority.Input);
            return new Size(double.IsInfinity(available.Width) ? End + Before + called + beside + full + (seen.Length > 0 ? Gap : 0) : available.Width, RowHeight + below);
        }

        /// <summary>The button with the keyboard went into the menu, or the menu went away. The keyboard stays with what took its place.</summary>
        private void Return()
        {
            if (!IsKeyboardFocusWithin && Buttons.LastOrDefault() is { } last) ((last as Place)?.Button ?? last).Focus();
        }

        /// <summary>The words of a button begin inside it. In a row of its own they stand below the mark, as the words of the tabs do.</summary>
        private double Hang => context.Child is Button button ? button.Padding.Left : 0;

        protected override Size ArrangeOverride(Size size)
        {
            void Put(UIElement part, double left)
            {
                var (width, height) = (Bare.Size(part).Width, Math.Min(Bare.Size(part).Height, RowHeight));
                Bare.Arrange(part, new Rect(left, (RowHeight - height) / 2, width, height));
            }
            Put(image, 0);
            Put(name, Before);
            double left = Before + name.DesiredSize.Width + Gap;
            Put(divider, left);
            if (isBelow) Bare.Arrange(context, new Rect(new Point(-Hang, RowHeight - Up), Bare.Size(context)));
            else Put(context, left + 1 + Gap);
            // Whatever was measured gets a place, also a button that the application hides. Otherwise the layout never ends.
            foreach (var place in places.Where(place => place.IsBehind || place.IsGone)) Put(place, 0);
            UIElement[] row = [.. Buttons];
            double right = size.Width - End + Beside - row.Sum(part => Bare.Size(part).Width + Beside);
            foreach (var part in row)
            {
                Put(part, right);
                right += Bare.Size(part).Width + Beside;
            }
            return size;
        }
    }

    /// <summary>The place of one button. It can go without its button noticing, because whether the button itself shows belongs to the application.</summary>
    private sealed class Place : Decorator
    {
        private const double Side = 9;
        // What the button had around its words before they went. Without a value they show.
        private double? padding;

        public Place(Button button)
        {
            Child = button;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(this, 1);
        }

        public Button Button => (Button)Child;

        /// <summary>The application does not show this button now.</summary>
        public bool IsGone => Button.Visibility == Visibility.Collapsed;

        public bool Stays => Button is KeyButton;

        /// <summary>The menu has it.</summary>
        public bool IsBehind { get => Visibility == Visibility.Hidden; set => Visibility = value ? Visibility.Hidden : Visibility.Visible; }

        private double Lines => Button.BorderThickness.Left + Button.BorderThickness.Right;

        /// <summary>Its width with all words, whether they show now or not.</summary>
        public double Full => Button.Content is SymbolText words ? Math.Max(Button.MinWidth, Math.Ceiling(words.Whole + Lines + (padding ?? Button.Padding.Left + Button.Padding.Right)) + 1) : Bare.Size(this).Width;

        /// <summary>Its width with only the symbol.</summary>
        public double Least => Button.Content is SymbolText ? Math.Max(Button.MinWidth, SymbolText.Sign + Lines + 2 * Side) : Bare.Size(this).Width;

        public void Shorten(bool on)
        {
            var words = Button.Content as SymbolText;
            on &= words is not null;
            if (padding.HasValue == on && (words is null || words.IsShort == on)) return;
            if (on)
            {
                padding ??= Button.Padding.Left + Button.Padding.Right;
                Button.Padding = new Thickness(Side, 0, Side, 0);
            }
            else
            {
                padding = null;
                Button.ClearValue(Control.PaddingProperty);
            }
            if (words is null) return;
            words.IsShort = on;
            // Everything up to here measures again, so the new width counts at once.
            for (DependencyObject? part = words; part is UIElement element; part = part == this ? null : VisualTreeHelper.GetParent(part)) element.InvalidateMeasure();
        }

        /// <summary>The button leaves this header with its words.</summary>
        public void Free()
        {
            Shorten(false);
            Child = null;
        }

        /// <summary>The same in a menu. A button that opens a menu itself brings its actions below its name.</summary>
        public IEnumerable<Control> Items()
        {
            string words = Button.Content switch { SymbolText text => text.Text, string text => text, _ => AutomationProperties.GetName(Button) };
            if (Button is MenuButton menu) return [MenuButton.Heading(words), .. menu.Make()];
            var item = MenuButton.Item((Button.Content as SymbolText)?.Glyph ?? "", words, () => (UIElementAutomationPeer.CreatePeerForElement(Button)?.GetPattern(PatternInterface.Invoke) as IInvokeProvider)?.Invoke(),
                Button.IsEnabled ? null : AutomationProperties.GetHelpText(Button));
            (item.IsEnabled, item.InputGestureText) = (Button.IsEnabled, AutomationProperties.GetAcceleratorKey(Button));
            return [item];
        }

        protected override Size MeasureOverride(Size available) => Child is null ? default : Bare.Measure(Child, available);

        protected override Size ArrangeOverride(Size size)
        {
            if (Child is not null) Bare.Arrange(Child, new Rect(size));
            return size;
        }
    }
}

/// <summary>The icon of the application in one size. Without one of its own it shows the icon of the window, and in an <see cref="AppShell"/> without one that of the program.</summary>
internal sealed class AppIcon : Image
{
    private ImageSource? icon;
    private bool isOfProgram;

    /// <summary>It stands in the window of the application, which shows the icon of the program when it has no other. Known before the window is there, so nothing moves later.</summary>
    public bool IsOfProgram
    {
        set
        {
            isOfProgram = value;
            Draw();
        }
    }

    public AppIcon(double size, ImageSource? icon)
    {
        (Width, Height, this.icon) = (size, size, icon);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => Draw();
        Draw();
    }

    public ImageSource? Icon
    {
        get => icon;
        set
        {
            icon = value;
            Draw();
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Draw();
    }

    private void Draw()
    {
        double wanted = Width * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var source = icon ?? Window.GetWindow(this)?.Icon ?? (isOfProgram || Window.GetWindow(this) is AppShell ? ProgramIcon.At(wanted) : null);
        if (source is BitmapFrame { Decoder: { Frames.Count: > 1 } decoder })
        {
            // An icon file has a drawing for every size. A slightly larger one stays sharp.
            source = decoder.Frames.Where(frame => frame.PixelWidth >= wanted).MinBy(frame => (frame.PixelWidth, -frame.Format.BitsPerPixel))
                ?? decoder.Frames.MaxBy(frame => (frame.PixelWidth, frame.Format.BitsPerPixel));
        }
        Source = source;
        Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
