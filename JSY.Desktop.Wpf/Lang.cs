using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Markup;

namespace Jsy.Desktop;

/// <summary>
/// The language of the application: all words of the library, plural forms, sizes, dates and durations.
/// Choose it once before the first window, with <see cref="Use"/>. What is made afterwards has the new words, so an open window is made again.
/// An application adds its own words with <see cref="Add(string)"/> and asks for them with <see cref="Say"/>.
/// </summary>
public static class Lang
{
    private static readonly Dictionary<string, Dictionary<string, string[]>> Spoken = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Missing = [], Own = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Running work asks for words too, from its own thread.</summary>
    private static readonly Lock Gate = new();
    private static bool loaded;

    /// <summary>The languages that the library itself speaks.</summary>
    public static IReadOnlyList<string> Known { get; } = ["en", "ro"];

    /// <summary>"en" or "ro", or another one that the application added.</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>How numbers and dates are written in this language.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>The languages of the application: those in which it added words of its own. Empty when it added none.</summary>
    public static IReadOnlyList<string> Offered { get { lock (Gate) return [.. Known.Where(Own.Contains), .. Own.Except(Known).Order(StringComparer.Ordinal)]; } }

    /// <summary>The language of Windows when the application has it, otherwise English. The library never speaks one that the application around it does not speak.</summary>
    public static string OfWindows => CultureInfo.InstalledUICulture.TwoLetterISOLanguageName is var name && (Offered is { Count: > 0 } own ? own : Known).Contains(name) ? name : "en";

