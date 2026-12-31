using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>A person waits for the first window. It gets ready only what it shows.</summary>
internal static partial class LiveChecks
{
    private const string First = "--first", Three = "--three-languages", Two = "--two-languages", One = "--one-language";

    /// <summary>WPF tells nobody which style of Windows a part took.</summary>
    private static readonly PropertyInfo ThemeStyle = typeof(FrameworkElement).GetProperty("ThemeStyle", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static string WordsFor(string[] arguments) => arguments.Contains(TakesWords) ? """{"job.retry": {"en": "Once more", "ro": "Din nou", "de": "Noch einmal"}, "hello": {"en": "Hello", "ro": "Salut"}}""" : arguments.Contains(Three) ? """{"hello": {"en": "Hello", "ro": "Salut", "de": "Hallo"}}""" : arguments.Contains(Two) ? """{"hello": {"en": "Hello", "ro": "Salut"}}""" : arguments.Contains(One) ? """{"hello": {"en": "Hello"}}""" : "";

    private static bool IsLook(string? name) => name is not null && name.StartsWith("PresentationFramework.", StringComparison.Ordinal) && !name.EndsWith(".resources", StringComparison.Ordinal);

    /// <summary>Write down how the program came to the looks of Windows. The part that asked for them can be gone afterwards or lie outside the window.</summary>
    private static void TellWhoReadsLooks(string folder) => AppDomain.CurrentDomain.AssemblyLoad += (_, read) =>
    {
        if (IsLook(read.LoadedAssembly.GetName().Name)) File.AppendAllText(Path.Combine(folder, "way"), Environment.StackTrace + Environment.NewLine);
    };

    /// <summary>What the first page of an application usually has: tabs, tools, a list with links, states, ticks and menus, and commands in the header.</summary>
    private static void FirstPage(AppStarted started, AppShell shell, string folder)
    {
        shell.Header.Keys = new KeyButton(new KeyTime(), new Command("Unlock", () => { }));
        shell.Header.SetCommands(new Command("Settings", () => { }, "settings"), new Command("Help", () => { }, "help"));
        var list = new RecordList<string>("Folders", name => name, name => name) { CanTick = true };
        list.AddColumn("Folder", _ => new RecordTitle("folder"), (cell, name) =>
        {
            (cell.Title, cell.Mark) = (name, "Default");
            cell.SetLink(@"D:\Work", () => { }, "Open the folder");
        }).SortBy(name => name);
        list.AddColumn("Backup", _ => new RowState(), (cell, _) => (cell.State, cell.Label) = (State.Active, "Saved"));
        list.AddMenu(_ => "More", _ => (IEnumerable<Command?>)[new Command("Open", () => { })]);
        list.SetItems(["Letters", "Photos", "Projects"]);
        var tools = new Ends(new SearchField("Find a folder"), new Command("Add a folder…", () => { }, "newFolder").Button(Jsy.Desktop.Look.Main));
        shell.AddPage("Folders", () => new ListPage(list) { Tools = tools, Selection = list.SelectionBar(count => $"{count} selected", new Command("Back up", () => { })) });
        shell.AddPage("History", () => new ListPage(new Stack(Words.Section("History"))));
        shell.Page = shell.Pages[1];
        // The marks above the texts, the words of a hint and everything else that waits for a quiet moment has had its turn.
        shell.ContentRendered += (_, _) => shell.Dispatcher.BeginInvoke(() =>
        {
            File.WriteAllLines(Path.Combine(folder, "read"), AppDomain.CurrentDomain.GetAssemblies().Select(each => each.GetName().Name ?? ""));
            File.WriteAllLines(Path.Combine(folder, "borrowed"), Parts<Control>(shell).Where(part => ThemeStyle.GetValue(part) is not null).Select(part => $"{part.GetType().Name} in {(part.TemplatedParent ?? part.Parent)?.GetType().Name}").Distinct());
            var lines = LinesOf(new SettingsPage(started).AddAppearance(SettingsPage.Compact(started))).ToArray();
            File.WriteAllLines(Path.Combine(folder, "read by settings"), AppDomain.CurrentDomain.GetAssemblies().Select(each => each.GetName().Name ?? ""));
            // What a person opens later comes as fast.
            var later = new Button { Content = "Later" };
            ContextHelp.Set(later, "What the button does.");
            shell.Show(new SidePanel { Title = "Server", Body = new Stack(new Picker<int>("Choose a server") { Options = [new Option<int>(1, "server 1")] }, later) });
            shell.UpdateLayout();
            CommandSearch.Open(shell);
            shell.UpdateLayout();
            File.WriteAllLines(Path.Combine(folder, "read later"), AppDomain.CurrentDomain.GetAssemblies().Select(each => each.GetName().Name ?? ""));
            File.WriteAllLines(Path.Combine(folder, "settings"), lines.Select(line => line.Title));
            // The first choice is the language of Windows.
            File.WriteAllLines(Path.Combine(folder, "languages"), lines.Where(line => line.Title == Lang.Say("settings.language")).SelectMany(line => ((ComboBox)line.Control).ItemsSource.Cast<string>().Skip(1)));
            shell.Quit();
        }, DispatcherPriority.ApplicationIdle);
    }

    private static IEnumerable<SettingLine> LinesOf(DependencyObject part) =>
        LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>().SelectMany(child => child is SettingLine line ? [line] : LinesOf(child));

    /// <summary>Every application has the same section. One that speaks a single language offers no other, and never mixes it with the words of the library in another one.</summary>
    private static void OwnLanguages() => InAFolder((folder, begin) =>
    {
        foreach (var (words, expected, languages) in ((string, string, string)[])[(One, "Look, Colour, Text size, Compact", ""), (Three, "Look, Colour, Text size, Compact, Language", "English, Română, Deutsch")])
        {
            var program = begin([First, words]);
            Check(program.WaitForExit(30_000) && program.ExitCode == 0, "The program did not end.");
            Equal(expected, string.Join(", ", File.ReadAllLines(Path.Combine(folder.FullName, "settings"))), $"The section is wrong with {words}.");
            Equal(languages, string.Join(", ", File.ReadAllLines(Path.Combine(folder.FullName, "languages"))), $"The languages are wrong with {words}. The library does not speak each of them itself.");
        }
        Throws<InvalidOperationException>(() => new SettingsPage().AddAppearance(), "The section needs the application whose look it changes.");
    });

    private static void FirstWindow() => InAFolder((folder, begin) =>
    {
        string cache = Path.Combine(folder.FullName, "start.cache"), read = Path.Combine(folder.FullName, "read");
        void Starts(string how)
        {
            File.Delete(read);
            var program = begin([First]);
            Check(program.WaitForExit(30_000) && program.ExitCode == 0 && File.Exists(read), $"The program did not start {how}.");
        }
        Starts("for the first time");
        string[] looks = [.. File.ReadAllLines(read).Where(IsLook)];
        string way = Path.Combine(folder.FullName, "way");
        Check(looks.Length == 0, $"The first window read the looks of Windows and shows none of them: {string.Join(", ", looks)}. These parts have one: {string.Join(", ", File.ReadAllLines(Path.Combine(folder.FullName, "borrowed")))}. The way to them: {(File.Exists(way) ? string.Join(" < ", File.ReadAllLines(way).Select(line => line.Trim())) : "unknown")}");
        Check(!File.ReadAllLines(Path.Combine(folder.FullName, "read by settings")).Any(IsLook), $"The settings read the looks of Windows. The way to them: {(File.Exists(way) ? string.Join(" < ", File.ReadAllLines(way).Select(line => line.Trim())) : "unknown")}");
        Check(!File.ReadAllLines(Path.Combine(folder.FullName, "read later")).Any(IsLook), $"A panel, an explanation, a list to choose from or the search for commands read the looks of Windows. The way to them: {(File.Exists(way) ? string.Join(" < ", File.ReadAllLines(way).Select(line => line.Trim())) : "unknown")}");
        Check(new FileInfo(cache) is { Exists: true, Length: > 1000 }, "The first start should write down what the next one can make ready.");
        Starts("with what the last start wrote down");
        File.WriteAllText(cache, "broken");
        Starts("with a broken file");
        Check(new FileInfo(cache).Length > 1000, "A broken file should be written again.");
        var quiet = begin([AppStart.Quietly]);
        var before = File.GetLastWriteTimeUtc(cache);
        HasStarted(folder);
        Thread.Sleep(500);
        Equal(before, File.GetLastWriteTimeUtc(cache), "A start without a window should leave the file as it is.");
        quiet.Kill();
    });

    /// <summary>
    /// The styles take the place of the looks of Windows. What a look said about the keyboard, touch, scrolling or dropping has to stand in the style.
    /// The template draws the rest or has no use for it, and the pictures would show a difference.
    /// </summary>
    private static void OwnLooks()
    {
        string[] drawn = ["Background", "Foreground", "BorderBrush", "BorderThickness", "Padding", "HorizontalContentAlignment", "VerticalContentAlignment", "Template", "SnapsToDevicePixels", "HasDropShadow", "IsSharedSizeScope"];
        var resources = Theme.Resources();
        int seen = 0;
        var wrong = new List<string>();
        foreach (object key in resources.Keys)
        {
            if (resources[key] is not Style { TargetType: var type } style || !typeof(Control).IsAssignableFrom(type) || type.IsAbstract || type == typeof(Control) || typeof(Window).IsAssignableFrom(type)
                || type.GetConstructor(Type.EmptyTypes) is null) continue;
            var part = (Control)Activator.CreateInstance(type)!;
            part.BeginInit();
            part.Style = style;
            part.EndInit();
            // Without a template of its own a style only colours what Windows draws.
            if (From(part, Control.TemplateProperty) is not (BaseValueSource.Style or BaseValueSource.StyleTrigger) || key is Type and { Name: nameof(RichTextBox) }) continue;
            seen++;
            if (!part.OverridesDefaultStyle) wrong.Add($"{Name(key)} still reads the look of Windows");
            part.OverridesDefaultStyle = false;
            // What a look does only in some state. A state of the template is drawn by the template.
            var ours = Changes(style).ToHashSet();
            wrong.AddRange(Changes((Style?)ThemeStyle.GetValue(part)).Except(ours).Where(each => !drawn.Contains(each.Set.Name)).Select(each => $"{Name(key)}: {each.Set.Name} does not change when {each.When}"));
            var said = Properties(type).Where(each => From(part, each) is BaseValueSource.DefaultStyle or BaseValueSource.DefaultStyleTrigger).ToDictionary(each => each, part.GetValue);
            part.OverridesDefaultStyle = true;
            wrong.AddRange(said.Where(each => !drawn.Contains(each.Key.Name) && !(each.Key == FrameworkElement.FocusVisualStyleProperty && !part.Focusable) && !Equals(each.Value, part.GetValue(each.Key)))
                .Select(each => $"{Name(key)}: {each.Key.Name} is {part.GetValue(each.Key) ?? "nothing"} and was {each.Value ?? "nothing"}"));
        }
        Check(seen > 40, $"Only {seen} styles were compared.");
        Check(wrong.Count == 0, string.Join(". ", wrong) + ".");

        static IEnumerable<(string When, DependencyProperty Set)> Changes(Style? style)
        {
            for (; style is not null; style = style.BasedOn)
                foreach (var trigger in style.Triggers)
                {
                    var (when, setters) = trigger switch
                    {
                        Trigger one => ($"{one.Property.Name} is {one.Value}", one.Setters),
                        MultiTrigger many => (string.Join(" and ", many.Conditions.Select(each => $"{each.Property.Name} is {each.Value}").Order()), many.Setters),
                        _ => ("", [])
                    };
                    foreach (var setter in setters.OfType<Setter>().Where(setter => string.IsNullOrEmpty(setter.TargetName))) yield return (when, setter.Property);
                }
        }
        static string Name(object key) => key is Type type ? type.Name : key.ToString() ?? "";
        static BaseValueSource From(DependencyObject part, DependencyProperty property) => DependencyPropertyHelper.GetValueSource(part, property).BaseValueSource;
        // Those of the control, and those that others can have on it.
        static IEnumerable<DependencyProperty> Properties(Type? type)
        {
            var from = new List<Type> { typeof(ScrollViewer), typeof(Stylus), typeof(KeyboardNavigation), typeof(RenderOptions), typeof(TextOptions), typeof(VirtualizingPanel), typeof(Grid), typeof(ToolTipService) };
            for (; type is not null; type = type.BaseType) from.Add(type);
            return from.Distinct().SelectMany(each => each.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)).Where(field => field.FieldType == typeof(DependencyProperty))
                .Select(field => (DependencyProperty)field.GetValue(null)!).Distinct();
        }
    }

