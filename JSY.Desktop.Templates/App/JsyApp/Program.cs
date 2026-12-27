using Jsy.Desktop;

namespace JsyApp;

public static class Program
{
    /// <summary>The tests start the application with the same options and another folder.</summary>
    public static AppOptions Options { get; } = new("JSY Desktop Gallery") { Accent = Accent.AppAccent, From = typeof(Program).Assembly };

    [STAThread]
    private static int Main(string[] arguments) => AppStart.Run(Options, arguments, app => new MainWindow(app));
}
