using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The settings of an application: lines in sections. A change applies at once. It is for the body of a <see cref="SidePanel"/>, or for a page inside a <see cref="Stack"/>.
/// The section for look, colour, text size and language is ready: <see cref="AddAppearance"/>.
/// </summary>
public sealed class SettingsPage : Grid
{
    private readonly AppStarted? app;
    private readonly StackPanel sections = new();
    private readonly TextBlock words = Words.Small("");
    private readonly List<SettingLine> lines = [];
    private readonly Command reset;
    private List<Action> undo = [];

    /// <param name="app">With it the page also says when settings cannot be kept.</param>
    public SettingsPage(AppStarted? app = null)
    {
        this.app = app;
        // Wide windows leave the room at the right. A line that is too long separates a title from its control.
        ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 760 });
        reset = new Command(Lang.Say("settings.reset"), Reset, "reset");
        var foot = new Ends(words, reset.Button(symbol: true));
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        Children.Add(new StackPanel { Children = { sections, new Slot(0, 4, 0, 8) { Child = foot } } });
        Changed = "";
        Loaded += (_, _) =>
        {
            if (app is not null)
            {
                app.Data.NoticeChanged -= Follow;
                app.Data.NoticeChanged += Follow;
            }
            Say();
        };
        Unloaded += (_, _) =>
        {
            if (app is not null) app.Data.NoticeChanged -= Follow;
        };
    }

    /// <summary>Add a section with its lines.</summary>
    /// <returns>The same page, to add the next section.</returns>
    public SettingsPage Add(string title, params SettingLine[] lines)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(lines);
        var rows = new StackPanel();
        foreach (var line in lines)
        {
            if (rows.Children.Count > 0) line.BorderThickness = new Thickness(0, 1, 0, 0);
            line.Chosen += Said;
            rows.Children.Add(line);
            this.lines.Add(line);
        }
        var box = new Tile { Child = rows };
        Tile.Group(box);
        var section = new Region { Child = new StackPanel { Children = { new Slot(0, 0, 0, 6) { Child = Words.Section(title) }, box } }, Padding = new Thickness(0, 0, 0, 28) };
        AutomationProperties.SetName(section, title);
        sections.Children.Add(section);
        return this;
    }

    /// <summary>
    /// The section that every application has: look, colour, text size and language, with the same words and in the same order everywhere.
    /// The language has a line only when the application has words of its own in more than one, see <see cref="Lang.Offered"/>.
    /// </summary>
    /// <param name="more">Lines of the application that belong here too, for example <see cref="Compact"/>.</param>
    /// <returns>The same page, to add the next section.</returns>
    public SettingsPage AddAppearance(params SettingLine[] more)
    {
        ArgumentNullException.ThrowIfNull(more);
        if (app is null) throw new InvalidOperationException("Make the page with the application that has started: new SettingsPage(app).");
        return Add(Lang.Say("settings.appearance"), [Look(app), Accent(app), TextSize(app), .. more, .. Lang.Offered.Count > 1 ? (SettingLine[])[LanguageChoice(app)] : []]);
    }

    /// <summary>What the page says at its end. Empty is the usual sentence, that changes count at once and are kept.</summary>
    public string Changed
    {
        get;
        set
        {
            field = value ?? "";
            Say();
        }
    }

    private void Say()
    {
        string notice = app?.Data.Notice ?? "", next = notice.Length > 0 ? notice : Changed.Length > 0 ? Changed : Lang.Say("settings.atOnce");
        words.SetResourceReference(TextBlock.ForegroundProperty, notice.Length > 0 ? "warning" : "text-muted");
        if (words.Said() == next) return;
        words.Text = next;
        Accessibility.Announce(words);
    }

    private void Follow() => Dispatcher.BeginInvoke(Say);

    /// <summary>After a change by hand there is nothing to undo any more.</summary>
    private void Said()
    {
        if (undo.Count == 0) return;
        undo = [];
        (reset.Words, reset.Glyph, Changed) = (Lang.Say("settings.reset"), "reset", "");
    }

    private void Reset()
    {
        if (undo.Count > 0)
        {
            foreach (var back in undo) back();
            undo = [];
            (reset.Words, reset.Glyph, Changed) = (Lang.Say("settings.reset"), "reset", Lang.Say("settings.undone"));
            return;
        }
        undo = [.. lines.Select(line => line.Reset?.Invoke()).OfType<Action>()];
        if (undo.Count == 0) Changed = Lang.Say("settings.same");
        else (reset.Words, reset.Glyph, Changed) = (Lang.Say("settings.undo"), "undo", Lang.Say("settings.first"));
    }

    /// <summary>As in Windows, light, dark or contrast.</summary>
    public static SettingLine Look(AppStarted app) => SettingLine.Choose("moon", Lang.Say("settings.look"), "", () => app.Look, value => app.Look = value, app.Options.Look,
        [.. Enum.GetValues<Appearance>().Select(value => (value, Lang.Say("settings.look." + value.ToString().ToLowerInvariant())))]);

    /// <summary>The colour of buttons and of what is chosen, as swatches. The line says the name of the chosen one.</summary>
    public static SettingLine Accent(AppStarted app)
    {
        var choice = new AccentChoice();
        var line = new SettingLine("contrast", Lang.Say("settings.accent"), "", choice);
        choice.Drawn += () => line.Detail = SystemParameters.HighContrast || app.Look == Appearance.Contrast ? Lang.Say("settings.accent.contrast") : AccentChoice.NameOf(app.Accent);
        return line.Keep(() => app.Accent, value => app.Accent = value, app.Options.Accent, choice.Show, changed => choice.Chosen += changed);
    }

    /// <summary>Less room between the parts, so more rows fit.</summary>
    public static SettingLine Compact(AppStarted app) =>
        SettingLine.Switch("reorder", Lang.Say("settings.compact"), Lang.Say("settings.compact.more"), () => app.Compact, value => app.Compact = value, app.Options.Compact);

    /// <summary>Whether the window opens where it was the last time. See <see cref="AppStarted.RemembersPlace"/>.</summary>
    public static SettingLine Place(AppStarted app) =>
        SettingLine.Switch("restoreDown", Lang.Say("settings.place"), Lang.Say("settings.place.more"), () => app.RemembersPlace, value => app.RemembersPlace = value, app.Options.RemembersPlace);

    /// <summary>As in Windows, or from 100 to 225 %.</summary>
    public static SettingLine TextSize(AppStarted app)
    {
        // A size from the settings file that is not in the list is shown too.
        double[] sizes = [.. ((double[])[0, 1, 1.15, 1.25, 1.5, 1.75, 2, 2.25]).Append(app.TextSize).Distinct().Order()];
        return SettingLine.Choose("textField", Lang.Say("settings.text"), "", () => app.TextSize, value => app.TextSize = value, 0d,
            [.. sizes.Select(size => (size, size == 0 ? Lang.Say("settings.windows") : Lang.Percent((int)Math.Round(size * 100))))]);
    }

    /// <summary>
    /// The languages of the application by their own names. The window is made again in the new language, and waits with that until running work is done.
    /// Reset leaves the language as it is, because the person may not read the other one.
    /// </summary>
    public static SettingLine LanguageChoice(AppStarted app)
    {
        var line = SettingLine.Choose("globe", Lang.Say("settings.language"), "", () => app.LanguageCode, value => app.LanguageCode = value, app.LanguageCode,
            [("", Lang.Say("settings.windows")), .. (Lang.Offered is { Count: > 0 } own ? own : Lang.Known).Select(code => (code, Lang.NameOf(code)))]);
        line.Reset = null;
        line.Changed += () => line.Later = app.Window is AppShell { Jobs.Active.Count: > 0 } ? Lang.Say("settings.language.later") : "";
        return line;
    }

    /// <summary>
    /// A switch that puts the application into the menu "Open with" of Windows for its kinds of files, and takes it out again. Off at first.
    /// After the folder of the application was moved it says so, and turning it on again corrects the entry.
    /// </summary>
    /// <param name="endings">For which files, for example "pdf" and "p7s".</param>
    public static SettingLine OpenWith(AppStarted app, params string[] endings)
    {
        ArgumentNullException.ThrowIfNull(app);
        return OpenWith(new OpenWith(app.Options.Name, endings));
    }

    /// <summary>The same with an entry of your own.</summary>
    public static SettingLine OpenWith(OpenWith entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Entry("openFolder", Lang.Say("openWith.title"), () => entry.State == OpenWithState.On, () => entry.State == OpenWithState.Elsewhere, entry.TurnOn, entry.TurnOff,
            () => entry.State == OpenWithState.Elsewhere ? Lang.Say("openWith.elsewhere", entry.Leads) : Lang.Say("openWith.detail"));
    }

    /// <summary>
    /// A switch for the messages of Windows, off at first. It makes the entries that Windows needs and takes them out again.
    /// When Windows itself shows none, or after the folder of the application was moved, it says so.
    /// </summary>
    /// <param name="detail">What the messages are about, for example "Windows tells you when an automatic backup fails, also while this window is closed."</param>
    public static SettingLine Messages(AppStarted app, string detail)
    {
        ArgumentNullException.ThrowIfNull(app);
        return Messages(new WindowsMessages(app.Options.Name) { Folder = app.Data.Folder }, detail);
    }

    /// <summary>The same with an entry of your own.</summary>
    public static SettingLine Messages(WindowsMessages entry, string detail)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return Entry("notifications", Lang.Say("messages.title"), () => entry.State is WindowsMessagesState.On or WindowsMessagesState.Refused, () => entry.State == WindowsMessagesState.Elsewhere, entry.TurnOn, entry.TurnOff,
            () => entry.State switch { WindowsMessagesState.Elsewhere => Lang.Say("openWith.elsewhere", entry.Leads), WindowsMessagesState.Refused => Lang.Say("messages.refused"), _ => detail });
    }

    /// <summary>
    /// A switch that starts the application together with Windows, off at first. It shows what stands in Windows, so it is off after the person took the entry out there.
    /// After the folder of the application was moved it says so, and turning it on again corrects the entry.
    /// </summary>
    /// <param name="detail">What that is good for, for example "It waits beside the clock, so your keys are there from the start."</param>
    public static SettingLine StartsWithWindows(AppStarted app, string detail)
    {
        ArgumentNullException.ThrowIfNull(app);
        return StartsWithWindows(new StartWithWindows(app.Options.Name), detail);
    }

    /// <summary>The same with an entry of your own.</summary>
    public static SettingLine StartsWithWindows(StartWithWindows entry, string detail)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return Entry("power", Lang.Say("withWindows.title"), () => entry.State == StartWithWindowsState.On, () => entry.State is StartWithWindowsState.Elsewhere or StartWithWindowsState.Refused, entry.TurnOn, entry.TurnOff,
            () => entry.State switch { StartWithWindowsState.Elsewhere => Lang.Say("openWith.elsewhere", entry.Leads), StartWithWindowsState.Refused => Lang.Say("withWindows.refused"), _ => detail });
    }

    /// <summary>A switch for an entry in Windows that can lead to another copy of the application.</summary>
    private static SettingLine Entry(string glyph, string title, Func<bool> isOn, Func<bool> isElsewhere, Action turnOn, Action turnOff, Func<string> detail)
    {
        var line = SettingLine.Switch(glyph, title, "", isOn, on => { if (on) turnOn(); else turnOff(); });
        void Say() => line.Detail = detail();
        line.Changed += Say;
        line.Asked += Say;
        Say();
        // An entry that leads elsewhere looks like "off", so Reset would leave it behind.
        var reset = line.Reset;
        line.Reset = () =>
        {
            if (isElsewhere()) turnOff();
            var undo = reset?.Invoke();
            Say();
            return undo;
        };
        return line;
    }

    /// <summary>Where the settings are kept, with a button that opens the folder.</summary>
    public static SettingLine Kept(AppStarted app)
    {
        var open = new Command(Lang.Say("settings.kept.open"), () =>
        {
            Directory.CreateDirectory(app.Data.Folder);
            return Outside.Folder(app.Data.Folder);
        });
        return new SettingLine("openFolder", Lang.Say("settings.kept"), app.Data.Folder, open.Button());
    }

    /// <summary>The version, with a button that opens the <see cref="AboutPage"/> in front of the settings. It is the last line, in every application at the same place.</summary>
    public static SettingLine About(AppStarted app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return About(app.Options.Version, () => new AboutPage(app));
    }

    /// <summary>The same with a page of your own, for example one that names the version of a worker program too.</summary>
    /// <param name="page">Makes the page when somebody opens it for the first time.</param>
    public static SettingLine About(string version, Func<AboutPage> page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(page);
        SidePanel? about = null;
        SettingLine? line = null;
        var open = new Command(Lang.Say("about.title"), () =>
        {
            if (Window.GetWindow(line) is not AppShell shell) return;
            about ??= new SidePanel { Title = Lang.Say("about.title"), Body = page() };
            about.Previous = shell.Panel;
            shell.Open(about);
        });
        return line = new SettingLine("information", Lang.Say("about.line", version), Lang.Say("about.more"), open.Button());
    }
}

