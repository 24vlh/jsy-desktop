using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// The texts of the help, one file for each subject and language: "Help/en/start.md". A subject has a title "# Title", headings "## Heading", paragraphs,
/// steps "1. Step", points "- Point", keys in backticks, **strong words** and links "[Words](subject)", "[Words](https://address)" or "[Words](file:law.pdf)" for a document in <see cref="Files"/>.
/// "&gt; Words" is a quiet line below a paragraph, for its source. "* 18 July 2001 | Title | Text" is a point of a timeline, and "*&gt; February 2027 | Title | Text" one that is still ahead.
/// "| Name | One | Other |" is a row of a table for comparing. Its first row has the names of the columns.
/// A subject with at least four headings lists them at its top.
/// </summary>
public sealed partial class HelpSubjects
{
    private const string Folder = "Help/";
    private readonly Dictionary<string, Dictionary<string, string>> texts = [];
    private readonly List<string> names = [];

    /// <param name="from">The assembly with the files as embedded resources. Without it that is the application.</param>
    public HelpSubjects(Assembly? from = null)
    {
        if ((from ?? Assembly.GetEntryAssembly()) is not { } files) return;
        foreach (string file in files.GetManifestResourceNames().Order(StringComparer.OrdinalIgnoreCase))
        {
            string[] parts = file.Replace('\\', '/').Split('/');
            if (parts is not [_, var language, var name] || !file.StartsWith(Folder, StringComparison.Ordinal)) continue;
            using var reader = new StreamReader(files.GetManifestResourceStream(file)!);
            Add(language, Number().Replace(Path.GetFileNameWithoutExtension(name), ""), reader.ReadToEnd());
        }
    }

    /// <summary>A number before the name, such as "2 keys.md", only orders the list.</summary>
    [GeneratedRegex(@"^\d+[ .-]+")] private static partial Regex Number();
    [GeneratedRegex(@"\]\(([^)]+)\)")] private static partial Regex Target();

    internal const string FileMark = "file:";
    /// <summary>Kinds that only show something. A program or a script never opens from a text.</summary>
    private static readonly string[] Kinds = [".pdf", ".txt", ".png", ".jpg"];

    /// <summary>
    /// The folder with documents that the application brings along, for example <c>Path.Combine(AppContext.BaseDirectory, "Laws")</c>. A link "[The law](file:law.pdf)" opens one of them.
    /// Only a PDF, a text or a picture that lies directly in this folder opens.
    /// </summary>
    public string Files { get; init; } = "";

    /// <summary>The whole path of a document, or null when there is none that may open.</summary>
    internal string? Document(string name)
    {
        if (Files.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Kinds.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) return null;
        var file = new FileInfo(Path.Combine(Path.GetFullPath(Files), name));
        // A link could lead anywhere.
        return file.Exists && file.LinkTarget is null ? file.FullName : null;
    }

    /// <summary>Add a subject by hand. The list keeps the order in which they come.</summary>
    public HelpSubjects Add(string language, string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (!texts.TryGetValue(language, out var own)) texts[language] = own = [];
        own[name] = text.ReplaceLineEndings("\n");
        if (!names.Contains(name)) names.Add(name);
        return this;
    }

    public IReadOnlyList<string> Names => names;

    /// <summary>The text in the language of the person, or in English while it has no translation. Null when there is no such subject.</summary>
    public string? Text(string name) => texts.GetValueOrDefault(Lang.Current)?.GetValueOrDefault(name) ?? texts.GetValueOrDefault("en")?.GetValueOrDefault(name) ??
        texts.Values.Select(own => own.GetValueOrDefault(name)).FirstOrDefault(text => text is not null);

    public string Title(string name) => (Text(name) ?? name).Split('\n')[0].TrimStart('#', ' ');

    /// <summary>For a test of the application: subjects that a language does not have, and links that lead nowhere, also to a document that is not in <see cref="Files"/>. Empty is good.</summary>
    public IReadOnlyList<string> Differences() =>
    [
        .. from language in texts.Keys from name in names where !texts[language].ContainsKey(name) select $"{language}: {name} is missing",
        .. from language in texts from subject in language.Value from Match link in Target().Matches(subject.Value)
           let target = link.Groups[1].Value where !target.Contains(':') && target != HelpPanel.Keyboard && !names.Contains(target)
           select $"{language.Key}: {subject.Key} leads to {target}",
        .. from language in texts from subject in language.Value from Match link in Target().Matches(subject.Value)
           let target = link.Groups[1].Value where target.StartsWith(FileMark, StringComparison.Ordinal) && Document(target[FileMark.Length..]) is null
           select $"{language.Key}: {subject.Key} has no document {target[FileMark.Length..]}"
    ];
}

