using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>
/// A file for whoever helps: versions, the log and what the application adds. The person first sees everything that will be in it and can leave parts out.
/// The names of the user and of the computer, e-mail addresses, private keys and what the application marks with <see cref="LeaveOut"/> are replaced, and the person reads how often.
/// Nothing is sent. The person saves a ZIP or a text and decides what to do with it.
/// </summary>
public sealed class SupportFile : Border
{
    private sealed record Part(string Name, Func<string> Read, CheckBox Choice);

    private readonly List<Part> parts = [];
    private readonly Scrubber scrubber = new();
    private readonly Stack choices = new() { Gap = Gap.Tight };
    private readonly PanelLine left = new("eyeOff", Lang.Say("support.reading"));
    private readonly LogView preview = new() { HasTime = false, CanSave = false, LineLimit = 0, Height = 320 };
    private readonly Notice result = new() { Visibility = Visibility.Collapsed };
    private readonly string application;
    private List<(string Name, string Text)> ready = [];
    private int turn;

    /// <param name="application">Its name, which is also in the name of the file.</param>
    public SupportFile(string application, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(application);
        this.application = application;
        Save = new Command(Lang.Say("support.save"), Write, "save") { Off = Lang.Say("support.reading") };
        AutomationProperties.SetName(preview, Lang.Say("support.preview"));
        Child = new Stack(Words.Body(Lang.Say("support.intro")), choices, left, Words.Section(Lang.Say("support.preview")), preview, result);
        Add("about.txt", () => About(application, version));
        Loaded += (_, _) => Prepare();
    }

    /// <summary>With the versions and the log of an application that was started with <see cref="AppStart"/>.</summary>
    public SupportFile(AppStarted app) : this((app ?? throw new ArgumentNullException(nameof(app))).Options.Name, app.Options.Version)
    {
        AddFile("log.txt", app.Data.LogFile);
        string old = Path.Combine(app.Data.Folder, "log-old.txt");
        if (File.Exists(old)) AddFile("log-old.txt", old);
    }

    /// <summary>The button that saves. Give it to the foot of the panel, or use <see cref="Open"/>.</summary>
    public Command Save { get; }

    /// <summary>Add a part with a name such as "settings.txt". The text is asked for on another thread, every time the file is prepared.</summary>
    public void Add(string name, Func<string> text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(text);
        if (name != Path.GetFileName(name)) throw new ArgumentException("Supply a file name without a folder.", nameof(name));
        if (parts.Exists(part => part.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"There already is a part \"{name}\".", nameof(name));
        var choice = Choice.Tick(name);
        choice.IsChecked = true;
        choice.Checked += (_, _) => Prepare();
        choice.Unchecked += (_, _) => Prepare();
        choices.Children.Add(choice);
        parts.Add(new Part(name, text, choice));
        if (IsLoaded) Prepare();
    }

    /// <summary>Add a text file, also one that is in use. A missing one is an empty part.</summary>
    public void AddFile(string name, string path) => Add(name, () =>
    {
        try
        {
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return error is FileNotFoundException or DirectoryNotFoundException ? "" : error.Message; }
    });

    /// <summary>
    /// Replace these values everywhere, for example server names, paths or a password: "db.example.org" becomes "[server 1]".
    /// The same value always gets the same number, so the text can still be followed.
    /// </summary>
    /// <param name="what">What it is, in one word for the person, for example "server".</param>
    public void LeaveOut(string what, params IEnumerable<string> values)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        ArgumentNullException.ThrowIfNull(values);
        scrubber.Add(what, values);
        if (IsLoaded) Prepare();
    }

    /// <summary>Open it in the side panel of a window.</summary>
    public SidePanel Open(AppShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        var panel = new SidePanel { Title = Lang.Say("support.title"), Body = this, IsWide = true };
        panel.SetCommands(Save);
        shell.Open(panel);
        return panel;
    }

    private async void Prepare()
    {
        int mine = ++turn;
        Save.Off = Lang.Say("support.reading");
        Part[] wanted = [.. parts.Where(part => part.Choice.IsChecked == true)];
        // Reading and replacing a long log takes a moment, and the window stays free.
        var (texts, counts) = await Task.Run(() =>
        {
            var counts = new Dictionary<string, int>();
            var texts = new List<(string, string)>();
            foreach (var part in wanted)
            {
                string text;
                try { text = part.Read() ?? ""; }
                catch (Exception error)
                {
                    Mistake.Look(error);
                    text = error.Message;
                }
                texts.Add((part.Name, scrubber.Clean(text, counts)));
            }
            return (texts, counts);
        });
        if (mine != turn) return;
        ready = texts;
        preview.Clear();
        foreach (var (name, text) in ready)
        {
            preview.AddLine($"── {name} ──");
            foreach (string line in text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n')) preview.AddLine(line);
        }
        left.Title = counts.Count > 0 ? Lang.Say("support.left") : Lang.Say("support.nothing");
        left.Detail = string.Join(", ", counts.OrderByDescending(one => one.Value).Select(one => Lang.Count("support.times", one.Value, one.Key)));
        Save.Off = ready.Count == 0 ? Lang.Say("support.empty") : null;
    }

    private async Task Write()
    {
        var texts = ready;
        string name = string.Join("-", application.Split([' ', .. Path.GetInvalidFileNameChars()], StringSplitOptions.RemoveEmptyEntries));
        var window = new SaveFileDialog
        {
            FileName = $"{name}-{DateTime.Now:yyyy-MM-dd-HHmm}.zip", DefaultExt = ".zip", AddExtension = true,
            Filter = $"ZIP|*.zip|{Lang.Say("log.file")}|*.txt"
        };
        if (window.ShowDialog(Window.GetWindow(this)) != true) return;
        string path = window.FileName;
        await Task.Run(() => Pack(path, texts));
        var show = new Command(Lang.Say("support.show"), () => Outside.Mark(path));
        (result.Outcome, result.Message, result.Action, result.Visibility) = (Outcome.Verified, Lang.Say("support.saved", Path.GetFileName(path)), show.Button(), Visibility.Visible);
    }

    /// <summary>What the person saw, and nothing else.</summary>
    internal static void Pack(string path, IReadOnlyList<(string Name, string Text)> texts)
    {
        var plain = new UTF8Encoding(false);
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var all = new StreamWriter(file, plain);
            foreach (var (name, text) in texts) all.Write($"── {name} ──{Environment.NewLine}{text.TrimEnd()}{Environment.NewLine}{Environment.NewLine}");
            return;
        }
        using var archive = new ZipArchive(file, ZipArchiveMode.Create);
        foreach (var (name, text) in texts)
        {
            using var one = new StreamWriter(archive.CreateEntry(name).Open(), plain);
            one.Write(text);
        }
    }

