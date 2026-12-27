using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;

namespace Jsy.Desktop;

/// <summary>
/// A file that somebody dropped. From a folder it has a path. From a mail program, a browser or a ZIP folder it has only a name and its content,
/// which stays in memory: nothing is written to a temporary folder.
/// </summary>
public sealed class TakenFile
{
    private readonly byte[]? content;

    private TakenFile(string name, string path, byte[]? content, string problem) => (Name, Path, this.content, Problem) = (name, path, content, problem);

    /// <summary>A file with a path.</summary>
    public static TakenFile At(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new(System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path, path, null, "");
    }

    /// <summary>A file that exists only in memory.</summary>
    public static TakenFile InMemory(string name, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(content);
        return new(name, "", content, "");
    }

    internal static TakenFile Failed(string name, string problem) => new(name, "", null, problem);

    /// <summary>The name with its ending, never a path.</summary>
    public string Name { get; }

    /// <summary>Where it is. Empty for a file that is only in memory.</summary>
    public string Path { get; }

    /// <summary>Why the other program did not hand it over, in words. Empty when all is well.</summary>
    public string Problem { get; }

    /// <summary>It has no path, so only <see cref="Open"/> gives its content.</summary>
    public bool IsInMemory => Path.Length == 0;

    /// <summary>In bytes. A file with a path is asked now.</summary>
    public long Size => content?.LongLength ?? (IsInMemory ? 0 : new FileInfo(Path).Length);

    /// <summary>Read it, wherever it is.</summary>
    public Stream Open() => Problem.Length > 0 ? throw new IOException(Problem) : content is not null ? new MemoryStream(content, false) : new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}

/// <summary>
/// Reads what is dragged. Files of a folder come as paths. Everything else comes as a list of names and one content for each, the formats FileGroupDescriptorW and FileContents of Windows.
/// </summary>
internal static class Dragged
{
    /// <summary>More than this at once is refused, because it stands in memory.</summary>
    private const long MostBytes = 200L << 20;
    private const int MostFiles = 1000, EntryBytes = 592;
    private const string List = "FileGroupDescriptorW", Content = "FileContents";

    [DllImport("ole32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nuint GlobalSize(nint memory);

    /// <summary>The paths of files in a folder, or null.</summary>
    public static string[]? Paths(System.Windows.IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files : null;

    /// <summary>A file without a path, as the other program describes it. Its place in the list leads to its content.</summary>
    public readonly record struct Entry(string Name, int Place, long? Size);

    /// <summary>The files that have no path, or null. It is asked while they are held.</summary>
    public static Entry[]? Entries(System.Windows.IDataObject data)
    {
        if (!data.GetDataPresent(List)) return null;
        try
        {
            if (data.GetData(List) is not MemoryStream list) return null;
            byte[] bytes = list.ToArray();
            if (bytes.Length < 4) return null;
            int count = Math.Min(BitConverter.ToInt32(bytes), MostFiles);
            var entries = new List<Entry>();
            for (int i = 0; i < count && 4 + (i + 1) * EntryBytes <= bytes.Length; i++)
            {
                // The structure FILEDESCRIPTORW: flags, at 36 the attributes, at 64 the size, at 72 the name.
                var one = bytes.AsSpan(4 + i * EntryBytes, EntryBytes);
                int known = BitConverter.ToInt32(one);
                bool isFolder = (known & 0x4) != 0 && (BitConverter.ToInt32(one[36..]) & (int)FileAttributes.Directory) != 0;
                if (isFolder) continue;
                long? size = (known & 0x40) != 0 ? (long)BitConverter.ToUInt32(one[64..]) << 32 | BitConverter.ToUInt32(one[68..]) : null;
                string name = MemoryMarshal.Cast<byte, char>(one[72..]).ToString();
                int end = name.IndexOf('\0');
                entries.Add(new(Safe(end >= 0 ? name[..end] : name), i, size));
            }
            return entries.Count > 0 ? [.. entries] : null;
        }
        catch (COMException) { return null; }
    }

    /// <summary>The other program names its files. A name that is a path would lead somewhere else, so only its end counts.</summary>
    private static string Safe(string name)
    {
        name = name[(name.LastIndexOfAny(['\\', '/', ':']) + 1)..].Trim().TrimEnd('.');
        foreach (char wrong in Path.GetInvalidFileNameChars()) name = name.Replace(wrong, '_');
        return name.Length > 0 ? name : Lang.Say("drop.noName");
    }

    /// <summary>Read the content now. The other program may take it back when the drop ends.</summary>
    public static IReadOnlyList<TakenFile> Read(System.Windows.IDataObject data, IReadOnlyList<Entry> entries)
    {
        var files = new List<TakenFile>();
        long room = MostBytes;
        foreach (var (name, place, size) in entries)
        {
            try
            {
                byte[]? content = size > room ? null : Read(data, place, size, room);
                if (content is null) files.Add(TakenFile.Failed(name, Lang.Say("drop.tooLarge", Lang.Size(MostBytes))));
                else
                {
                    room -= content.LongLength;
                    files.Add(TakenFile.InMemory(name, content));
                }
            }
            catch (Exception problem) when (problem is COMException or IOException or InvalidCastException or NotSupportedException or ArgumentException or OutOfMemoryException)
            {
                files.Add(TakenFile.Failed(name, Lang.Say("drop.notGiven")));
            }
        }
        return files;
    }

    /// <summary>Null when it is larger than the room that is left.</summary>
    private static byte[]? Read(System.Windows.IDataObject data, int place, long? known, long room)
    {
        // Only this interface can ask for the content of one file out of several.
        if (data is not System.Runtime.InteropServices.ComTypes.IDataObject source) throw new NotSupportedException();
        var wanted = new FORMATETC { cfFormat = (short)DataFormats.GetDataFormat(Content).Id, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = place, tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL };
        source.GetData(ref wanted, out var medium);
        try
        {
            if (medium.tymed == TYMED.TYMED_HGLOBAL)
            {
                // Windows rounds the size of its memory up, so the size in the list is the true one.
                long size = checked((long)GlobalSize(medium.unionmember));
                if (known is { } exact && exact <= size) size = exact;
                if (size > room) return null;
                byte[] bytes = new byte[size];
                nint start = GlobalLock(medium.unionmember);
                if (start == 0) throw new IOException();
                try { Marshal.Copy(start, bytes, 0, bytes.Length); }
                finally { GlobalUnlock(medium.unionmember); }
                return bytes;
            }
            if (medium.tymed != TYMED.TYMED_ISTREAM) throw new NotSupportedException();
            var stream = (IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
            try { return Read(stream, room); }
            finally { Marshal.ReleaseComObject(stream); }
        }
        finally { ReleaseStgMedium(ref medium); }
    }

    private static byte[]? Read(IStream stream, long room)
    {
        // Some programs hand over a stream that stands at its end. Others can't go back.
        try { stream.Seek(0, 0, 0); }
        catch (Exception problem) when (problem is COMException or NotImplementedException) { }
        using var all = new MemoryStream();
        byte[] part = new byte[1 << 20];
        nint got = Marshal.AllocCoTaskMem(4);
        try
        {
            while (true)
            {
                Marshal.WriteInt32(got, 0);
                stream.Read(part, part.Length, got);
                int read = Marshal.ReadInt32(got);
                if (read <= 0) return all.ToArray();
                if (all.Length + read > room) return null;
                all.Write(part, 0, read);
            }
        }
        finally { Marshal.FreeCoTaskMem(got); }
    }
}