/// <summary>One setting: symbol, title, explanation and its control at the end. In a narrow panel a wide control stands below the words.</summary>
public sealed class SettingLine : Border
{
    private readonly PanelLine line;
    private readonly TextBlock note = Words.Small("");
    private string later = "", problem = "";
    private bool byHand, differs;

    /// <summary>A line with any control. Switch and Choose are ready.</summary>
    public SettingLine(string glyph, string title, string detail, FrameworkElement control)
    {
        ArgumentNullException.ThrowIfNull(control);
        Control = control;
        line = new PanelLine(glyph, title, detail, control) { Padding = default };
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = default;
        foreach (var button in (control is Cluster several ? several.Children : (System.Collections.IEnumerable)new[] { control }).OfType<Button>()) Accessibility.BelongsTo(button, title);
        if (AutomationProperties.GetName(control).Length == 0 && control is not Button) AutomationProperties.SetName(control, title);
        Child = new StackPanel { Children = { line, new Slot(Glyph.Length > 0 ? 30 : 0, 0, 0, 0) { Child = note } } };
        Padding = new Thickness(14, 10, 12, 10);
        SetResourceReference(BorderBrushProperty, "border");
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        Tell();
    }

    public FrameworkElement Control { get; }
    public string Glyph => line.Glyph;
    public string Title => line.Title;

