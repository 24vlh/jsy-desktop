using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jsy.Desktop;

/// <summary>
/// What an application keeps: the folder Data beside the program with its settings and its log.
/// A settings file that can't be read gives the usual values and is put aside. Where nothing can be saved, the application still works.
/// All members can be used from any thread.
/// </summary>
public sealed class AppData
{
    private enum Place { Good, ReadOnly, Temporary }
    private const int LogLimit = 1 << 20, EntryLimit = 1 << 16;
    private static readonly JsonDocumentOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, AllowDuplicateProperties = false };
    private static JsonWriterOptions Writing => new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock gate = new(), saving = new(), logging = new();
    private readonly Dictionary<string, JsonNode?> changed = new(StringComparer.Ordinal);
    private readonly JsonObject values;
    private readonly Place place;
    private readonly string file;
    private string kept = "", reason = "";
    private bool waiting;

    /// <param name="folder">Another folder than Data beside the program, for example in a test.</param>
    public AppData(string? folder = null)
    {
        Folder = Path.GetFullPath(folder ?? Path.Combine(ProgramFolder, "Data"));
        file = Path.Combine(Folder, "settings.json");
        LogFile = Path.Combine(Folder, "log.txt");
        place = folder is null && IsTemporary(Folder) ? Place.Temporary : CanWrite() ? Place.Good : Place.ReadOnly;
        try { values = Read() ?? []; }
        catch (Exception error) when (IsRefusal(error))
        {
            // Another program holds the file. It is read again before anything is written, so nothing in it gets lost.
            values = [];
            reason = Why(error);
        }
    }

    /// <summary>The folder of the program file, also when the program is one file that brings its parts along.</summary>
    public static string ProgramFolder { get; } =
        Environment.ProcessPath is { } path && !Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(path)! : AppContext.BaseDirectory;

    /// <summary>
    /// The folder of the files that the application brings along, such as documents, scripts and a helper: App beside the program when it was published with JsyPortable.
    /// Without App it is the folder of the program, as in a build that nobody published. Nothing is ever written here, because an update puts a new one in its place.
    /// </summary>
    public static string AppFolder { get; } = Path.Combine(ProgramFolder, "App") is var app && Directory.Exists(app) ? app : AppContext.BaseDirectory;

    public string Folder { get; }

    /// <summary>A text file with a time in front of every entry. At 1 MB it becomes log-old.txt and a new one begins.</summary>
    public string LogFile { get; }

    /// <summary>False in a folder that is read-only or temporary. Settings then last until the application closes.</summary>
    public bool CanSave => place == Place.Good;

    /// <summary>The settings file could not be read and was put aside.</summary>
    public bool WasDamaged => kept.Length > 0;

    /// <summary>One sentence for the person when settings were damaged or are not kept, otherwise empty. An AppShell shows it by itself.</summary>
    public string Notice => place switch
    {
        Place.Temporary => Lang.Say("start.temporary"),
        Place.ReadOnly => Lang.Say("start.readonly"),
        _ when kept.Length > 0 => Lang.Say("start.damaged", kept),
        _ when reason.Length > 0 => Lang.Say("start.unsaved", reason),
        _ => ""
    };

    /// <summary>There is another notice, or none any more. It can come from any thread.</summary>
    public event Action? NoticeChanged;

    /// <summary>
    /// A setting, or the usual value when there is none or it has another kind.
    /// Texts, numbers, yes or no, dates and the names of an enum are read at once. Lists and records go through the serializer.
    /// </summary>
    public T Get<T>(string key, T usual)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (gate)
        {
            if (values[key] is not { } node) return usual;
            try
            {
                if (typeof(T).IsEnum)
                    return node is JsonValue name && name.TryGetValue(out string? text) && Enum.TryParse(typeof(T), text, true, out object? found) && Enum.IsDefined(typeof(T), found) ? (T)found : usual;
                if (node is JsonValue value && value.TryGetValue(out T? simple)) return simple;
                return typeof(T).IsPrimitive || typeof(T) == typeof(string) ? usual : node.Deserialize<T>() ?? usual;
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or NotSupportedException) { return usual; }
        }
    }

    /// <summary>Keep a setting. Null removes it. It is saved a moment later, together with others, so a slider can call this while it moves.</summary>
    public void Set(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var node = value switch
        {
            null => null,
            string text => JsonValue.Create(text),
            bool yes => JsonValue.Create(yes),
            int number => JsonValue.Create(number),
            long number => JsonValue.Create(number),
            double number => double.IsFinite(number) ? JsonValue.Create(number) : throw new ArgumentOutOfRangeException(nameof(value)),
            Enum name => JsonValue.Create(name.ToString()),
            _ => JsonSerializer.SerializeToNode(value, value.GetType())
        };
        lock (gate)
        {
            if (JsonNode.DeepEquals(values[key], node)) return;
            Put(values, key, node);
            changed[key] = node;
            if (waiting || !CanSave) return;
            waiting = true;
        }
        _ = Task.Delay(300).ContinueWith(_ => Save(), TaskScheduler.Default);
    }

    /// <summary>
    /// Write what changed now, for example before the application starts another program that reads it. AppStart does it at the end.
    /// The new file takes the place of the old one in one step. What another program changed in the meantime stays.
    /// </summary>
    /// <returns>False when it could not be written. The changes wait for the next time, and <see cref="Notice"/> says why.</returns>
    public bool Save()
    {
        bool done, news;
        lock (saving)
        {
            string before = reason;
            Dictionary<string, JsonNode?> mine;
            JsonObject known;
            lock (gate)
            {
                waiting = false;
                if (changed.Count == 0) return true;
                if (!CanSave) return false;
                mine = new(changed);
                known = (JsonObject)values.DeepClone();
                changed.Clear();
            }
            string next = Path.Combine(Folder, $"settings-{Environment.ProcessId}.new");
            try
            {
                Directory.CreateDirectory(Folder);
                using var alone = Alone();
                var all = Read() ?? known;
                foreach (var (key, node) in mine) Put(all, key, node);
                using (var stream = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new Utf8JsonWriter(stream, Writing)) all.WriteTo(writer);
                    stream.Flush(true);
                }
                Patiently(() => File.Move(next, file, true));
                reason = "";
                done = true;
            }
            catch (Exception error) when (IsRefusal(error))
            {
                lock (gate) foreach (var (key, node) in mine) changed.TryAdd(key, node);
                reason = Why(error);
                done = false;
                try { File.Delete(next); }
                catch (Exception second) when (IsRefusal(second)) { }
            }
            news = reason != before;
        }
        if (news) NoticeChanged?.Invoke();
        return done;
    }

    /// <summary>Add an entry to the log. It never fails: what can't be written is left out. Write no secrets.</summary>
    public void Log(string text)
    {
        if (!CanSave || string.IsNullOrEmpty(text)) return;
        if (text.Length > EntryLimit) text = text[..EntryLimit] + " …";
        string entry = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff  ", CultureInfo.InvariantCulture) + text + Environment.NewLine;
        lock (logging)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (new FileInfo(LogFile) is { Exists: true, Length: > LogLimit })
                {
                    try { File.Move(LogFile, Path.Combine(Folder, "log-old.txt"), true); }
                    catch (Exception error) when (IsRefusal(error)) { }
                }
                // Open only for a moment, so a worker program can write to the same log.
                Patiently(() => File.AppendAllText(LogFile, entry));
            }
            catch (Exception error) when (IsRefusal(error)) { }
        }
    }

    /// <summary>Add an error with everything that it knows: kind, message, place in the program and the errors behind it.</summary>
    public void Log(Exception error, string what = "Error")
    {
        ArgumentNullException.ThrowIfNull(error);
        Log($"{what}: {error}");
    }

    /// <summary>The settings in the file, or null when there are none. A damaged file is put aside first.</summary>
    private JsonObject? Read()
    {
        string text = "";
        try { Patiently(() => text = File.ReadAllText(file)); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
        try
        {
            if (JsonNode.Parse(text, null, Reading) is JsonObject found) return found;
        }
        catch (JsonException) { }
        string aside = $"settings-damaged-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        if (CanSave) File.Move(file, Path.Combine(Folder, aside), true);
        kept = aside;
        return null;
    }

    private static void Put(JsonObject to, string key, JsonNode? node)
    {
        if (node is null) to.Remove(key);
        else to[key] = node.DeepClone();
    }

    /// <summary>Only one program at a time reads, changes and writes the settings.</summary>
    private FileStream Alone()
    {
        FileStream? held = null;
        Patiently(() => held = Hold(), 100);
        return held!;
    }

    private FileStream Hold() => new(Path.Combine(Folder, "settings.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);

    private bool CanWrite()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            using var held = Hold();
            return true;
        }
        catch (Exception error) when (IsRefusal(error)) { return IsBusy(error); }
    }

    /// <summary>A virus scanner or a second program can hold a file for a moment. Try again before giving up.</summary>
    private static void Patiently(Action work, int tries = 10)
    {
        while (true)
        {
            try
            {
                work();
                return;
            }
            catch (Exception error) when (--tries > 0 && IsRefusal(error) && error is not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(20); }
        }
    }

    private static bool IsRefusal(Exception error) => error is IOException or UnauthorizedAccessException;

    /// <summary>What Windows says about it, in the language of Windows and without a path.</summary>
    private static string Why(Exception error) => (error.HResult & 0xffff0000) == 0x80070000 ? new Win32Exception(error.HResult & 0xffff).Message : error.Message;

    /// <summary>ERROR_SHARING_VIOLATION: the file is there and somebody else uses it.</summary>
    private static bool IsBusy(Exception error) => (error.HResult & 0xffff) == 32;

    /// <summary>Windows and other programs unpack a ZIP into the temporary folder when somebody starts a program inside it. The folder can have a short name there.</summary>
    private static bool IsTemporary(string folder)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Within(Path.GetTempPath()) || local.Length > 0 && Within(Path.Combine(local, "Temp"));
        bool Within(string temporary) => Path.GetPathRoot(temporary) != temporary &&
            folder.StartsWith(Path.TrimEndingDirectorySeparator(temporary) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
