using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>
/// What this application is: version, processor, Windows, .NET and its parts, to copy at once for a question or a report.
/// Below are the licences, read from the files of the packages. Those of .NET come by themselves when the application brings it along. It is for the body of a <see cref="SidePanel"/>, or for a page inside a <see cref="Stack"/>.
/// </summary>
public sealed class AboutPage : StackPanel
{
    private const string Folder = "Licences/", OfOthers = ".NET notices";
    private readonly string name;
    private readonly List<(string Name, string Value)> facts = [];
    private readonly Stack rows = new();
    private readonly StackPanel licences = new();

    public AboutPage(AppStarted app) : this(app?.Options.Name ?? throw new ArgumentNullException(nameof(app)), app.Options.Version, app.Options.From) { }

    /// <param name="licences">Where the licences of the other packages are, as embedded files "Licences/Name.txt". Without it that is the application.</param>
    public AboutPage(string name, string version, Assembly? licences = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.name = name;
        Children.Add(new Ends(Words.Heading(name), new CopyButton(Lang.Say("about.everything"), () => Text)));
        Children.Add(new Slot(0, 8, 0, 0) { Child = rows });
        Children.Add(new Slot(0, 20, 0, 4) { Child = Words.Section(Lang.Say("about.licences")) });
        Children.Add(this.licences);
        Add(Lang.Say("about.version"), version);
        Add(Lang.Say("about.processor"), Processor);
        Add("Windows", Windows);
        Add(".NET", Environment.Version.ToString());
        Add("JSY Desktop", typeof(AboutPage).Assembly.GetName().Version!.ToString(3));
        AddLicence("JSY Desktop", Theme.Read("LICENSE"));
        AddLicence(Lang.Say("about.fonts"), Theme.Read("OFL.txt"));
        if ((licences ?? Assembly.GetEntryAssembly()) is { } from)
            foreach (string file in from.GetManifestResourceNames().Where(file => file.StartsWith(Folder, StringComparison.Ordinal)).Order(StringComparer.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(from.GetManifestResourceStream(file)!);
                string package = Path.GetFileNameWithoutExtension(file[Folder.Length..]);
                AddLicence(package == OfOthers ? Lang.Say("about.dotnet") : package, reader.ReadToEnd());
            }
    }

    /// <summary>Everything as text, one line for each. No names of people or folders are in it.</summary>
    public string Text => string.Join(Environment.NewLine, facts.Select(fact => $"{fact.Name}: {fact.Value}").Prepend(name));

    /// <summary>Another part, for example the version of a worker program or of WSL.</summary>
    public void Add(string name, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        facts.Add((name, value ?? ""));
        rows.Children.Add(new Fact(name, value ?? ""));
    }

    /// <summary>A licence from another place. The text is laid out only when somebody opens it.</summary>
    public void AddLicence(string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(text);
        var words = new StackPanel();
        var part = new Disclosure(name, name, words);
        part.Expanded += async (_, _) =>
        {
            if (words.Children.Count > 0) return;
            // The notices of .NET have 80,000 letters. The beginning shows at once, and the window stays awake while the rest comes.
            foreach (string piece in Pieces(Flow(text)))
            {
                words.Children.Add(Words.Small(piece));
                await Dispatcher.Yield(Clocks.Late);
            }
        };
        licences.Children.Add(part);
    }

    /// <summary>A long text in pieces that end with a paragraph, each with the empty line after it.</summary>
    internal static IEnumerable<string> Pieces(string text)
    {
        const int enough = 3000;
        while (text.Length > enough && text.IndexOf("\n\n", enough, StringComparison.Ordinal) is > 0 and var end)
        {
            yield return text[..(end + 1)];
            text = text[(end + 2)..].TrimStart('\n');
        }
        yield return text;
    }

    /// <summary>Licence files break their lines after about 80 letters. In a panel those lines would break twice.</summary>
    internal static string Flow(string text)
    {
        var flow = new StringBuilder();
        string before = "";
        foreach (string line in text.ReplaceLineEndings("\n").Trim().Split('\n').Select(line => line.TrimEnd()))
        {
            if (flow.Length > 0) flow.Append(before.Length > 55 && line.Length > 0 ? ' ' : '\n');
            flow.Append(before.Length > 55 ? line.TrimStart() : line);
            before = line;
        }
        return flow.ToString();
    }

    private static string Processor
    {
        get
        {
            string own = Short(RuntimeInformation.ProcessArchitecture), pc = Short(RuntimeInformation.OSArchitecture);
            return own == pc ? own : Lang.Say("about.processor.other", own, pc);
        }
    }

    private static string Short(Architecture architecture) => architecture is Architecture.Arm64 ? "ARM64" : architecture.ToString().ToLowerInvariant();

    /// <summary>For example "11, 25H2 (26200.7462)".</summary>
    private static string Windows
    {
        get
        {
            var version = Environment.OSVersion.Version;
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string build = key?.GetValue("UBR") is int part ? $"{version.Build}.{part}" : version.Build.ToString();
            string edition = key?.GetValue("DisplayVersion") is string { Length: > 0 } name ? ", " + name : "";
            return $"{(version.Build >= 22000 ? 11 : version.Major)}{edition} ({build})";
        }
    }
}