    /// <summary>What the setting does, in one short sentence. Empty shows none.</summary>
    public string Detail
    {
        get => line.Detail;
        set
        {
            line.Detail = value ?? "";
            if (Control is not Button) AutomationProperties.SetHelpText(Control, line.Detail);
        }
    }

    /// <summary>When a change counts, for example "Counts after the next start". It shows once the value is another one than at first.</summary>
    public string Later
    {
        get => later;
        set
        {
            later = value ?? "";
            Tell();
        }
    }

    /// <summary>Say "Set by hand", for a value that the application would otherwise choose itself.</summary>
    public bool IsByHand
    {
        get => byHand;
        set
        {
            byHand = value;
            Tell();
        }
    }

    /// <summary>Goes back to the usual value and returns what undoes that, or null when it had it already. Null when Reset leaves this line alone.</summary>
    public Func<Action?>? Reset { get; set; }

    /// <summary>The person chose another value, or Reset did, and it counts now or was refused.</summary>
    public event Action? Changed;

    /// <summary>The person chose another value here, in this moment.</summary>
    internal event Action? Chosen;

    /// <summary>The line asked again what counts, because it came into view or the person came back from another program.</summary>
    internal event Action? Asked;

    /// <summary>A switch. It applies when it is pressed.</summary>
    /// <param name="get">The value now. It is asked again whenever the line comes into view and when the person comes back from another program.</param>
    /// <param name="usual">The value that Reset brings back.</param>
    public static SettingLine Switch(string glyph, string title, string detail, Func<bool> get, Action<bool> set, bool usual = false) =>
        Switch(glyph, title, detail, get, KeptValue.AtOnce(set), usual);

