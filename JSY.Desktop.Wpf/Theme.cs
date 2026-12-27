using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Jsy.Desktop;

public enum Appearance { System, Light, Dark, Contrast }

/// <summary>The app colours. Slate has the number that Fuchsia had, so a saved number stays valid.</summary>
public enum Accent { Rust, Blue, Green, Teal, Indigo, Violet, Slate }

/// <summary>
/// Colours, sizes and states of the JSY look. Values.json is the library's own copy of the shared values.
/// A test compares every control with it.
/// </summary>
public static class Theme
{
    private sealed record Choice(Appearance Appearance, Accent Accent, bool Compact, string Windows);
    private static readonly Dictionary<ResourceDictionary, Choice?> Followed = [];
    private static DispatcherTimer? settle;

    internal static string Read(string name)
    {
        using var stream = typeof(Theme).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Reading the values without the serializer keeps the start of an app short.</summary>
    private static readonly JsonElement Values = JsonDocument.Parse(Read("Values.json")).RootElement;

    /// <summary>
    /// A button on a filled surface, such as Primary and Danger. Under the pointer it gets darker, or lighter in the dark theme.
    /// </summary>
    public static readonly DependencyProperty IsFilledProperty = DependencyProperty.RegisterAttached(
        "IsFilled", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false));
    public static bool GetIsFilled(DependencyObject element) => (bool)element.GetValue(IsFilledProperty);
    public static void SetIsFilled(DependencyObject element, bool value) => element.SetValue(IsFilledProperty, value);

    /// <summary>The corners of a button. The parts of a <see cref="SplitButton"/> are straight where they meet.</summary>
    internal static readonly DependencyProperty CornersProperty = DependencyProperty.RegisterAttached(
        "Corners", typeof(CornerRadius), typeof(Theme), new FrameworkPropertyMetadata(new CornerRadius(8), FrameworkPropertyMetadataOptions.AffectsRender));
    public static CornerRadius GetCorners(DependencyObject element) => (CornerRadius)element.GetValue(CornersProperty);
    public static void SetCorners(DependencyObject element, CornerRadius value) => element.SetValue(CornersProperty, value);