    private static string About(string application, string version)
    {
        var lines = new StringBuilder();
        void Say(string what, string value) => lines.AppendLine($"{what}: {value}");
        Say(application, version);
        Say("JSY Desktop", typeof(SupportFile).Assembly.GetName().Version?.ToString(3) ?? "");
        Say("Windows", $"{Environment.OSVersion.Version} {RuntimeInformation.OSArchitecture}");
        Say(".NET", $"{Environment.Version} {RuntimeInformation.ProcessArchitecture}");
        Say(Lang.Say("support.language"), $"{Lang.Current}, Windows {CultureInfo.InstalledUICulture.Name}");
        Say(Lang.Say("support.textsize"), Theme.TextZoom.ToString("P0", CultureInfo.InvariantCulture));
        Say(Lang.Say("support.made"), DateTime.Now.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
        return lines.ToString();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>Replaces what does not belong in a file for other people.</summary>
internal sealed partial class Scrubber
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, (string What, string Instead)> known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> numbers = new(StringComparer.OrdinalIgnoreCase);

    public Scrubber() : this(Environment.UserName, Environment.MachineName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) { }

    internal Scrubber(string user, string computer, string home)
    {
        // The folder of the user can have another name than the user.
        Put(home, Lang.Say("support.home"), "%USERPROFILE%");
        Put(home.Replace("\\", "\\\\"), Lang.Say("support.home"), "%USERPROFILE%");
        Put(Path.GetFileName(home), Lang.Say("support.user"), $"[{Lang.Say("support.user")}]");
        Put(user, Lang.Say("support.user"), $"[{Lang.Say("support.user")}]");
        Put(computer, Lang.Say("support.computer"), $"[{Lang.Say("support.computer")}]");
    }

    private void Put(string value, string what, string instead)
    {
        if (!string.IsNullOrWhiteSpace(value)) known.TryAdd(value.Trim(), (what, instead));
    }

    public void Add(string what, IEnumerable<string> values)
    {
        lock (gate)
            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value) || known.ContainsKey(value.Trim())) continue;
                numbers[what] = numbers.GetValueOrDefault(what) + 1;
                Put(value, what, $"[{what} {numbers[what]}]");
                // The same path as it stands in JSON.
                if (value.Contains('\\')) Put(value.Replace("\\", "\\\\"), what, $"[{what} {numbers[what]}]");
            }
    }

    [GeneratedRegex(@"-----BEGIN (?<kind>[A-Z0-9 ]*PRIVATE KEY)-----.*?(?:-----END \k<kind>-----|\z)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Keys();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+", RegexOptions.CultureInvariant)]
    private static partial Regex Mails();

    /// <summary>The text without them. <paramref name="counts"/> gets how often each kind was replaced.</summary>
    public string Clean(string text, Dictionary<string, int> counts)
    {
        string Count(string what, string instead)
        {
            counts[what] = counts.GetValueOrDefault(what) + 1;
            return instead;
        }
        Dictionary<string, (string What, string Instead)> all;
        lock (gate) all = new(known, StringComparer.OrdinalIgnoreCase);
        string key = Lang.Say("support.key"), mail = Lang.Say("support.mail");
        text = Keys().Replace(text, _ => Count(key, $"[{key}]"));
        if (all.Count > 0)
        {
            // The longest first, so a path goes as a whole. A short name such as "Al" only counts as a word of its own.
            var any = new Regex(string.Join('|', all.Keys.OrderByDescending(value => value.Length).Select(value =>
                value.Length >= 4 ? Regex.Escape(value) : $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(value)}(?![\p{{L}}\p{{N}}])")), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            text = any.Replace(text, found => all.TryGetValue(found.Value, out var one) ? Count(one.What, one.Instead) : Count(Lang.Say("support.user"), "[…]"));
        }
        return Mails().Replace(text, _ => Count(mail, $"[{mail}]"));
    }
}
