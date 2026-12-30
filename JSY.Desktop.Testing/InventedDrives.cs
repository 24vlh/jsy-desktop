using System.IO;

namespace Jsy.Desktop.Testing;

/// <summary>
/// The drives, folders and files of an invented computer. While it is there, every <c>PathField</c> asks it and never the real one,
/// so a test says the same on every computer, and a picture shows no drive or room of the one that made it.
/// Dispose it to ask the real computer again. The paths take capital and small letters alike.
/// </summary>
/// <example><code>using var drives = new InventedDrives().Drive("D:", 412_000_000_000).Folder(@"D:\Linux").File(@"D:\Linux\Debian.tar", 1_200_000_000);</code></example>
public sealed class InventedDrives : IDisposable
{
    private readonly Drives before = PathCheck.Drives;
    private readonly Invented now = new();

    /// <summary>A computer without any drive. Add what the test needs.</summary>
    public InventedDrives() => PathCheck.Drives = now;

    /// <summary>A drive or a share with its room.</summary>
    /// <param name="root">For example "D:" or "\\\\nas\\backup".</param>
    /// <param name="free">The free bytes. Null when it says nothing about its room, as some shares do.</param>
    public InventedDrives Drive(string root, long? free = null) => Do(() => now.Roots[Invented.Plain(root)] = free);

    /// <summary>It is no longer connected. What lies on it goes with it.</summary>
    public InventedDrives Gone(string root) => Do(() => now.Roots.Remove(Invented.Plain(root)));

    /// <summary>A folder and those around it.</summary>
    public InventedDrives Folder(string path, bool mayWrite = true) => Do(() =>
    {
        for (string? around = Path.GetDirectoryName(Invented.Plain(path)); around is not null; around = Path.GetDirectoryName(around)) now.Folders.TryAdd(Invented.Plain(around), true);
        now.Folders[Invented.Plain(path)] = mayWrite;
    });

    /// <summary>A file, and the folder in which it lies.</summary>
    public InventedDrives File(string path, long size)
    {
        if (Path.GetDirectoryName(path) is { } around) Do(() => now.Folders.TryAdd(Invented.Plain(around), true));
        return Do(() => now.Files[Invented.Plain(path)] = size);
    }

    /// <summary>From now on the real computer answers again.</summary>
    public void Dispose() => PathCheck.Drives = before;

    private InventedDrives Do(Action change)
    {
        lock (now) change();
        return this;
    }

    private sealed class Invented : Drives
    {
        public Dictionary<string, long?> Roots { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, bool> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>One way to write a path, without the sign at its end.</summary>
        public static string Plain(string path) => path.Replace('/', '\\').TrimEnd('\\');

        private static string RootOf(string path) => Plain(Path.GetPathRoot(path.Length == 2 && path[1] == ':' ? path + '\\' : path) ?? "");

        public override bool HasRoot(string root) { lock (this) return Roots.ContainsKey(Plain(root)); }

        public override long Length(string file) { lock (this) return Files[Plain(file)]; }

        public override ulong? Free(string folder) { lock (this) return Roots.GetValueOrDefault(RootOf(folder)) is { } free ? (ulong)free : null; }

        public override FileAttributes? Attributes(string path)
        {
            lock (this)
            {
                if (!Roots.ContainsKey(RootOf(path))) return null;
                if (Files.ContainsKey(Plain(path))) return FileAttributes.Normal;
                return Folders.ContainsKey(Plain(path)) || Roots.ContainsKey(Plain(path)) ? FileAttributes.Directory : null;
            }
        }

        public override string? Refused(string path, uint right) { lock (this) return right == Read || Folders.GetValueOrDefault(Plain(path), true) ? null : "path.noAccess"; }
    }
}