    /// <summary>A button of only words or a symbol, such as Quiet. It has no fill of its own that shows through the shade under the pointer.</summary>
    public static readonly DependencyProperty IsQuietProperty = DependencyProperty.RegisterAttached(
        "IsQuiet", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false));
    public static bool GetIsQuiet(DependencyObject element) => (bool)element.GetValue(IsQuietProperty);
    public static void SetIsQuiet(DependencyObject element, bool value) => element.SetValue(IsQuietProperty, value);

    /// <summary>
    /// The scroll bar of a <see cref="ScrollViewer"/> stands over the right edge of what scrolls and takes no room from it, so nothing moves when it comes or goes.
    /// Only for content that keeps at least 14 pixels free there, as pages and panels do.
    /// </summary>
    public static readonly DependencyProperty IsBarOverProperty = DependencyProperty.RegisterAttached(
        "IsBarOver", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false));
    public static bool GetIsBarOver(DependencyObject element) => (bool)element.GetValue(IsBarOverProperty);
    public static void SetIsBarOver(DependencyObject element, bool value) => element.SetValue(IsBarOverProperty, value);

    /// <summary>Moves that bar, for a list whose free edge lies outside of it.</summary>
    public static readonly DependencyProperty BarMarginProperty = DependencyProperty.RegisterAttached(
        "BarMargin", typeof(Thickness), typeof(Theme), new FrameworkPropertyMetadata(default(Thickness)));
    public static Thickness GetBarMargin(DependencyObject element) => (Thickness)element.GetValue(BarMarginProperty);
    public static void SetBarMargin(DependencyObject element, Thickness value) => element.SetValue(BarMarginProperty, value);

    /// <summary>
    /// Something else leads now: a panel that is open before it, or the first step of an empty list below it. A main button then looks like a usual one, so a window never shows two.
    /// </summary>
    public static readonly DependencyProperty IsBehindProperty = DependencyProperty.RegisterAttached(
        "IsBehind", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetIsBehind(DependencyObject element) => (bool)element.GetValue(IsBehindProperty);
    public static void SetIsBehind(DependencyObject element, bool value) => element.SetValue(IsBehindProperty, value);

    /// <summary>
    /// The ground of a group at this place, handed down to everything inside: soft on the light sheet, light on the soft ground of a side panel.
    /// A group stands out by it alone and needs no frame.
    /// </summary>
    public static readonly DependencyProperty GroupProperty = DependencyProperty.RegisterAttached(
        "Group", typeof(Brush), typeof(Theme), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
    public static Brush? GetGroup(DependencyObject element) => (Brush?)element.GetValue(GroupProperty);
    public static void SetGroup(DependencyObject element, Brush? value) => element.SetValue(GroupProperty, value);

    /// <summary>Red words in a menu or a list of commands, for an entry that removes something. Under the pointer and with the keyboard on it the whole entry is red. See <see cref="MenuButton.Item(string, string, Action, string?, bool)"/>.</summary>
    public static readonly DependencyProperty IsDangerProperty = DependencyProperty.RegisterAttached(
        "IsDanger", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false));
    public static bool GetIsDanger(DependencyObject element) => (bool)element.GetValue(IsDangerProperty);
    public static void SetIsDanger(DependencyObject element, bool value) => element.SetValue(IsDangerProperty, value);

    /// <summary>The room before and after the tabs of a TabControl. The style PageTabs sets it for the tabs of a window.</summary>
    public static readonly DependencyProperty TabsInsetProperty = DependencyProperty.RegisterAttached(
        "TabsInset", typeof(Thickness), typeof(Theme), new FrameworkPropertyMetadata(default(Thickness)));
    public static Thickness GetTabsInset(DependencyObject element) => (Thickness)element.GetValue(TabsInsetProperty);
    public static void SetTabsInset(DependencyObject element, Thickness value) => element.SetValue(TabsInsetProperty, value);

    /// <summary>A small number after the words of a TabItem, for example how many rows are behind it. A screen reader reads it as the state of the tab.</summary>
    public static readonly DependencyProperty CountProperty = DependencyProperty.RegisterAttached(
        "Count", typeof(string), typeof(Theme), new FrameworkPropertyMetadata("", (item, e) => AutomationProperties.SetItemStatus(item, (string)e.NewValue), (_, value) => value ?? ""));
    public static string GetCount(DependencyObject element) => (string)element.GetValue(CountProperty);
    public static void SetCount(DependencyObject element, string value) => element.SetValue(CountProperty, value);

    /// <summary>Draw a text, password or choice field as wrong. Say why in words below it.</summary>
    public static readonly DependencyProperty IsInvalidProperty = DependencyProperty.RegisterAttached(
        "IsInvalid", typeof(bool), typeof(Theme), new FrameworkPropertyMetadata(false));
    public static bool GetIsInvalid(DependencyObject element) => (bool)element.GetValue(IsInvalidProperty);
    public static void SetIsInvalid(DependencyObject element, bool value) => element.SetValue(IsInvalidProperty, value);

    private static double textSize;

    /// <summary>
    /// How large everything with text is: 0 follows the text size set in Windows, otherwise 1 to 2.25. Menus, hints and the parts of a window grow together.
    /// Set it before or after <see cref="Follow"/>.
    /// </summary>
    public static double TextSize
    {
        get => textSize;
        set
        {
            textSize = value is 0 or >= 1 and <= 2.25 ? value : throw new ArgumentOutOfRangeException(nameof(value));
            foreach (var resources in Followed.Keys) Zoom(resources);
        }
    }

    /// <summary>The size of the text now, as a part of the usual size. It is 1 at first.</summary>
    public static double TextZoom => textSize > 0 ? textSize : WindowsTextSize();

    /// <summary>The text has another size, for example because the person changed it in Windows.</summary>
    public static event Action? TextZoomChanged;

    private static double WindowsTextSize() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent and > 100 and <= 225 ? percent / 100d : 1;

    /// <summary>Sharp letters for the usual size. Letters of any other size are drawn as WPF scales them best.</summary>
    private static void Zoom(ResourceDictionary resources)
    {
        double zoom = TextZoom;
        if (resources["text-zoom"] is ScaleTransform before && before.ScaleX == zoom) return;
        var scale = new ScaleTransform(zoom, zoom);
        scale.Freeze();
        resources["text-zoom"] = scale;
        resources["text-mode"] = zoom == 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal;
        TextZoomChanged?.Invoke();
    }

    public static string Notices => Read("LICENSE") + "\n\n" + Read("OFL.txt");

    public static ResourceDictionary Resources()
    {
        Enter();
        return new() { Source = new Uri("/JSY.Desktop.Wpf;component/Controls.xaml", UriKind.Relative) };
    }

    /// <summary>The styles and the font lie in the files of the program. Only WPF finds them there, and only after its class Application came to life.</summary>
    internal static void Enter()
    {
        RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        PlainText.Enter();
        Wheel.Enter();
    }

    /// <summary>
    /// The look of Windows for a text only repeats what every text does anyway. To find that out, WPF would read the looks of all its controls, and no other part of a first window asks for them.
    /// </summary>
    private static class PlainText
    {
        static PlainText() => FrameworkElement.OverridesDefaultStyleProperty.OverrideMetadata(typeof(TextBlock), new FrameworkPropertyMetadata(true));

        public static void Enter() { }
    }

    /// <summary>The colours and sizes, read by another thread before the window asks for them.</summary>
    internal static void ReadAhead() => _ = Values.ValueKind;

    /// <summary>
    /// Apply the theme and keep it current while Windows changes between light and dark or changes its contrast theme.
    /// Call it once on the UI thread. A later call to Apply changes the choice that is kept current.
    /// </summary>
    public static void Follow(ResourceDictionary resources, Appearance appearance = Appearance.System,
        Accent accent = Accent.Rust, bool compact = true)
    {
        if (settle is null)
        {
            // Windows tells every window in turn. Wait until WPF has read its new values too.
            settle = Clocks.New(TimeSpan.FromMilliseconds(250));
            settle.Tick += (_, _) => Refollow();
            SystemEvents.UserPreferenceChanged += WindowsChanged;
            SystemParameters.StaticPropertyChanged += WindowsChanged;
        }
        Followed[resources] = null;
        Apply(resources, appearance, accent, compact);
    }

    /// <summary>Leave the resources as they are when Windows changes.</summary>
    public static void Unfollow(ResourceDictionary resources)
    {
        if (!Followed.Remove(resources) || Followed.Count > 0 || settle is null) return;
        SystemEvents.UserPreferenceChanged -= WindowsChanged;
        SystemParameters.StaticPropertyChanged -= WindowsChanged;
        settle.Stop();
        settle = null;
    }

    private static void WindowsChanged(object? sender, EventArgs e) => settle?.Dispatcher.BeginInvoke(() =>
    {
        settle?.Stop();
        settle?.Start();
    });

    private static void Refollow()
    {
        settle?.Stop();
        string now = WindowsLook();
        foreach (var (resources, choice) in Followed.ToArray())
            if (choice is not null && choice.Windows != now) Apply(resources, choice.Appearance, choice.Accent, choice.Compact);
    }

    private static bool WindowsIsDark() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    /// <summary>Everything in Windows that Apply reads.</summary>
    private static string WindowsLook() => string.Join(' ', WindowsIsDark(), SystemParameters.HighContrast,
        SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor,
        SystemColors.GrayTextColor, WindowsTextSize());

    public static void Apply(ResourceDictionary resources, Appearance appearance = Appearance.System,
        Accent accent = Accent.Rust, bool compact = true)
    {
        bool windows = SystemParameters.HighContrast, contrast = windows || appearance == Appearance.Contrast;
        bool dark = appearance == Appearance.Dark || appearance == Appearance.System && WindowsIsDark();
        string mode = dark ? "dark" : "light";
        var colours = Values.GetProperty("colour");
        var chosen = Values.GetProperty("accent").GetProperty(accent.ToString().ToLowerInvariant());
        var strict = colours.GetProperty("contrast");

        if (windows) ApplyWindows(resources, colours.GetProperty("light"));
        else if (contrast)
        {
            var black = Colour(strict.GetProperty("canvas"));
            foreach (var value in colours.GetProperty("dark").EnumerateObject())
                Set(value.Name, strict.TryGetProperty(value.Name, out var own) ? Colour(own) : value.Name == "backdrop" ? Colour(value.Value) : black);
            Set("accent", Colour(strict.GetProperty("accent")));
            Set("on-accent", Colour(strict.GetProperty("on_accent")));
            Set("accent-soft", black);
            Set("disabled", Colour(strict.GetProperty("disabled")));
        }
        else
        {
            foreach (var value in colours.GetProperty(mode).EnumerateObject()) Set(value.Name, Colour(value.Value));
            Set("accent", Colour(chosen.GetProperty(mode)));
            Set("on-accent", Colour(chosen.GetProperty("on_" + mode)));
            Set("accent-soft", Colour(chosen.GetProperty("soft_" + mode)));
            Set("disabled", Colour(colours.GetProperty(mode).GetProperty("text-muted")));
        }

        // With contrast colours nothing is tinted. What is chosen, under the pointer or switched off gets a border of its own.
        var text = ((SolidColorBrush)resources["text"]).Color;
        var filled = dark ? Colors.White : Colors.Black;
        Set("hover", contrast ? Colors.Transparent : Part(text, Hover));
        Set("pressed", contrast ? Colors.Transparent : Part(text, Pressed));
        // The second button is light with a pale line in light, and a share of the text colour in dark. With contrast colours only its line shows.
        var second = Values.GetProperty("button");
        JsonElement day = second.GetProperty("second_light"), night = second.GetProperty("second_dark");
        double fill = night.GetProperty("percent").GetDouble() / 100;
        Set("button", contrast ? Colors.Transparent : dark ? Part(text, fill) : ((SolidColorBrush)resources[day.GetProperty("fill").GetString()!]).Color);
        Set("button-line", contrast ? ((SolidColorBrush)resources["border"]).Color : dark ? Colors.Transparent : Colour(day.GetProperty("line")));
        // In dark the shade lies over the fill, and both together are the share that the file asks for.
        foreach (var (state, usual) in new[] { ("hover", Hover), ("pressed", Pressed) })
            Set("button-" + state, contrast ? Colors.Transparent : Part(text, dark ? 1 - (1 - night.GetProperty(state + "_percent").GetDouble() / 100) / (1 - fill) : usual));
        Set("button-off", contrast ? Colors.Transparent : Part(text, second.GetProperty("disabled_percent").GetDouble() / 100));
        Set("chosen", contrast ? Colors.Transparent : Part(((SolidColorBrush)resources["accent"]).Color, Values.GetProperty("chosen").GetProperty(mode + "_percent").GetDouble() / 100));
        Set("hover-filled", contrast ? Colors.Transparent : Part(filled, 2 * Hover));
        Set("pressed-filled", contrast ? Colors.Transparent : Part(filled, 2 * Pressed));
        Line("outline", "accent");
        Line("outline-filled", "text");
        Line("disabled-dash", "disabled");
        foreach (string tone in Tones) Line(tone + "-line", tone);
        Line("quiet-line", "border");
        Line("window-line", "text");
        Set("disabled-edge", ((SolidColorBrush)resources[contrast ? "disabled" : "border"]).Color);
        Set("disabled-line", contrast ? Colors.Transparent : ((SolidColorBrush)resources["border"]).Color);
        Set("track", contrast ? Colors.Transparent : ((SolidColorBrush)resources["border"]).Color);
        Set("ring", contrast ? Part(text, .42) : ((SolidColorBrush)resources["border"]).Color);
        double shade = contrast ? 0 : .16;
        if (!shade.Equals(resources["symbol-shade"])) resources["symbol-shade"] = shade;
        resources["menu-shadow"] = Shadow(Values.GetProperty("shadow").GetProperty(dark ? "dark_menu" : "menu").GetString()!, contrast);

        var size = Values.GetProperty("density").GetProperty(compact ? "compact" : "regular");
        resources["target"] = size.GetProperty("control").GetDouble();
        foreach (string name in (string[])["row", "gap", "inset", "inline", "section", "sheet"]) resources[name] = size.GetProperty(name).GetDouble();
        resources["space"] = compact ? new Thickness(0, 4, 8, 4) : new Thickness(0, 7, 12, 7);
        Zoom(resources);
        if (Followed.ContainsKey(resources)) Followed[resources] = new Choice(appearance, accent, compact, WindowsLook());

        void Set(string key, Color colour)
        {
            // Every new value makes WPF look through the open windows, so keep a brush that already has the colour.
            if (resources[key] is SolidColorBrush { IsFrozen: true } same && same.Color == colour) return;
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            resources[key] = brush;
        }
        void Line(string key, string source) => Set(key, contrast ? ((SolidColorBrush)resources[source]).Color : Colors.Transparent);
    }

    /// <summary>Give parts with a colour of their own the grey look while their control is switched off.</summary>
    internal static void Paint(Control owner, params (FrameworkElement Part, DependencyProperty Property, string On, string Off)[] parts)
    {
        void Set()
        {
            foreach (var (part, property, on, off) in parts) part.SetResourceReference(property, owner.IsEnabled ? on : off);
        }
        owner.IsEnabledChanged += (_, _) => Set();
        Set();
    }

    /// <summary>How strongly the text colour covers something under the pointer and while it is pressed.</summary>
    internal const double Hover = .06, Pressed = .12;
    private static readonly string[] Tones = ["info", "positive", "warning", "negative"];

    /// <summary>The colours of the contrast theme that is switched on in Windows.</summary>
    private static void ApplyWindows(ResourceDictionary resources, JsonElement names)
    {
        foreach (var value in names.EnumerateObject())
            resources[value.Name] = value.Name switch
            {
                "negative" or "mark" => SystemColors.HighlightBrush,
                "on-negative" or "on-mark" => SystemColors.HighlightTextBrush,
                "canvas" or "surface" or "surface-soft" or "raised" => SystemColors.WindowBrush,
                "backdrop" => SystemColors.WindowBrush,
                _ when value.Name.EndsWith("-soft") => SystemColors.WindowBrush,
                _ => SystemColors.WindowTextBrush
            };
        resources["accent"] = SystemColors.HighlightBrush;
        resources["on-accent"] = SystemColors.HighlightTextBrush;
        resources["accent-soft"] = SystemColors.WindowBrush;
        resources["disabled"] = SystemColors.GrayTextBrush;
    }

    private static Color Part(Color colour, double amount) => Color.FromArgb((byte)Math.Round(255 * amount), colour.R, colour.G, colour.B);
    /// <summary>These resources show the application in this colour, in light or in dark. High contrast has its own colours.</summary>
    internal static bool Shows(ResourceDictionary resources, Accent accent, bool dark) =>
        resources["accent"] is SolidColorBrush brush && brush.Color == Colour(Values.GetProperty("accent").GetProperty(accent.ToString().ToLowerInvariant()).GetProperty(dark ? "dark" : "light"));

    private static Color Colour(JsonElement value) => Colour(value.GetString()!);

    /// <summary>Reads #rrggbb and rgba(red,green,blue,part).</summary>
    private static Color Colour(string value)
    {
        if (value[0] == '#') return Color.FromRgb(Convert.ToByte(value[1..3], 16), Convert.ToByte(value[3..5], 16), Convert.ToByte(value[5..7], 16));
        var parts = value[(value.IndexOf('(') + 1)..^1].Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return Part(Color.FromRgb((byte)parts[0], (byte)parts[1], (byte)parts[2]), parts[3]);
    }

    /// <summary>Reads "0 6px 20px rgba(…)": a shadow straight below.</summary>
    private static DropShadowEffect Shadow(string value, bool none)
    {
        var parts = value.Split(' ', 4);
        var colour = Colour(parts[3]);
        double Pixels(string part) => double.Parse(part.Replace("px", ""), CultureInfo.InvariantCulture);
        var shadow = new DropShadowEffect
        {
            Direction = 270, ShadowDepth = none ? 0 : Pixels(parts[1]), BlurRadius = none ? 0 : Pixels(parts[2]),
            Opacity = none ? 0 : colour.A / 255d, Color = Color.FromRgb(colour.R, colour.G, colour.B), RenderingBias = RenderingBias.Performance
        };
        shadow.Freeze();
        return shadow;
    }
}
