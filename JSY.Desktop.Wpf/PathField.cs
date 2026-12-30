using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A label, a field for a path and a button that opens the window of Windows, beside the field or below it in a narrow place.
/// A path can be typed, pasted, dropped or picked with the button or F4. The field says at once what is wrong with it and what is needed:
/// missing, already there, no right to write, too little room, the wrong kind, or a drive that is gone.
/// It looks away from the thread of the window and waits a few seconds at most, so a dead network drive never stops the window.
/// With <see cref="KeepsEarlier"/> it also shows the choice before the present one and brings it back with one press.
/// </summary>
public sealed class PathField : Grid
{
    private readonly FieldNote note;
    private readonly PathMode? mode;
    private readonly string purpose = "";
    private readonly DispatcherTimer pause = Clocks.New();
    private CancellationTokenSource? looking;
    private Task<bool>? answer;
    private bool chosen, putting;
    private IReadOnlyList<TakenFile> contents = [];
    private long needs;
    private string help = "";
    // The last choice that was good, and the good one before it.
    private Choice? last, before;
    private EarlierLine? line;
    private bool keeps, typed;

    public TextBox Editor { get; }
    public Button Browse { get; }

    /// <summary>One line below the field. Empty shows none.</summary>
    public string Help { get => help; set => note.Help = help = value ?? ""; }

    /// <summary>What is wrong and how to correct it. It takes the place of the help. Empty when all is well.</summary>
    public string Error { get => note.Error; set => note.Error = value; }

    /// <summary>What was found, with a green sign in place of the help, for example "412 GB free". An error wins, and a change of the path removes it.</summary>
    public string Good { get => note.Good; set => note.Good = value; }

    /// <summary>A field that chooses and checks by itself.</summary>
    /// <param name="label">The visible name. An underscore marks the letter that reaches the field with Alt.</param>
    /// <param name="purpose">A short word of your own. The window opens where the person was the last time for this purpose.</param>
    /// <param name="kind">Which files are meant. Without it every file is.</param>
    public PathField(string label, PathMode mode, string purpose, FileKind? kind = null) : this(new TextBox(), label, null, null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        (this.mode, this.purpose, Kind) = (mode, purpose, kind);
        pause.Tick += (_, _) => Look();
        AllowDrop = true;
        PreviewDragEnter += Over;
        PreviewDragOver += Over;
        PreviewDragLeave += (_, _) => Hold(false);
        PreviewDrop += Take;
        Window? window = null;
        Loaded += (_, _) =>
        {
            if (window is null && (window = Window.GetWindow(this)) is not null) window.Activated += Again;
        };
        Unloaded += (_, _) =>
        {
            if (window is not null) window.Activated -= Again;
            window = null;
            // What was typed last is still checked when somebody asks for it.
            pause.Stop();
        };
    }

    /// <summary>A field whose check and window belong to the application.</summary>
    /// <param name="label">Visible name of this file or folder. An underscore marks the letter that reaches the field with Alt.</param>
    /// <param name="editor">Single-line host editor. Typing and picking use its normal TextChanged event.</param>
    /// <param name="choose">Show the picker for the current text. Return null on cancellation.</param>
    /// <param name="browseText">The words of the button. Without them it is "Browse…".</param>
    public PathField(string label, TextBox editor, Func<string, string?> choose, string? browseText = null)
        : this(editor, label, choose ?? throw new ArgumentNullException(nameof(choose)), browseText) { }