/// <summary>
/// The help of an application beside its work. F1 opens the subject of the open task, and Back leads through the subjects that were read.
/// The search looks through all of them. The subject "keyboard" is made from the commands of the window.
/// </summary>
public sealed partial class HelpPanel : SidePanel
{
    /// <summary>The name of the subject with all shortcuts, for a link or an F1 of its own.</summary>
    public const string Keyboard = "keyboard";
    private readonly HelpSubjects subjects;
    private readonly Stack<string> read = [];
    private readonly SearchField search = new(Lang.Say("help.search"));
    private readonly Slot place = new();
    private readonly Region area = new();
    private readonly Command back, wide;
    private readonly Dictionary<AppPage, HelpPanel> others = [];
    private AppPage? home;
    private AppShell? shell;
    private string subject = "";

    public HelpPanel(HelpSubjects subjects)
    {
        this.subjects = subjects ?? throw new ArgumentNullException(nameof(subjects));
        Title = Lang.Say("help.title");
        back = new Command(Lang.Say("help.back"), Back, "arrowLeft", "Alt+Left");
        var all = new Command(Lang.Say("help.all"), () => Subject = "", "contents");
        wide = new Command(Lang.Say("help.wide"), Widen, "expand") { IsHidden = true };
        var row = new DockPanel();
        foreach (var button in (Button[])[back.SymbolButton(), all.SymbolButton()])
        {
            button.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(button);
        }
        var side = wide.SymbolButton();
        side.Margin = new Thickness(4, 0, 0, 0);
        DockPanel.SetDock(side, Dock.Right);
        row.Children.Add(side);
        search.Margin = new Thickness(4, 0, 0, 0);
        row.Children.Add(search);
        area.Child = place;
        area.Padding = new Thickness(0, 16, 0, 0);
        Body = new StackPanel { Children = { row, area } };
        search.TextChanged += (_, _) => Draw();
        Draw();
    }

    /// <summary>Connect F1 of the window with this help.</summary>
    public HelpPanel Follow(AppShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        shell.HelpRequested += subject => Show(shell, subject);
        return this;
    }

    /// <summary>Open a subject beside the page. A panel that is open stays as it is, and the arrow of the help leads back to it.</summary>
    /// <param name="subject">Empty shows the list of all subjects.</param>
    public void Show(AppShell shell, string subject = "")
    {
        ArgumentNullException.ThrowIfNull(shell);
        // Nobody would see it behind the page that locks the window.
        if (shell.Front is not null) return;
        // Every page keeps its open panel, so every page needs a help of its own that leads back to it.
        if (shell.Page is { } page && page != (home ??= page))
        {
            if (!others.TryGetValue(page, out var other)) others[page] = other = new HelpPanel(subjects) { home = page };
            other.Show(shell, subject);
            return;
        }
        if (this.shell != shell)
        {
            if (this.shell is { } before) before.Layout.IsNarrowChanged -= Fit;
            shell.Layout.IsNarrowChanged += Fit;
        }
        this.shell = shell;
        Fit(this, EventArgs.Empty);
        bool open = shell.Panel == this;
        if (!open)
        {
            for (var under = shell.Panel; under is not null; under = under.Previous) open |= under == this;
            if (!open) Previous = shell.Panel;
            // It was closed, so this is a new question.
            read.Clear();
            this.subject = Known(subject);
            search.Clear();
            Draw();
            Begin();
        }
        else Subject = subject;
        shell.Open(this);
    }

    /// <summary>A narrow window shows the help alone anyway.</summary>
    private void Fit(object? sender, EventArgs e) => wide.IsHidden = shell is not { Layout.IsNarrow: false };

    /// <summary>A long subject may have the whole window. Its lines stay as short as before, but a table gets its columns.</summary>
    private void Widen()
    {
        IsWide = !IsWide;
        (wide.Words, wide.Glyph) = IsWide ? (Lang.Say("help.beside"), "restoreDown") : (Lang.Say("help.wide"), "expand");
    }