    /// <summary>
    /// The same for a change that takes a moment or can be refused, for example by Windows. A ring turns in place of the symbol, and the switch stays as it was pressed until the task ends.
    /// The message of an exception then stands in the line, and the switch goes back. After an <see cref="OperationCanceledException"/> it goes back without a word, because the person decided that.
    /// </summary>
    public static SettingLine Switch(string glyph, string title, string detail, Func<bool> get, Func<bool, Task> set, bool usual = false)
    {
        var box = new CheckBox();
        box.SetResourceReference(StyleProperty, "Switch");
        return new SettingLine(glyph, title, detail, box).Keep(get, set, usual, value => box.IsChecked = value, changed =>
        {
            // Not the click: a screen reader turns the switch without one.
            box.Checked += (_, _) => changed(true);
            box.Unchecked += (_, _) => changed(false);
        });
    }

    /// <summary>One of several values, in a list that opens.</summary>
    public static SettingLine Choose<T>(string glyph, string title, string detail, Func<T> get, Action<T> set, T usual, params (T Value, string Words)[] choices) =>
        Choose(glyph, title, detail, get, KeptValue.AtOnce(set), usual, choices);

    /// <summary>The same for a change that takes a moment or can be refused, as with <see cref="Switch(string, string, string, Func{bool}, Func{bool, Task}, bool)"/>.</summary>
    public static SettingLine Choose<T>(string glyph, string title, string detail, Func<T> get, Func<T, Task> set, T usual, params (T Value, string Words)[] choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var box = new ComboBox { MinWidth = 150, ItemsSource = choices.Select(choice => choice.Words).ToArray() };
        return new SettingLine(glyph, title, detail, box).Keep(get, set, usual,
            value => box.SelectedIndex = Array.FindIndex(choices, choice => Equals(choice.Value, value)),
            changed => box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedIndex >= 0) changed(choices[box.SelectedIndex].Value);
            });
    }

    internal SettingLine Keep<T>(Func<T> get, Action<T> set, T usual, Action<T> show, Action<Action<T>> listen) => Keep(get, KeptValue.AtOnce(set), usual, show, listen);

    /// <summary>Connect a control with its value, so it shows what counts, applies a choice and knows its way back.</summary>
    internal SettingLine Keep<T>(Func<T> get, Func<T, Task> set, T usual, Action<T> show, Action<Action<T>> listen)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        var value = new KeptValue<T>(get, set, show);
        value.Show();
        value.Chosen += () => Chosen?.Invoke();
        value.BusyChanged += () => IsBusy = value.IsBusy;
        value.Settled += () =>
        {
            (problem, differs) = (value.Problem, value.Differs);
            Tell();
            Changed?.Invoke();
        };
        listen(value.Choose);
        value.Follow(this, () => Asked?.Invoke());
        Reset = () =>
        {
            var before = value.Now;
            if (Equals(before, usual)) return null;
            value.Put(usual);
            return () => value.Put(before);
        };
        return this;
    }

    /// <summary>A change runs that takes a moment.</summary>
    private bool IsBusy
    {
        get;
        set
        {
            if (field == value) return;
            line.IsBusy = field = value;
            // The keyboard stays on the control, so it isn't switched off.
            Control.IsHitTestVisible = !value;
            if (value) AutomationProperties.SetItemStatus(Control, Lang.Say("button.busy"));
            else Control.ClearValue(AutomationProperties.ItemStatusProperty);
        }
    }

    private void Tell()
    {
        string next = problem.Length > 0 ? problem : string.Join(" · ", new[] { byHand ? Lang.Say("settings.byHand") : "", differs ? later : "" }.Where(text => text.Length > 0));
        note.SetResourceReference(TextBlock.ForegroundProperty, problem.Length > 0 ? "negative" : "text-muted");
        note.Visibility = next.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (note.Said() == next) return;
        note.Text = next;
        if (next.Length > 0) Accessibility.Announce(note);
    }
}

