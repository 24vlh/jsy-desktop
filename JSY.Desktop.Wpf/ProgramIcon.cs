using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Jsy.Desktop;

/// <summary>
/// The icon that is built into the program. Windows reads it much faster than WPF reads an icon file, and an application names it only once, as ApplicationIcon in its project.
/// </summary>
internal static class ProgramIcon
{
    // These sizes are in every icon of ours. Windows would stretch another one, and WPF scales a larger one better.
    private static readonly int[] Sizes = [16, 20, 24, 32, 48, 64, 256];
    private static readonly Dictionary<int, ImageSource?> Known = [];

    /// <summary>In at least this size. Null when the program has none.</summary>
    public static ImageSource? At(double pixels)
    {
        int size = Array.Find(Sizes, each => each >= pixels) is > 0 and var next ? next : Sizes[^1];
        if (!Known.TryGetValue(size, out var icon)) Known[size] = icon = Files().Select(file => Read(file, size)).FirstOrDefault(read => read is not null);
        return icon;
    }

    /// <summary>What Windows shows for a program without an icon of its own. For a place that must never be empty.</summary>
    public static ImageSource Usual() => Picture(LoadIconW(0, 32512));

    /// <summary>
    /// The application first, because in a test another program runs it. Words and help can come from a library without an icon, so the program that began is asked after it.
    /// Only a single file has no file for its parts. Everywhere else the program of the process can be the one of .NET, and its icon belongs to somebody else.
    /// </summary>
    private static IEnumerable<string> Files()
    {
        if (AppStart.Current?.Options.From?.Location is { Length: > 0 } own) yield return own;
        if (Assembly.GetEntryAssembly()?.Location is { Length: > 0 } first) yield return first;
        else if (Environment.ProcessPath is { } program) yield return program;
    }

    public static BitmapSource? Read(string file, int size)
    {
        if (PrivateExtractIconsW(file, 0, size, size, out nint icon, out _, 1, 0) != 1 || icon == 0) return null;
        try { return Picture(icon); }
        finally { DestroyIcon(icon); }
    }

    private static BitmapSource Picture(nint icon)
    {
        var picture = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        picture.Freeze();
        return picture;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int PrivateExtractIconsW(string file, int number, int wide, int high, out nint icon, out int id, int count, int flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern nint LoadIconW(nint program, nint name);
}