    /// <summary>The subject that shows. Empty is the list of all subjects, and so is a name that does not exist.</summary>
    public string Subject
    {
        get => subject;
        set
        {
            string next = Known(value);
            if (next == subject && search.Text.Length == 0) return;
            if (next != subject) read.Push(subject);
            Go(next);
        }
    }

    private string Known(string? name) => name is { Length: > 0 } && (name == Keyboard || subjects.Text(name) is not null) ? name : "";

    private void Back()
    {
        if (search.Text.Length > 0) Go(subject);
        else if (read.TryPop(out string? before)) Go(before);
    }

    private void Go(string next)
    {
        bool held = Accessibility.Holds(this);
        subject = next;
        search.Clear();
        Draw();
        // A screen reader reads the title, and Tab goes on with the links of the subject. The buttons above it lead back.
        Accessibility.Open((FrameworkElement)Body!, held ? () => Accessibility.Rest(area) : null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && (back.Fits(e) || e.Key == Key.BrowserBack))
        {
            e.Handled = true;
            Back();
        }
        base.OnKeyDown(e);
    }

    private void Draw()
    {
        string asked = search.Text.Trim();
        back.Off = read.Count > 0 || asked.Length > 0 ? null : Lang.Say("help.first");
        var (title, content) = asked.Length > 0 ? (Lang.Say("help.found"), Found(asked)) : subject.Length == 0 ? (Lang.Say("help.all"), All())
            : subject == Keyboard ? (Lang.Say("help.keyboard"), Keys()) : (subjects.Title(subject), Page(subjects.Text(subject)!));
        AutomationProperties.SetName(area, title);
        place.Child = new StackPanel { Children = { new Slot(0, 0, 0, 8) { Child = Words.Heading(title) }, content } };
    }

    private IEnumerable<string> Everything => subjects.Names.Where(name => name != Keyboard).Append(Keyboard);
    private string TitleOf(string name) => name == Keyboard ? Lang.Say("help.keyboard") : subjects.Title(name);

    private LineButton Line(string name, string detail = "")
    {
        var line = new LineButton(name == Keyboard ? "keyboard" : "article", TitleOf(name), detail);
        line.Click += (_, _) => Subject = name;
        return line;
    }

    private UIElement All() => new Stack([.. Everything.Select(name => Line(name))]);