    private PathField(TextBox editor, string label, Func<string, string?>? choose, string? browseText)
    {
        browseText ??= Lang.Say("path.browse");
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(browseText);
        ArgumentNullException.ThrowIfNull(editor);
        Editor = editor;
        string name = label.Replace("__", "\n").Replace("_", "").Replace('\n', '_');
        var words = new AccessText { Text = RunningText.Hold(label), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, LineHeight = 24, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        var title = new Label { Content = words, Target = editor, Padding = new Thickness(0) };
        if (AutomationProperties.GetName(editor).Length == 0) AutomationProperties.SetName(editor, name);
        editor.Margin = new Thickness(0, 4, 0, 0);
        Margin = new Thickness(0, 0, 0, 14);
        Browse = new Button { Content = browseText, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(Browse, $"{browseText} {name}");
        AutomationProperties.SetAcceleratorKey(Browse, "F4");
        ContextHelp.Set(Browse, $"{browseText} {name} (F4)");

        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int i = 0; i < 5; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SetColumnSpan(title, 2);
        SetRow(editor, 1);
        Children.Add(title);
        Children.Add(editor);
        Children.Add(Browse);
        note = new FieldNote(editor);
        SetRow(note, 3);
        SetColumnSpan(note, 2);
        Children.Add(note);
        Accessibility.ShowsWhole(this);

        Place(below: false);

        void Pick()
        {
            string? selected = choose is null ? Ask() : choose(editor.Text);
            if (!string.IsNullOrWhiteSpace(selected)) Put(selected);
        }
        Browse.Click += (_, _) => Pick();
        editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F4 || Keyboard.Modifiers != ModifierKeys.None || !Browse.IsEnabled) return;
            e.Handled = true;
            if (!e.IsRepeat) Pick();
        };
        editor.LostKeyboardFocus += (_, _) =>
        {
            // Whoever leaves the field is done with typing.
            typed = false;
            if (pause.IsEnabled) Look();
            else if (mode is null ? Error.Length == 0 : IsGood) Settle();
        };
        editor.TextChanged += (_, _) =>
        {
            // Whoever changes the name means another file.
            if (!putting) contents = [];
            typed = editor.IsKeyboardFocused && !chosen;
            Good = "";
            ShowEarlier();
            if (mode is null) return;
            Error = "";
            note.Help = help;
            Again(Editor.IsKeyboardFocused && !chosen ? 700 : 1);
        };
    }

    private void Place(bool below)
    {
        SetColumnSpan(Editor, below ? 2 : 1);
        SetRow(Browse, below ? 2 : 1);
        SetColumn(Browse, below ? 0 : 1);
        SetColumnSpan(Browse, below ? 2 : 1);
        Browse.Margin = below ? new Thickness(0, 8, 0, 0) : new Thickness(8, 4, 0, 0);
    }

    /// <summary>In a narrow place the button stands below the field.</summary>
    protected override Size MeasureOverride(Size available)
    {
        Place(below: available.Width < 320);
        return base.MeasureOverride(available);
    }

    /// <summary>Which files are meant.</summary>
    public FileKind? Kind { get; }

    /// <summary>The name that a new file begins with, for example "Backup 2026-12-24.zip". It also completes a folder that was dropped.</summary>
    public string UsualName { get; set; } = "";

    /// <summary>The title of the window that chooses, for example "Choose a key".</summary>
    public string PickTitle { get; set; } = "";

    /// <summary>The folder gets new files, so the person needs the right to write there. A new file always does.</summary>
    public bool IsWritten { get; set; }

    /// <summary>
    /// The folder may be one that is not there yet, because the application makes it when the work begins. The field then says so in place of an error.
    /// Use it wherever the application itself proposes a folder, for example the first place for backups on a new computer.
    /// </summary>
    public bool MayBeNew { get; set; }

    /// <summary>A new file may take the place of an old one. The field then says so in place of an error.</summary>
    public bool MayReplace { get; set; }

    /// <summary>Nothing has to be entered here.</summary>
    public bool IsOptional { get; set; }

    /// <summary>
    /// The content is enough, so the field also takes attachments from a mail program, files from a browser and out of a ZIP folder. They have no path:
    /// then <see cref="Values"/> is empty and <see cref="Contents"/> has them. For files that exist already.
    /// </summary>
    public bool TakesContent { get; set; }

    /// <summary>The files with their content, wherever they came from. Empty while the field is empty.</summary>
    public IReadOnlyList<TakenFile> Contents => contents.Count > 0 ? contents : [.. Values.Select(TakenFile.At)];