    /// <summary>Each new column changes the line above the list. Several of them came one after the other and made it anew every time.</summary>
    private static void NamesMadeOnce()
    {
        var list = new RecordList<string>("Names", name => name, name => name) { CanTick = true };
        for (int i = 0; i < 4; i++) list.AddText($"Column {i}", name => name).SortBy(name => name);
        Equal(0, Parts<Button>(list).Count(), "Nobody sees the names yet.");
        list.SetItems(["One", "Two"]);
        using var window = new Fixture(list);
        var names = Parts<Button>(list).Where(button => button.IsVisible).ToArray();
        Equal(4, names.Length, "Every column should have its name.");
        names[1].Focus();
        list.AddText("One more", name => name);
        // A name is a new button now, and its words are there after the layout.
        window.Render();
        Check(Keyboard.FocusedElement is Button { IsVisible: true } held && Parts<TextBlock>(held).Any(text => text.Text == "Column 1"),
            $"The keyboard should stay on the name of its column, not on {Keyboard.FocusedElement} with \"{string.Join(", ", Keyboard.FocusedElement is Button now ? Parts<TextBlock>(now).Select(text => text.Text) : [])}\".");
        Check(Parts<TextBlock>(list).Any(text => text.IsVisible && text.Text == "One more"), "The name of the new column is missing.");
    }
}
