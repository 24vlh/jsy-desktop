using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Jsy.Desktop.Testing;

/// <summary>
/// Files without a path, as a mail program or a ZIP folder hands them over: a list of names, and the content of each one on request.
/// Real programs give the content as a stream or as memory. Here the files take turns, so a check with two files tries both ways.
/// </summary>
internal sealed class HandedOver((string Name, byte[] Content)[] files) : IDataObject
{
    [DllImport("kernel32.dll")] private static extern nint GlobalAlloc(uint how, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint memory);
    [DllImport("shlwapi.dll")] private static extern nint SHCreateMemStream(byte[] start, uint size);
    [DllImport("shell32.dll")] private static extern int SHCreateStdEnumFmtEtc(uint count, FORMATETC[] formats, out IEnumFORMATETC list);

    private const int WrongFormat = unchecked((int)0x80040064), WrongPlace = unchecked((int)0x80040068), WrongMedium = unchecked((int)0x80040069), NotHere = unchecked((int)0x80004001), NoAdvice = unchecked((int)0x80040003);
    private static readonly short List = (short)System.Windows.DataFormats.GetDataFormat("FileGroupDescriptorW").Id, Content = (short)System.Windows.DataFormats.GetDataFormat("FileContents").Id;

    private static TYMED Way(int place) => place % 2 == 0 ? TYMED.TYMED_ISTREAM : TYMED.TYMED_HGLOBAL;

    public int QueryGetData(ref FORMATETC format)
    {
        if (format.cfFormat == List) return format.tymed.HasFlag(TYMED.TYMED_HGLOBAL) ? 0 : WrongMedium;
        if (format.cfFormat != Content) return WrongFormat;
        // Somebody who only asks whether there is content names no file.
        if (format.lindex >= files.Length) return WrongPlace;
        return format.lindex < 0 || format.tymed.HasFlag(Way(format.lindex)) ? 0 : WrongMedium;
    }

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        int answer = format.cfFormat == Content && format.lindex < 0 ? WrongPlace : QueryGetData(ref format);
        if (answer != 0) Marshal.ThrowExceptionForHR(answer);
        medium = default;
        if (format.cfFormat == Content && Way(format.lindex) == TYMED.TYMED_ISTREAM)
            (medium.tymed, medium.unionmember) = (TYMED.TYMED_ISTREAM, SHCreateMemStream(files[format.lindex].Content, (uint)files[format.lindex].Content.Length));
        else
            (medium.tymed, medium.unionmember) = (TYMED.TYMED_HGLOBAL, Memory(format.cfFormat == List ? Names() : files[format.lindex].Content));
    }

    /// <summary>FILEGROUPDESCRIPTORW: how many, and for each its size and its name.</summary>
    private byte[] Names()
    {
        const int one = 592;
        byte[] all = new byte[4 + files.Length * one];
        BitConverter.TryWriteBytes(all, files.Length);
        for (int i = 0; i < files.Length; i++)
        {
            var entry = all.AsSpan(4 + i * one, one);
            BitConverter.TryWriteBytes(entry, 0x40);
            BitConverter.TryWriteBytes(entry[68..], files[i].Content.Length);
            Encoding.Unicode.GetBytes(files[i].Name, entry[72..(one - 2)]);
        }
        return all;
    }

    private static nint Memory(byte[] bytes)
    {
        nint memory = GlobalAlloc(2, (nuint)Math.Max(1, bytes.Length));
        Marshal.Copy(bytes, 0, GlobalLock(memory), bytes.Length);
        GlobalUnlock(memory);
        return memory;
    }

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
    {
        FORMATETC Of(short format, TYMED way) => new() { cfFormat = format, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = way };
        Marshal.ThrowExceptionForHR(SHCreateStdEnumFmtEtc(2, [Of(List, TYMED.TYMED_HGLOBAL), Of(Content, TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL)], out var list));
        return list;
    }

    public int GetCanonicalFormatEtc(ref FORMATETC asked, out FORMATETC given)
    {
        given = asked;
        return NotHere;
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => Marshal.ThrowExceptionForHR(NotHere);
    public void SetData(ref FORMATETC format, ref STGMEDIUM medium, bool release) => Marshal.ThrowExceptionForHR(NotHere);

    public int DAdvise(ref FORMATETC format, ADVF how, IAdviseSink listener, out int connection)
    {
        connection = 0;
        return NoAdvice;
    }

    public void DUnadvise(int connection) => Marshal.ThrowExceptionForHR(NoAdvice);

    public int EnumDAdvise(out IEnumSTATDATA? list)
    {
        list = null;
        return NoAdvice;
    }
}
