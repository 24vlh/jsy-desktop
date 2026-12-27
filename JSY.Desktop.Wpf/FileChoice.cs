using System.Globalization;
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>A kind of file: its name for the person and the endings that belong to it, for example ("Key files", "pem", "ppk").</summary>
public sealed class FileKind
{
    /// <param name="endings">Without the dot. None means every file.</param>
    public FileKind(string words, params string[] endings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        ArgumentNullException.ThrowIfNull(endings);
        (Words, Endings) = (words, [.. endings.Select(ending => ending.TrimStart('*').TrimStart('.').ToLowerInvariant())]);
    }

    public string Words { get; }
    public IReadOnlyList<string> Endings { get; }

    /// <summary>The name of the file ends like this kind. Nothing is read.</summary>
    public bool Fits(string path) => Endings.Count == 0 || Endings.Any(ending => path.EndsWith("." + ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>For example ".pem, .ppk".</summary>
    internal string List => string.Join(", ", Endings.Select(ending => "." + ending));

    /// <summary>Only this kind, for a window with a choice of kinds.</summary>
    internal string Entry => Endings.Count == 0 ? $"{Words}|*.*" : $"{Words} ({List})|{string.Join(";", Endings.Select(ending => "*." + ending))}";

    internal string Filter => Endings.Count == 0 ? $"{Words}|*.*" : $"{Words} ({List})|{string.Join(";", Endings.Select(ending => "*." + ending))}|{Lang.Say("path.allFiles")}|*.*";
}

/// <summary>Where a new file goes, and the kind that the person chose for it.</summary>
public sealed record NewFile(string Path, FileKind Kind);

/// <summary>
/// The windows of Windows to choose a file, several files, a folder or a new file. Each purpose opens where the person was the last time for it,
/// also after the application was started again. For a path that can be typed too, use <see cref="PathField"/>.
/// </summary>
/// <remarks>A purpose is a short word of your own that never shows, for example "import" or "backup".</remarks>
public static class FileChoice
{
    private static readonly ConcurrentDictionary<string, string> Folders = new(StringComparer.Ordinal), Kinds = new(StringComparer.Ordinal);

    /// <returns>The full path, or null when the person cancelled.</returns>
    /// <param name="title">What the file is for, for example "Choose a key". Without it Windows says "Open".</param>
    /// <param name="start">Begin at this file or folder and not where the person was the last time.</param>
    public static string? OpenFile(string purpose, FileKind? kind = null, string title = "", string start = "") => Open(purpose, kind, title, start, false) is [var file, ..] ? file : null;

    /// <returns>The full paths. None when the person cancelled.</returns>
    public static IReadOnlyList<string> OpenFiles(string purpose, FileKind? kind = null, string title = "", string start = "") => Open(purpose, kind, title, start, true);

    /// <returns>The full path, or null when the person cancelled.</returns>
    public static string? OpenFolder(string purpose, string title = "", string start = "")
    {
        var dialog = new OpenFolderDialog { InitialDirectory = Start(purpose, start, folder: true) };
        if (title.Length > 0) dialog.Title = title;
        if (!Ask(dialog)) return null;
        // The folder beside it is the more likely next one, so the window opens one above.
        Remember(purpose, Path.GetDirectoryName(dialog.FolderName) ?? dialog.FolderName);
        return dialog.FolderName;
    }

    /// <summary>Choose where a new file goes. Windows asks before it takes the name of a file that exists. Nothing is written.</summary>
    /// <param name="name">The name to begin with, for example "Backup 2026-12-24.zip".</param>
    /// <returns>The full path, or null when the person cancelled.</returns>
    public static string? SaveFile(string purpose, string name = "", FileKind? kind = null, string title = "", string start = "") => Save(purpose, name, kind, title, start, true);

    /// <summary>
    /// The same with several kinds in one window. Another kind changes the ending of the name, and a name typed with the ending of another kind chooses that one.
    /// The window begins with the kind of the last time for this purpose.
    /// </summary>
    /// <param name="kinds">In the order of the list, the usual one first. Two kinds can have the same ending, such as two sorts of PDF.</param>
    /// <returns>The full path with the kind, or null when the person cancelled. Nothing is written.</returns>
    public static NewFile? SaveFile(string purpose, string name, IReadOnlyList<FileKind> kinds, string title = "", string start = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentOutOfRangeException.ThrowIfZero(kinds.Count);
        string last = Kinds.GetValueOrDefault(purpose) ?? AppStart.Current?.Data.Get("kind." + purpose, "") ?? "";
        var kind = int.TryParse(last, out int place) && place >= 0 && place < kinds.Count ? kinds[place] : kinds[0];
        while (true)
        {
            var dialog = new SaveFileDialog
            {
                FileName = Named(name, kind, kinds), InitialDirectory = Start(purpose, start, folder: false), OverwritePrompt = true, AddExtension = true,
                Filter = string.Join('|', kinds.Select(each => each.Entry)), FilterIndex = kinds.ToList().IndexOf(kind) + 1, DefaultExt = kind.Endings.FirstOrDefault() ?? ""
            };
            if (title.Length > 0) dialog.Title = title;
            if (!Ask(dialog)) return null;
            var (file, found) = Settle(dialog.FileName, kinds[Math.Clamp(dialog.FilterIndex, 1, kinds.Count) - 1], kinds);
            if (file != dialog.FileName && File.Exists(file))
            {
                // Windows asked about another name. With the right one it opens again, so that nothing is replaced without a question.
                (start, name, kind) = (file, Path.GetFileName(file), found);
                continue;
            }
            Keep(purpose, file);
            // Its place in the list. Its words are others in another language, and two kinds can have the same ending.
            Kinds[purpose] = kinds.ToList().IndexOf(found).ToString(CultureInfo.InvariantCulture);
            AppStart.Current?.Data.Set("kind." + purpose, Kinds[purpose]);
            return new NewFile(file, found);
        }
    }

    /// <summary>The name with the ending of this kind. An ending counts as one only when a kind of the list has it, so "Backup 2026.12.24" stays whole.</summary>
    internal static string Named(string name, FileKind kind, IReadOnlyList<FileKind> kinds)
    {
        if (name.Length == 0 || kind.Fits(name)) return name;
        string? ending = kinds.SelectMany(each => each.Endings).Where(each => name.EndsWith("." + each, StringComparison.OrdinalIgnoreCase)).MaxBy(each => each.Length);
        return (ending is null ? name : name[..^(ending.Length + 1)]) + "." + kind.Endings[0];
    }

    /// <summary>
    /// The kind that belongs to a name. Windows adds the ending of the chosen kind to a name whose own ending it does not know. When that one belongs to another kind of the list,
    /// the person meant that kind, and the addition goes away again.
    /// </summary>
    internal static (string File, FileKind Kind) Settle(string file, FileKind chosen, IReadOnlyList<FileKind> kinds)
    {
        FileKind? Other(string path) => kinds.Where(each => each.Endings.Count > 0 && each.Fits(path)).FirstOrDefault();
        if (chosen.Endings.Count == 0 || !chosen.Fits(file)) return (file, Other(file) ?? chosen);
        string stem = file[..^(chosen.Endings.First(ending => file.EndsWith("." + ending, StringComparison.OrdinalIgnoreCase)).Length + 1)];
        if (chosen.Fits(stem) || Other(stem) is not { } meant) return (file, chosen);
        using var known = Registry.ClassesRoot.OpenSubKey(Path.GetExtension(stem));
        return known is null ? (stem, meant) : (file, chosen);
    }

    internal static string? Save(string purpose, string name, FileKind? kind, string title, string start, bool asks)
    {
        var dialog = new SaveFileDialog { FileName = name, OverwritePrompt = asks, InitialDirectory = Start(purpose, start, folder: false) };
        if (kind is not null) dialog.Filter = kind.Filter;
        if (kind is { Endings: [var ending, ..] }) (dialog.DefaultExt, dialog.AddExtension) = (ending, true);
        if (title.Length > 0) dialog.Title = title;
        if (!Ask(dialog)) return null;
        Keep(purpose, dialog.FileName);
        return dialog.FileName;
    }

    private static string[] Open(string purpose, FileKind? kind, string title, string start, bool several)
    {
        var dialog = new OpenFileDialog { Multiselect = several, CheckFileExists = true, InitialDirectory = Start(purpose, start, folder: false) };
        if (kind is not null) dialog.Filter = kind.Filter;
        if (title.Length > 0) dialog.Title = title;
        if (!Ask(dialog) || dialog.FileNames.Length == 0) return [];
        Keep(purpose, dialog.FileNames[0]);
        return dialog.FileNames;
    }

    private static bool Ask(CommonDialog dialog)
    {
        var windows = Application.Current?.Windows.OfType<Window>().Where(window => window.IsVisible).ToArray() ?? [];
        var owner = windows.FirstOrDefault(window => window.IsActive) ?? windows.FirstOrDefault();
        return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true;
    }

    /// <summary>The folder that this purpose begins with. Empty the first time.</summary>
    public static string LastFolder(string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        return Folders.GetValueOrDefault(purpose) ?? AppStart.Current?.Data.Get("folder." + purpose, "") ?? "";
    }

    /// <summary>Begin with this folder the next time, for example after files were dropped.</summary>
    public static void Remember(string purpose, string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (string.IsNullOrWhiteSpace(folder)) return;
        Folders[purpose] = folder;
        AppStart.Current?.Data.Set("folder." + purpose, folder);
    }

    /// <summary>Remember the folder around a file.</summary>
    internal static void Keep(string purpose, string file) => Remember(purpose, Path.GetDirectoryName(file) ?? "");

    /// <summary>
    /// Where the window opens. Windows would wait half a minute for a network drive that is gone, so one that does not answer at once is left out.
    /// </summary>
    private static string Start(string purpose, string wanted, bool folder)
    {
        foreach (string path in (string[])[wanted, LastFolder(purpose)])
        {
            if (!Path.IsPathFullyQualified(path)) continue;
            var found = Task.Run(() => Directory.Exists(path) ? folder && path == wanted ? Path.GetDirectoryName(path) ?? path : path : Path.GetDirectoryName(path) is { } around && Directory.Exists(around) ? around : null);
            if (found.Wait(TimeSpan.FromMilliseconds(400)) && found.Result is { } start) return start;
        }
        return "";
    }
}