    /// <summary>Subjects with the words in the title come first. Below each stands the line in which they were found.</summary>
    private UIElement Found(string asked)
    {
        string[] parts = asked.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Has(string text) => parts.All(part => Lang.Culture.CompareInfo.IndexOf(text, part, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);
        var found = Everything.Select(name => (Name: name, Lines: name == Keyboard ? [.. Shortcuts().SelectMany(group => group.Keys).Select(key => $"{key.Words} · {key.Keys}")] : (subjects.Text(name) ?? "").Split('\n')[1..].Where(line => !Ruler().IsMatch(line)).Select(Plain).Where(line => line.Length > 0).ToArray()))
            .Where(item => Has(TitleOf(item.Name) + " " + string.Join(' ', item.Lines)))
            .OrderBy(item => Has(TitleOf(item.Name)) ? 0 : 1).ToArray();
        if (found.Length == 0) return Words.Body(Lang.Say("help.none", asked), muted: true);
        return new Stack([.. found.Select(item => Line(item.Name, item.Lines.FirstOrDefault(Has) ?? item.Lines.FirstOrDefault() ?? ""))]);
    }

    private static string Plain(string line) => string.Join(" · ", Cells(Marks().Replace(Sign().Replace(line, ""), match => match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value)).Where(cell => cell.Length > 0));

    private static string[] Cells(string line) => [.. line.Trim().Trim('|').Split('|', StringSplitOptions.TrimEntries)];

    [GeneratedRegex(@"\*\*(.+?)\*\*|`(.+?)`|\[(.+?)\]\((.+?)\)")] private static partial Regex Marks();
    [GeneratedRegex(@"^(#+|-|>|\*>?|\d+\.)\s+")] private static partial Regex Sign();
    /// <summary>The line of dashes below the names of the columns. Other programs need it to see a table.</summary>
    [GeneratedRegex(@"^\s*\|[\s|:-]+$")] private static partial Regex Ruler();

    private UIElement Page(string text)
    {
        var parts = new StackPanel();
        List<TextBlock> headings = [];
        void Put(UIElement part, double above) => parts.Children.Add(new Slot(0, parts.Children.Count == 0 ? 0 : above, 0, 0) { Child = part });
        // Lines that follow each other without a sign of their own are one paragraph.
        var lines = new List<string>();
        foreach (string line in text.Split('\n')[1..].Select(line => line.Trim()).Where(line => !Ruler().IsMatch(line)))
            if (line.Length > 0 && !IsRow(line) && !Sign().IsMatch(line) && lines is [.., { Length: > 0 } above] && !above.StartsWith('#') && !IsRow(above)) lines[^1] = above + " " + line;
            else lines.Add(line);
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Length == 0) continue;
            string words = Sign().Replace(line, "");
            // The rows of a table and the points of a timeline belong together, also with an empty line between them.
            string[] Together(Func<string, bool> same)
            {
                var all = new List<string>();
                for (; i < lines.Count && (lines[i].Length == 0 || same(lines[i])); i++) if (lines[i].Length > 0) all.Add(lines[i]);
                i--;
                return [.. all];
            }
            if (line.StartsWith('#'))
            {
                headings.Add(Words.Section(Plain(line)));
                Put(headings[^1], 24);
            }
            else if (IsRow(line)) Put(new HelpTable([.. Together(IsRow).Select(Cells)], Cell, Plain), 10);
            else if (IsMoment(line)) Put(new Timeline([.. Together(IsMoment).Select(Moment)]), 4);
            else if (line.StartsWith('>')) Put(Text(words, Words.Small("")), 2);
            else if (char.IsAsciiDigit(line[0]) && Sign().IsMatch(line)) Put(Instructions.Numbered(int.Parse(line[..line.IndexOf('.')]), Text(words)), 10);
            else if (line.StartsWith("- ")) Put(Point(Text(words)), 4);
            else Put(Text(words), 10);
        }
        if (headings.Count >= 4) parts.Children.Insert(0, new Slot(0, 0, 0, 16) { Child = Contents(headings, parts) });
        return parts;
    }

    private static bool IsRow(string line) => line.StartsWith('|');
    private static bool IsMoment(string line) => line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("*> ", StringComparison.Ordinal);

    private TextBlock Cell(string words, bool strong)
    {
        var cell = Text(words);
        if (strong) cell.FontWeight = FontWeights.SemiBold;
        return cell;
    }

    /// <summary>A point of a timeline: when, what, and a text with its links.</summary>
    private TimelinePoint Moment(string line)
    {
        string[] cells = Cells(Sign().Replace(line, ""));
        return new TimelinePoint(State.Normal, Plain(cells.ElementAtOrDefault(1) is { Length: > 0 } title ? title : cells[0]), cells.Length > 1 ? Plain(cells[0]) : "")
        {
            IsAhead = line.StartsWith("*>", StringComparison.Ordinal), More = cells.ElementAtOrDefault(2) is { Length: > 0 } words ? Text(words, Words.Small("")) : null
        };
    }

    /// <summary>The headings of a long subject. A press shows one from its top, and the keyboard goes along.</summary>
    private static UIElement Contents(List<TextBlock> headings, FrameworkElement subject)
    {
        var list = new StackPanel { Children = { Words.Small(Lang.Say("help.contents")) } };
        foreach (var heading in headings)
        {
            var link = RunningText.Link(heading.Said());
            link.Click += (_, _) =>
            {
                Accessibility.Rest(heading);
                // With the text below it, so the heading comes to the top.
                Accessibility.Show(heading, subject);
            };
            var line = Words.Body("");
            line.Inlines.Add(link);
            line.Margin = new Thickness(0, 4, 0, 0);
            list.Children.Add(line);
        }
        return list;
    }

    private static DockPanel Point(UIElement words)
    {
        var dot = Words.Body("•", muted: true);
        dot.Margin = new Thickness(4, 0, 10, 0);
        AutomationProperties.SetName(dot, " ");
        DockPanel.SetDock(dot, Dock.Left);
        return new DockPanel { Children = { dot, words } };
    }

    /// <summary>A line with its strong words, keys and links.</summary>
    private TextBlock Text(string line, TextBlock? text = null)
    {
        text ??= Words.Body("");
        int from = 0;
        foreach (Match mark in Marks().Matches(line))
        {
            text.Inlines.Add(new Run(RunningText.Hold(line[from..mark.Index])));
            from = mark.Index + mark.Length;
            if (mark.Groups[1].Success) text.Inlines.Add(new Run(RunningText.Hold(mark.Groups[1].Value)) { FontWeight = FontWeights.SemiBold });
            else if (mark.Groups[2].Success) text.Inlines.Add(new InlineUIContainer(Caps(mark.Groups[2].Value)) { BaselineAlignment = BaselineAlignment.Center });
            else text.Inlines.Add(Link(mark.Groups[3].Value, mark.Groups[4].Value));
        }
        text.Inlines.Add(new Run(RunningText.Hold(line[from..])));
        // The pictures of keys are no text for a screen reader.
        AutomationProperties.SetName(text, Plain(line));
        return text;
    }

    private Hyperlink Link(string words, string target)
    {
        var link = RunningText.Link(words);
        link.Click += (_, _) =>
        {
            if (!target.Contains(':')) Subject = target;
            else if (target.StartsWith(HelpSubjects.FileMark, StringComparison.Ordinal)) _ = new Command(words, () => OpenDocument(target[HelpSubjects.FileMark.Length..])).Run(this);
            // Nothing else may start from a text.
            else if (Outside.IsLink(target)) _ = new Command(words, () => Outside.Link(target)).Run(this);
        };
        if (target.Contains(':')) link.ToolTip = target.StartsWith(HelpSubjects.FileMark, StringComparison.Ordinal) ? Lang.Say("help.file.open", target[HelpSubjects.FileMark.Length..]) : target;
        return link;
    }

    private async Task OpenDocument(string name)
    {
        const string about = "document";
        Notices.Clear(about);
        if (subjects.Document(name) is not { } file)
        {
            Notices.Tell(Outcome.Failure, Lang.Say("help.file.gone", name), subject: about);
            return;
        }
        try { await Outside.Document(file); }
        catch (NotSupportedException problem)
        {
            Notices.Tell(Outcome.Warning, problem.Message, new Command(Lang.Say("help.file.folder"), () => Outside.Mark(file)), subject: about);
        }
    }

    /// <summary>A shortcut as keys, for example Ctrl and N. Other words in backticks get the same box.</summary>
    private static StackPanel Caps(string keys)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        // "Ctrl++" ends with the plus key.
        foreach (string key in keys.Contains(' ') ? [keys] : keys.TrimEnd('+').Split('+').Concat(keys.EndsWith("++", StringComparison.Ordinal) ? ["+"] : (string[])[]))
        {
            var words = Words.Small(key, muted: false);
            words.TextAlignment = TextAlignment.Center;
            row.Children.Add(new SmallLabel(words) { Margin = new Thickness(row.Children.Count == 0 ? 0 : 3, 1, 0, 1), MinWidth = 24 });
        }
        return row;
    }

    private IEnumerable<(string Name, (string Words, string Keys)[] Keys)> Shortcuts()
    {
        var window = shell ?? AppShell.Current;
        (string, string)[] Of(IEnumerable<Command>? commands) => [.. (commands ?? []).Where(command => command.Keys.Length > 0 && !command.IsHidden).Select(command => (command.Words, command.Keys))];
        if (Of(window?.Page?.Commands) is { Length: > 0 } page) yield return (window!.Page!.Name, page);
        if (Of(window?.Commands) is { Length: > 0 } all) yield return (Lang.Say("help.keys.window"), all);
        yield return (Lang.Say("help.keys.always"),
        [
            (Lang.Say("help.keys.commands"), "Ctrl+Shift+P"), (Lang.Say("help.keys.search"), "Ctrl+K"), (Lang.Say("help.keys.help"), "F1"), (Lang.Say("help.keys.refresh"), "F5"),
            (Lang.Say("help.keys.next"), "F6"), (Lang.Say("help.keys.page"), "Ctrl+1"), (Lang.Say("help.keys.close"), "Esc")
        ]);
    }

    private UIElement Keys()
    {
        var parts = new StackPanel();
        foreach (var (name, keys) in Shortcuts())
        {
            parts.Children.Add(new Slot(0, parts.Children.Count == 0 ? 0 : 16, 0, 4) { Child = Words.Section(name) });
            foreach (var (words, key) in keys)
            {
                var row = new Region { Child = new Ends(Words.Body(words), Caps(key)), Padding = new Thickness(0, 5, 0, 5) };
                AutomationProperties.SetName(row, $"{words} · {key}");
                parts.Children.Add(row);
            }
        }
        return parts;
    }
}
