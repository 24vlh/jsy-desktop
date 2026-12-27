using Jsy.Desktop;

namespace Gallery;

internal static class Program
{
    /// <summary>Send the example message and end, as an automatic task would do it.</summary>
    private const string Tells = "--tell";

    private static readonly AppOptions Options = new("JSY Desktop Gallery");

    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is not [Tells]) return AppStart.Run(Options, arguments, app => new GalleryWindow(app));
        AppStart.Speak(Options);
        return PagesPage.Tell() ? 0 : 1;
    }
}
