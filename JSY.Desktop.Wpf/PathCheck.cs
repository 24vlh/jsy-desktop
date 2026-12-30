using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Jsy.Desktop;

/// <summary>What a <see cref="PathField"/> asks for.</summary>
public enum PathMode { File, Files, Folder, NewFile }

/// <summary>What a path has to fulfil.</summary>
/// <param name="Needs">The room that is needed, in bytes.</param>
/// <param name="Writes">Something will be written into the folder.</param>
/// <param name="MayBeNew">The folder does not have to exist, because the application makes it.</param>
internal sealed record PathRules(PathMode Mode, FileKind? Kind, long Needs, bool Writes, bool MayReplace, bool MayBeNew);

/// <summary>Looks at paths away from the thread of the window. It opens nothing for writing and changes nothing.</summary>
internal static class PathCheck
{
    /// <summary>Questions that still wait for their drive. The next one waits behind them, so a dead drive holds one thread and not many.</summary>
    private static readonly ConcurrentDictionary<string, Task> Open = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whom it asks about drives, folders and files. JSY.Desktop.Testing puts an invented computer in its place.</summary>
    internal static Drives Drives { get; set; } = new();

    /// <returns>What is wrong, or what was found.</returns>
    public static async Task<(string Error, string Good)> Look(IReadOnlyList<string> paths, PathRules rules, TimeSpan limit, CancellationToken cancel)
    {
        if (paths.FirstOrDefault(path => !Path.IsPathFullyQualified(path)) is not null) return (Lang.Say("path.whole"), "");
        string root = Path.GetPathRoot(paths[0]) ?? paths[0], place = root.TrimEnd('\\');
        var silent = (Lang.Say("path.silent", place), "");
        async Task<bool> Ends(Task question)
        {
            bool ended = await Task.WhenAny(question, Task.Delay(limit, cancel)) == question;
            cancel.ThrowIfCancellationRequested();
            return ended;
        }
        if (Open.TryGetValue(root, out var before) && !await Ends(before)) return silent;
        // Its own thread, because one that waits for a dead drive cannot be stopped.
        var work = Task.Factory.StartNew(() => Look(paths, rules, root), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Open[root] = work;
        return await Ends(work) ? await work : silent;
    }

    private static (string Error, string Good) Look(IReadOnlyList<string> paths, PathRules rules, string root)
    {
        try
        {
            if (!Drives.HasRoot(root)) return (Lang.Say("path.noDrive", root.TrimEnd('\\')), "");
            // Windows would answer such a name with a sentence of its own, for every question.
            if (paths.Any(HasWrongName)) return (Lang.Say("path.letters"), "");
            string first = paths[0];
            if (rules.Mode == PathMode.Folder) return Folder(first, rules);
            if (rules.Mode == PathMode.NewFile) return NewFile(first, rules);
            long size = 0;
            foreach (string path in paths)
            {
                string name = Path.GetFileName(path);
                string Of(string key) => paths.Count == 1 ? Lang.Say(key) : $"{name}: {Lang.Say(key)}";
                if (Drives.Attributes(path) is not { } found) return (Of("path.noFile"), "");
                if (found.HasFlag(FileAttributes.Directory)) return (Of("path.isFolder"), "");
                if (rules.Kind?.Fits(path) == false) return (Kind(rules.Kind, "path.kind"), "");
                if (Drives.Refused(path, Drives.Read) is { } key) return (Of(key == "path.noAccess" ? "path.noRead" : key), "");
                size += Drives.Length(path);
            }
            return ("", paths.Count == 1 ? Lang.Size(size) : $"{Lang.Count("files", paths.Count)}, {Lang.Size(size)}");
        }
        catch (UnauthorizedAccessException) { return (Lang.Say("path.noAccess"), ""); }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return (Job.InWords(error), ""); }
    }

    private static (string, string) Folder(string path, PathRules rules)
    {
        if (Drives.Attributes(path) is not { } found) return rules.MayBeNew ? NewFolder(path, rules) : (Lang.Say("path.noFolder"), "");
        if (!found.HasFlag(FileAttributes.Directory)) return (Lang.Say("path.isFile"), "");
        if (Drives.Refused(path, rules.Writes || rules.Needs > 0 ? Drives.Write : Drives.Read) is { } key) return (Lang.Say(key == "path.noAccess" && (rules.Writes || rules.Needs > 0) ? "path.noWrite" : key), "");
        return Room(path, rules, rules.Writes || rules.Needs > 0);
    }