/// <summary>The colours of an application as round swatches. One of them is chosen, with the pointer, the arrows or Space.</summary>
internal sealed class AccentChoice : WrapPanel
{
    private static readonly Lazy<Dictionary<Accent, (Color Light, Color OnLight, Color Dark, Color OnDark)>> Colours = new(() =>
    {
        using var file = JsonDocument.Parse(Theme.Read("Values.json"));
        var accents = file.RootElement.GetProperty("accent");
        return Enum.GetValues<Accent>().ToDictionary(accent => accent, accent =>
        {
            var colours = accents.GetProperty(accent.ToString().ToLowerInvariant());
            Color Of(string name) => (Color)ColorConverter.ConvertFromString(colours.GetProperty(name).GetString()!);
            return (Of("light"), Of("on_light"), Of("dark"), Of("on_dark"));
        });
    });
    private readonly Swatch[] swatches;

    public AccentChoice()
    {
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        swatches = [.. Enum.GetValues<Accent>().Select(accent => new Swatch(accent))];
        foreach (var swatch in swatches)
        {
            swatch.Checked += (_, _) =>
            {
                foreach (var other in swatches) other.IsTabStop = other == swatch;
                Chosen?.Invoke(swatch.Accent);
            };
            Children.Add(swatch);
        }
        swatches[^1].Redrawn += () => Drawn?.Invoke();
    }