    /// <summary>
    /// Show the choice before the present one below the field, with its whole path and "Bring back". So a person who took another file sees what they changed, and has the first one again with one press, without looking for it. A second press takes them back.
    /// Use it where a mistake is easy or costly: a backup to restore, a disk to attach, a document to sign. What somebody typed on the way to a path is no choice. A choice counts when it is good and picked, dropped or left.
    /// Files without a path stay in memory for as long as they can be brought back.
    /// </summary>
    public bool KeepsEarlier
    {
        get => keeps;
        set
        {
            keeps = value;
            if (value && (mode is null ? Error.Length == 0 : IsGood)) Settle();
            ShowEarlier();
        }
    }

    /// <summary>
    /// What "Bring back" would put into the field now. Set it to a choice from another day, for example the file that the last backup went to. This also turns <see cref="KeepsEarlier"/> on.
    /// An empty list forgets what was there before, for example when the work with it is done.
    /// </summary>
    public IReadOnlyList<string> Earlier
    {
        get => Offered is { Contents.Count: 0 } offered ? Read(offered.Text, mode == PathMode.Files) : [];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            before = value.Count == 0 ? null : new Choice(Write(value), []);
            if (before is null) last = null;
            KeepsEarlier = true;
        }
    }

    /// <summary>How many bytes will be written. Set it again when it changes, and the field compares it with the free room.</summary>
    public long Needs
    {
        get => needs;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (needs == value) return;
            needs = value;
            if (Values.Count > 0) Again(300);
        }
    }

    /// <summary>How long a drive may take to answer.</summary>
    public TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The path without quotes, with the names of Windows such as %USERPROFILE% filled in. Setting it checks it at once.</summary>
    public string Value
    {
        get => Values.Count > 0 ? Values[0] : "";
        set => Put(value ?? "");
    }

    /// <summary>All paths of a field for several files. In the field each stands in quotes, as in the windows of Windows.</summary>
    public IReadOnlyList<string> Values
    {
        get => contents.Count > 0 ? [] : Read(Editor.Text, mode == PathMode.Files);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            Put(Write(value));
        }
    }

    /// <summary>The last check found nothing wrong.</summary>
    public bool IsGood { get; private set; }

    /// <summary>A check ended. <see cref="IsGood"/> and <see cref="Values"/> say how.</summary>
    public event Action? Checked;

    /// <summary>
    /// Check now, for example before the work begins, because a drive can go at any time. An empty field is wrong here, unless it is optional.
    /// When something is wrong, the field says it and takes the keyboard.
    /// </summary>
    public async Task<bool> Check()
    {
        if (contents.Count > 0) IsGood = Judge();
        else if (Values.Count == 0)
        {
            IsGood = IsOptional;
            if (!IsOptional) Error = Lang.Say(mode switch { PathMode.Folder => "path.chooseFolder", PathMode.Files => "path.chooseFiles", PathMode.NewFile => "path.chooseNew", _ => "path.chooseFile" });
        }
        else if (mode is null) IsGood = Error.Length == 0;
        else
        {
            Look();
            // A change of the path begins another check, and only the last one counts.
            for (Task<bool>? now = null; now != answer;) await (now = answer)!;
        }
        if (IsGood) Settle();
        else Editor.Focus();
        return IsGood;
    }

    internal static IReadOnlyList<string> Read(string text, bool several)
    {
        text = Environment.ExpandEnvironmentVariables(text).Trim();
        var parts = several && text.Contains('"') ? text.Split('"') : [text.Trim('"')];
        return [.. parts.Select(part => part.Trim()).Where(part => part.Length > 0)];
    }

    private static string Write(IReadOnlyList<string> paths) => paths.Count == 1 ? paths[0] : string.Join(" ", paths.Select(path => $"\"{path}\""));

    private string? Ask()
    {
        string now = Value;
        switch (mode)
        {
            case PathMode.Folder: return FileChoice.OpenFolder(purpose, PickTitle, now);
            case PathMode.File: return FileChoice.OpenFile(purpose, Kind, PickTitle, now);
            case PathMode.Files: return Write(FileChoice.OpenFiles(purpose, Kind, PickTitle, now));
            default:
                string name = now.EndsWith('\\') ? "" : Path.GetFileName(now);
                // The field itself says when the file exists already.
                return FileChoice.Save(purpose, name.Length > 0 ? name : UsualName, Kind, PickTitle, now, asks: false);
        }
    }

    private void Put(string text)
    {
        chosen = true;
        try
        {
            if (text == Editor.Text) Again(1);
            else Editor.SetCurrentValue(TextBox.TextProperty, text);
        }
        finally { chosen = false; }
        Editor.CaretIndex = Editor.Text.Length;
        // The application judges this field, and it did so while the text changed.
        if (mode is null && Error.Length == 0) Settle();
    }

    // ---- The choice before this one

    /// <param name="Contents">Files without a path.</param>
    private sealed record Choice(string Text, IReadOnlyList<TakenFile> Contents)
    {
        public bool Is(Choice? other) => other is not null && Text == other.Text && (Contents.Count == 0 ? other.Contents.Count == 0 : ReferenceEquals(Contents, other.Contents));

        /// <summary>One line for each file.</summary>
        public string[] Names(bool several) => Contents.Count > 0 ? [.. Contents.Select(file => file.Name)] : [.. Read(Text, several)];
    }

    private Choice Present => new(Editor.Text.Trim(), contents);

    /// <summary>While the present text is no good choice, for example because it was cleared by mistake, the last good one comes back.</summary>
    private Choice? Offered => !keeps ? null : Present.Is(last) ? before : last ?? (Present.Is(before) ? null : before);

    /// <summary>The present text is a choice and no longer a word on the way to one.</summary>
    private void Settle()
    {
        if (!keeps || typed || Present is not { Text.Length: > 0 } now) return;
        if (!now.Is(last)) (before, last) = (last ?? (now.Is(before) ? null : before), now);
        ShowEarlier();
    }

    private void ShowEarlier()
    {
        var offered = Offered;
        if (offered is null && line is null) return;
        if (line is null)
        {
            line = new EarlierLine(Return);
            SetRow(line, 4);
            SetColumnSpan(line, 2);
            Children.Add(line);
        }
        if (offered is null && line.IsKeyboardFocusWithin) Editor.Focus();
        line.Show(offered?.Names(mode == PathMode.Files) ?? []);
    }

    private void Return()
    {
        if (Offered is not { } offered) return;
        putting = true;
        try
        {
            contents = offered.Contents;
            Put(offered.Text);
        }
        finally { putting = false; }
        Editor.Focus();
    }

    /// <summary>"Before: D:\Backups\Photos.zip" and the button that brings it back.</summary>
    private sealed class EarlierLine : DockPanel
    {
        private readonly LineText path = new("SmallText", muted: true) { VerticalAlignment = VerticalAlignment.Center };
        private readonly Button back = new() { Content = Lang.Say("path.back"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

        public EarlierLine(Action pressed)
        {
            (HorizontalAlignment, Margin) = (HorizontalAlignment.Left, new Thickness(0, 4, 0, 0));
            var label = Words.Small(Lang.Say("path.before"));
            (label.Margin, label.TextWrapping, label.VerticalAlignment) = (new Thickness(0, 0, 4, 0), TextWrapping.NoWrap, VerticalAlignment.Center);
            Fact.SmallLink(back);
            back.Click += (_, _) => pressed();
            SetDock(back, Dock.Right);
            foreach (var part in (UIElement[])[label, back, path]) Children.Add(part);
        }

        public void Show(string[] files)
        {
            Visibility = files.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (files.Length == 0) return;
            path.Whole = files.Length == 1 ? files[0] : Lang.Count("path.beforeMore", files.Length - 1, Path.GetFileName(files[0]));
            // The line has room for one of them. Which ones they are decides whether somebody wants them back.
            path.ToolTip = files.Length > 1 ? string.Join('\n', files) : null;
            string name = Lang.Say("path.bringBack", string.Join(", ", files));
            AutomationProperties.SetName(back, name);
            back.ToolTip = string.Join('\n', files);
        }
    }

    // ---- The check

    /// <summary>The window is in front again. Perhaps the drive is there now.</summary>
    private void Again(object? sender, EventArgs e)
    {
        if (mode is not null && Error.Length > 0 && Values.Count > 0) Again(1);
    }

    private void Again(int milliseconds)
    {
        if (mode is null) return;
        looking?.Cancel();
        IsGood = false;
        pause.Stop();
        pause.Interval = TimeSpan.FromMilliseconds(milliseconds);
        pause.Start();
    }

    /// <summary>A file in memory needs no look at a drive.</summary>
    private bool Judge()
    {
        Error = contents.FirstOrDefault(file => file.Problem.Length > 0)?.Problem ?? "";
        Good = Error.Length > 0 ? "" : Lang.Count("path.inMemory", contents.Count, Lang.Size(contents.Sum(file => file.Size)));
        return Error.Length == 0;
    }

    private void Look()
    {
        pause.Stop();
        looking?.Cancel();
        if (contents.Count > 0)
        {
            IsGood = Judge();
            if (IsGood) Settle();
            answer = Task.FromResult(IsGood);
            Checked?.Invoke();
            return;
        }
        looking = new CancellationTokenSource();
        answer = Look(Values, looking.Token);
    }

    private async Task<bool> Look(IReadOnlyList<string> paths, CancellationToken cancel)
    {
        IsGood = false;
        if (paths.Count == 0)
        {
            IsGood = IsOptional;
            Checked?.Invoke();
            return IsGood;
        }
        try
        {
            var look = PathCheck.Look(paths, new PathRules(mode!.Value, Kind, Needs, IsWritten, MayReplace, MayBeNew), Limit, cancel);
            // Only a drive that takes its time needs a word about it.
            if (await Task.WhenAny(look, Task.Delay(500, cancel)) != look && !cancel.IsCancellationRequested) note.Help = Lang.Say("list.checking");
            var (error, good) = await look;
            if (cancel.IsCancellationRequested) return false;
            note.Help = help;
            if (error.Length > 0) Good = "";
            (Error, Good, IsGood) = (error, good, error.Length == 0);
            if (IsGood) Settle();
            Checked?.Invoke();
            return IsGood;
        }
        catch (OperationCanceledException) { return false; }
        finally { if (!cancel.IsCancellationRequested) note.Help = help; }
    }

    // ---- Files that are dropped

    private void Over(object sender, DragEventArgs e)
    {
        if (Names(e) is not { } files) return;
        // The text field would refuse files.
        e.Handled = true;
        // Only the names decide. Whether it is a file or a folder says the check.
        bool fits = IsEnabled && (mode == PathMode.Files || files.Length == 1) && (mode is not (PathMode.File or PathMode.Files) || Kind is null || files.All(Kind.Fits));
        e.Effects = fits ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
        Hold(e.Effects != DragDropEffects.None);
    }

    private void Take(object sender, DragEventArgs e)
    {
        Over(sender, e);
        Hold(false);
        if (e.Effects == DragDropEffects.None) return;
        if (Dragged.Paths(e.Data) is not { } files)
        {
            if (!TakesContent || Dragged.Entries(e.Data) is not { } entries) return;
            // The other program takes the content back when this event ends.
            var taken = Dragged.Read(e.Data, entries);
            Dispatcher.BeginInvoke(() =>
            {
                putting = true;
                try
                {
                    contents = taken;
                    Put(Write([.. taken.Select(file => file.Name)]));
                }
                finally { putting = false; }
                Editor.Focus();
            });
            return;
        }
        FileChoice.Keep(purpose, files[0]);
        // A folder for a new file gets the usual name. An old file gives its own.
        string text = mode == PathMode.NewFile && UsualName.Length > 0 && !Path.HasExtension(files[0]) ? Path.Combine(files[0], UsualName) : Write(files);
        Dispatcher.BeginInvoke(() =>
        {
            Put(text);
            Editor.Focus();
        });
    }

    private string[]? Names(DragEventArgs e) => Dragged.Paths(e.Data) ?? (TakesContent && mode is (PathMode.File or PathMode.Files) ? Dragged.Entries(e.Data)?.Select(entry => entry.Name).ToArray() : null);

    private void Hold(bool now)
    {
        if (now) Editor.SetResourceReference(Control.BorderBrushProperty, "accent");
        else Editor.ClearValue(Control.BorderBrushProperty);
    }
}