    /// <summary>What decides is the folder above that exists: it has to take a new folder, and its drive has the room.</summary>
    private static (string, string) NewFolder(string path, PathRules rules)
    {
        string? around = path.TrimEnd('\\', '/');
        FileAttributes? found = null;
        while (around is not null && (found = Drives.Attributes(around)) is null)
            around = Path.GetDirectoryName(around);
        if (around is null) return (Lang.Say("path.noFolder"), "");
        if (!found!.Value.HasFlag(FileAttributes.Directory)) return (Lang.Say("path.isFile"), "");
        if (Drives.Refused(around, Drives.Add) is { } key) return (Lang.Say(key == "path.noAccess" ? "path.noWrite" : key), "");
        var (error, good) = Room(around, rules, true);
        return (error, error.Length == 0 ? $"{Lang.Say("path.new")} {good}".TrimEnd() : good);
    }

    private static (string, string) NewFile(string path, PathRules rules)
    {
        string name = Path.GetFileName(path);
        if (name.Length == 0) return (Lang.Say("path.noName"), "");
        string around = Path.GetDirectoryName(path)!;
        if (Drives.Attributes(around) is not { } folder)
            return !rules.MayBeNew ? (Lang.Say("path.noFolder"), "") : rules.Kind?.Fits(path) == false ? (Kind(rules.Kind, "path.ending"), "") : NewFolder(around, rules);
        if (!folder.HasFlag(FileAttributes.Directory)) return (Lang.Say("path.isFile"), "");
        var there = Drives.Attributes(path);
        if (there?.HasFlag(FileAttributes.Directory) == true) return (Lang.Say("path.noName"), "");
        if (rules.Kind?.Fits(path) == false) return (Kind(rules.Kind, "path.ending"), "");
        if (there is not null && !rules.MayReplace) return (Lang.Say("path.exists"), "");
        if (Drives.Refused(there is null ? around : path, Drives.Write) is { } key) return (Lang.Say(key == "path.noAccess" ? "path.noWrite" : key), "");
        var (error, good) = Room(around, rules, true);
        return (error, error.Length == 0 && there is not null ? $"{Lang.Say("path.replaces")} {good}".TrimEnd() : good);
    }

    /// <summary>A name in this path that Windows can't give to anything. The drive before the names has signs of its own.</summary>
    private static bool HasWrongName(string path) => path[(Path.GetPathRoot(path)?.Length ?? 0)..].Split('\\', '/').Any(name => name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);

    private static string Kind(FileKind kind, string key) => Lang.Say(key, kind.List);

    /// <summary>A share can keep how much room it has to itself. Then there is nothing to say.</summary>
    private static (string, string) Room(string folder, PathRules rules, bool says)
    {
        if (!says || Drives.Free(folder) is not { } free) return ("", Lang.Say("path.found"));
        return free < (ulong)Math.Max(0, rules.Needs) ? (Lang.Say("path.room", Lang.Size(rules.Needs), Lang.Size(free)), "") : ("", Lang.Say("path.free", Lang.Size(free)));
    }

}

/// <summary>What the computer says about a path. Every question can wait for a drive, so none is asked on the thread of the window.</summary>
internal class Drives
{
    // The right to read a file or to see what is in a folder, the right to write a file or to put a new one into a folder, and the right to put a new folder there. Everybody has the last one on C:, and not the second.
    public const uint Read = 1, Write = 2, Add = 4;

    public virtual bool HasRoot(string root) => Directory.Exists(root);

    public virtual long Length(string file) => new FileInfo(file).Length;

    /// <summary>The bytes that this person may still use there. Null when nobody says.</summary>
    public virtual ulong? Free(string folder) => GetDiskFreeSpaceExW(folder.EndsWith('\\') ? folder : folder + "\\", out ulong free, 0, 0) ? free : null;

    /// <summary>Null when there is nothing.</summary>
    public virtual FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    /// <summary>Ask Windows for a right without using it. Null when it is given, otherwise the words.</summary>
    public virtual string? Refused(string path, uint right)
    {
        // Others may do everything meanwhile (7). It has to exist (3). The last value lets a folder be opened too.
        path = Path.GetFullPath(path);
        // Windows takes a long path only in this form.
        if (path.Length > 247 && !path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC" + path[1..] : @"\\?\" + path;
        using var handle = CreateFileW(path, right, 7, 0, 3, 0x02000000, 0);
        if (!handle.IsInvalid) return null;
        return Marshal.GetLastPInvokeError() switch
        {
            5 => "path.noAccess",
            19 => "path.readOnly",
            32 or 33 => "job.inuse",
            _ => "path.noAnswer"
        };
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string path, uint right, uint share, nint security, uint how, uint flags, nint template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetDiskFreeSpaceExW(string folder, out ulong free, nint total, nint allFree);
}