    public event Action<Accent>? Chosen;

    /// <summary>The colours around it changed, or another one was chosen.</summary>
    public event Action? Drawn;

    public static string NameOf(Accent accent) => Lang.Say("accent." + accent.ToString().ToLowerInvariant());

    public void Show(Accent accent)
    {
        foreach (var swatch in swatches) swatch.IsChecked = swatch.Accent == accent;
        Drawn?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = e.Key switch { Key.Left or Key.Up => -1, Key.Right or Key.Down => 1, _ => 0 }, now = Array.FindIndex(swatches, swatch => swatch.IsKeyboardFocused);
        if (step == 0 || now < 0) return;
        e.Handled = true;
        var next = swatches[(now + step + swatches.Length) % swatches.Length];
        next.Focus();
        next.IsChecked = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);

    /// <summary>It draws itself, because its colour is a value of its own and not one of the current look.</summary>
    private sealed class Swatch : RadioButton
    {
        private const double Round = 24;

        public Swatch(Accent accent)
        {
            Accent = accent;
            OverridesDefaultStyle = true;
            (Width, Height, Margin, Padding, IsTabStop) = (32, 32, default, default, false);
            Cursor = Cursors.Hand;
            SetResourceReference(BackgroundProperty, "canvas");
            SetResourceReference(BorderBrushProperty, "text");
            SetResourceReference(FocusVisualStyleProperty, "JsyKeyboardFocus");
            ToolTip = NameOf(accent);
            AutomationProperties.SetName(this, NameOf(accent));
        }

        public Accent Accent { get; }
        public event Action? Redrawn;

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != BackgroundProperty && e.Property != BorderBrushProperty && e.Property != IsCheckedProperty && e.Property != IsMouseOverProperty) return;
            InvalidateVisual();
            if (e.Property == BackgroundProperty) Redrawn?.Invoke();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var ground = (Background as SolidColorBrush)?.Color ?? default;
            bool dark = ground.R + ground.G + ground.B < 384;
            var (light, onLight, night, onNight) = Colours.Value[Accent];
            var middle = new Point(ActualWidth / 2, ActualHeight / 2);
            // The whole square takes the pointer.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            bool chosen = IsChecked == true;
            if (chosen || IsMouseOver) dc.DrawEllipse(null, new Pen(BorderBrush, chosen ? 2 : 1), middle, Round / 2 + 3, Round / 2 + 3);
            dc.DrawEllipse(new SolidColorBrush(dark ? night : light), null, middle, Round / 2, Round / 2);
            if (!chosen) return;
            var tick = new StreamGeometry();
            using (var path = tick.Open())
            {
                path.BeginFigure(new Point(middle.X - 5, middle.Y + .5), false, false);
                path.PolyLineTo([new Point(middle.X - 1.5, middle.Y + 4), new Point(middle.X + 5, middle.Y - 3.5)], true, true);
            }
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(dark ? onNight : onLight), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, tick);
        }
    }
}
