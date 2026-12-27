using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// Copies a secret so that Windows keeps it out of the clipboard history and the cloud, and takes it back after a time.
/// Use it from the thread of the window.
/// </summary>
public static class SafeClipboard
{
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private static DispatcherTimer? clock;
    private static uint ours;

    /// <summary>False when another program holds the clipboard. Then nothing was copied.</summary>
    /// <param name="time">How long it stays, for example a minute. It is also taken back when the application ends. What another program copied meanwhile stays.</param>
    public static bool Copy(string text, TimeSpan time)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
        if (!Put(text, isSecret: true)) return false;
        // Every change of the clipboard gives it another number, so nobody has to read what others copied.
        ours = GetClipboardSequenceNumber();
        if (clock is null)
        {
            clock = Clocks.New();
            clock.Tick += (_, _) => TakeBack();
            if (Application.Current is { } app) app.Exit += (_, _) => TakeBack();
        }
        clock.Stop();
        clock.Interval = time;
        clock.Start();
        return true;
    }

    /// <summary>Every copy of the library goes this way. False when another program holds the clipboard, which Windows then says after a second of trying.</summary>
    internal static bool Put(string text, bool isSecret)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text, !isSecret);
        // Programs that keep a history look for these names. The content of the first one does not matter, a zero in the others means no.
        if (isSecret)
            foreach (string name in (string[])["ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard"])
                data.SetData(name, new MemoryStream(new byte[4]), false);
        try
        {
            Clipboard.SetDataObject(data, true);
            return true;
        }
        catch (ExternalException) { return false; }
    }

    /// <summary>Clear the clipboard now, when the secret is still in it.</summary>
    public static void TakeBack()
    {
        clock?.Stop();
        if (ours == 0 || GetClipboardSequenceNumber() != ours)
        {
            ours = 0;
            return;
        }
        try
        {
            Clipboard.Clear();
            ours = 0;
        }
        catch (ExternalException)
        {
            // Another program looks into the clipboard at this moment.
            if (clock is null) return;
            clock.Interval = TimeSpan.FromSeconds(1);
            clock.Start();
        }
    }
}