    /// <summary>What a language calls itself, for example "Română".</summary>
    internal static string NameOf(string code)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        return char.ToUpper(culture.NativeName[0], culture) + culture.NativeName[1..];
    }

    /// <summary>The language changed. The window of the application then makes its pages again.</summary>
    public static event Action? Changed;

    /// <param name="code">"en" or "ro". Empty takes the language of Windows.</param>
    public static void Use(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        string next = code.Length == 0 ? OfWindows : code.ToLowerInvariant();
        if (next == Current) return;
        Culture = CultureInfo.GetCultureInfo(next switch { "en" => "en-GB", "ro" => "ro-RO", _ => next });
        Current = next;
        Changed?.Invoke();
    }

    /// <summary>
    /// Add words for a language, or replace words of the library. Several forms of one word are its plural forms,
    /// in the order of <see cref="Form"/>: "{0} file", "{0} files" in English, "{0} fișier", "{0} fișiere", "{0} de fișiere" in Romanian.
    /// </summary>
    public static void Add(string code, IEnumerable<KeyValuePair<string, string[]>> words)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(words);
        lock (Gate)
        {
            Load();
            Own.Add(code);
            var table = Table(code);
            foreach (var (key, forms) in words) table[key] = forms.Length > 0 ? forms : throw new ArgumentException($"\"{key}\" has no words.", nameof(words));
        }
    }

    /// <summary>The same from a text in JSON: {"key": {"en": "Words", "ro": ["one", "few", "many"]}}.</summary>
    public static void Add(string json)
    {
        lock (Gate)
        {
            Load();
            Read(json, Own);
        }
    }

    /// <summary>The words for a key, with {0}, {1} and so on filled in. A key without words gives the key, and <see cref="Unknown"/> names it.</summary>
    public static string Say(string key, params object[] values)
    {
        string words = Forms(key)[0];
        return values.Length == 0 ? words : string.Format(Culture, words, values);
    }

    /// <summary>The words with the right plural form. {0} is the number, {1} and so on are the other values.</summary>
    public static string Count(string key, long number, params object[] values)
    {
        string[] forms = Forms(key);
        return string.Format(Culture, forms[Math.Min(Form(number), forms.Length - 1)], [number, .. values]);
    }

    /// <summary>
    /// The words of the language in use from which this text was made, for example "More for {0}" for "More for projects". Null when it has none, or when they say too little: "{0} in {1}" fits half of all sentences.
    /// </summary>
    internal static string? SourceOf(string said)
    {
        lock (Gate)
        {
            Load();
            string[] all = [.. Table(Current).Values.SelectMany(forms => forms)];
            if (all.Contains(said)) return null;
            return all.Where(words => words.Contains('{') && Fits(words, said)).MaxBy(words => Gap.Replace(words, "").Length);
        }
    }

    private static readonly Regex Gap = new(@"\{\d+[^}]*\}");

    /// <summary>The words stand at the beginning or at the end, and at least one of them is a real one.</summary>
    private static bool Fits(string words, string said)
    {
        string[] parts = Gap.Split(words);
        return (Letters(parts[0]) > 2 || Letters(parts[^1]) > 2) && Regex.IsMatch(said, "^" + string.Join("(.+)", parts.Select(Regex.Escape)) + "$", RegexOptions.Singleline);
        static int Letters(string part) => part.Count(char.IsLetter);
    }

    /// <summary>Which plural form belongs to a number: 0 for one, 1 for few or all others, 2 for many. Romanian says "20 de fișiere", but "19 fișiere".</summary>
    public static int Form(long number)
    {
        number = Math.Abs(number);
        if (number == 1) return 0;
        return Current == "ro" && number != 0 && number % 100 is (0 or >= 20) ? 2 : 1;
    }

    /// <summary>Keys that were asked for and have no words in the present language. A test of the application can expect none.</summary>
    public static IReadOnlyCollection<string> Unknown { get { lock (Gate) return [.. Missing]; } }

    /// <summary>Keys that one language has and the other lacks. A test of the application can expect none.</summary>
    public static IReadOnlyList<string> Differences()
    {
        lock (Gate) Load();
        var all = Spoken.Values.SelectMany(table => table.Keys).ToHashSet(StringComparer.Ordinal);
        return [.. from language in Spoken from key in all where !language.Value.ContainsKey(key) orderby key select $"{language.Key}: {key}"];
    }

    /// <summary>For example "58 %". The number and its sign never part at the end of a line, and neither do those of <see cref="Size"/>.</summary>
    public static string Percent(int share) => share.ToString(Culture) + Together + "%";

    /// <summary>A space that keeps what stands beside it in one line.</summary>
    internal const char Together = '\u00a0';

    /// <summary>For example "42.1 GB". Counts in 1024, as Windows does.</summary>
    public static string Size(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        int unit = 0;
        for (; Math.Abs(bytes) >= 1000 && unit < units.Length - 1; unit++) bytes /= 1024;
        return bytes.ToString(unit == 0 || Math.Abs(bytes) >= 100 ? "0" : "0.#", Culture) + Together + units[unit];
    }

    /// <summary>"24 Dec 2026", or "24 dec. 2026". The day and its month never part at the end of a line.</summary>
    public static string Date(DateTime day) => day.ToString(DayAndMonth + " yyyy", Culture);

    /// <summary>The one way to write a day of this year.</summary>
    private static readonly string DayAndMonth = $"d'{Together}'MMM";

    /// <summary>"today at 21:04", "yesterday at 09:30", "22 Dec, 09:30" in this year and "22 Dec 2025, 09:30" in another one.</summary>
    /// <param name="alone">It stands by itself or begins a line, so it is "Today at 21:04".</param>
    public static string When(DateTime time, bool alone = false)
    {
        string clock = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        string words = (DateTime.Today - time.Date).Days switch
        {
            0 => Say("time.today", clock),
            1 => Say("time.yesterday", clock),
            _ => $"{(time.Year == DateTime.Today.Year ? time.ToString(DayAndMonth, Culture) : Date(time))}, {clock}"
        };
        return alone ? Beginning(words) : words;
    }

    /// <summary>A length of time in its largest useful unit: "40 seconds", "4 minutes", "2 hours 10 minutes", "12 days".</summary>
    public static string Duration(TimeSpan time)
    {
        time = time.Duration();
        if (time.TotalSeconds < 59.5) return Count("time.seconds", (long)Math.Round(time.TotalSeconds));
        if (time.TotalMinutes < 59.5) return Count("time.minutes", (long)Math.Round(time.TotalMinutes));
        if (time.TotalHours < 24)
        {
            string hours = Count("time.hours", (long)time.TotalHours);
            return time.Minutes == 0 ? hours : hours + " " + Count("time.minutes", time.Minutes);
        }
        return time.TotalDays < 730 ? Count("time.days", (long)Math.Round(time.TotalDays)) : Count("time.years", (long)Math.Round(time.TotalDays / 365.25));
    }

    /// <summary>"in 12 days" or "12 days ago", seen from now.</summary>
    /// <param name="alone">It stands by itself or begins a line, so it is "In 12 days".</param>
    public static string FromNow(DateTime time, bool alone = false)
    {
        var left = time - DateTime.Now;
        string words = Say(left >= TimeSpan.Zero ? "time.in" : "time.ago", Duration(left));
        return alone ? Beginning(words) : words;
    }

    private static string Beginning(string words) => char.ToUpper(words[0], Culture) + words[1..];

    private static string[] Forms(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (Gate)
        {
            Load();
            if (Table(Current).TryGetValue(key, out var forms)) return forms;
            Missing.Add($"{Current}: {key}");
            return Table("en").GetValueOrDefault(key) ?? [key];
        }
    }

    private static Dictionary<string, string[]> Table(string code)
    {
        if (!Spoken.TryGetValue(code, out var table)) Spoken[code] = table = new(StringComparer.Ordinal);
        return table;
    }

    /// <summary>Every part of the library has a file of its own in the folder Words.</summary>
    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        // The part without a window has its own words in English only.
        AdministratorException.Say = (fault, program) => Say($"admin.{fault switch
        {
            AdministratorFault.Declined => "declined", AdministratorFault.Missing => "missing", AdministratorFault.Changed => "changed", AdministratorFault.NotAlone => "notAlone",
            AdministratorFault.Silent => "silent", AdministratorFault.Ended => "ended", _ => "lost"
        }}", program);
        foreach (string name in typeof(Lang).Assembly.GetManifestResourceNames().Where(name => name.StartsWith("Words.", StringComparison.Ordinal))) Read(Theme.Read(name));
    }

    /// <param name="languages">Gets the languages of these words.</param>
    private static void Read(string json, HashSet<string>? languages = null)
    {
        using var file = JsonDocument.Parse(json);
        foreach (var word in file.RootElement.EnumerateObject())
            foreach (var language in word.Value.EnumerateObject())
            {
                languages?.Add(language.Name);
                Table(language.Name)[word.Name] = language.Value.ValueKind == JsonValueKind.Array
                    ? [.. language.Value.EnumerateArray().Select(form => form.GetString()!)] : [language.Value.GetString()!];
            }
    }
}

/// <summary>The words for a key in XAML: <c>Text="{jsy:Say 'Save now'}"</c>. The same as <see cref="Lang.Say"/>, so what stands on a page needs no code to be translated.</summary>
/// <param name="key">The key, in quotation marks when it holds a comma or a space.</param>
[MarkupExtensionReturnType(typeof(string))]
public sealed class SayExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Lang.Say(key);
}
