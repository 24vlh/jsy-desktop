using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Baml2006;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace Jsy.Desktop;

/// <summary>How an application starts. The settings of the person count more than the values here.</summary>
/// <param name="Name">The name of the application, for example "WSL Manager".</param>
public sealed record AppOptions(string Name)
{
    public Appearance Look { get; init; } = Appearance.System;
    public Accent Accent { get; init; } = Accent.Rust;
    public bool Compact { get; init; } = true;

    /// <summary>Whether the window opens where it was the last time. The person can change it with <see cref="SettingsPage.Place"/>.</summary>
    public bool RemembersPlace { get; init; } = true;

    /// <summary>"en" or "ro". Empty takes the language of Windows.</summary>
    public string LanguageCode { get; init; } = "";

    /// <summary>
    /// Where the files of the application are embedded: words as "Words/*.json" in the form of <see cref="Lang.Add(string)"/>, help as "Help/en/*.md" and licences as "Licences/*.txt".
    /// A test names the application here, because the program that runs is the test.
    /// </summary>
    public Assembly? From { get; init; } = Assembly.GetEntryAssembly();

    /// <summary>More words as JSON, for an application that keeps them somewhere else.</summary>
    public string Words { get; init; } = "";

    /// <summary>For the details of an error and for About. Without it the version of the application's own file counts.</summary>
    public string Version { get => field ?? From?.GetName().Version?.ToString(3) ?? ""; init; }

    /// <summary>A second start from the same folder hands its files to the first one and ends.</summary>
    public bool OnlyOne { get; init; } = true;

    /// <summary>Another folder than Data beside the program, for example in a test. What Windows keeps then stays as it is after the folder of the program was moved.</summary>
    public string? DataFolder { get; init; }

    /// <summary>
    /// Show an unexpected error in the window of the application and return true. Return false for the usual window. The log has it already.
    /// After some errors the application ends when this returns.
    /// </summary>
    public Func<Exception, bool>? ShowError { get; init; }
}

/// <summary>
/// Starts an application in the right order: one instance, settings, language, colours, window. Its window draws only once, in the look that was saved. In another language the window is made again, in the same place.
/// An unexpected error goes to the log and is shown in words, and the application goes on when that is safe.
/// </summary>
public static class AppStart
{
    /// <summary>
    /// For the entry that starts the application together with Windows, behind the program: it then begins beside the clock, without its window.
    /// A press on the sign or a start by hand brings the window. An application without a <see cref="AppShell.Sign"/> shows its window at once, because nothing else would lead to it.
    /// What works without the window belongs to the place where the window is made and not into its Loaded, which waits until somebody sees it.
    /// </summary>
    public const string Quietly = "--quietly";

    /// <summary>In front of the link that a message of Windows opens. See <see cref="WindowsMessages"/>.</summary>
    internal const string LeadsTo = "--at=";

    /// <summary>The application that runs, or null before the start and in a test without one.</summary>
    public static AppStarted? Current { get; private set; }

    /// <summary>
    /// The whole program: <c>[STAThread] static int Main(string[] arguments) =&gt; AppStart.Run(new("My app"), arguments, app =&gt; new MainWindow(app));</c>
    /// </summary>
    /// <returns>0, or 1 when the application had to close because of an error.</returns>
    public static int Run(AppOptions options, string[] arguments, Func<AppStarted, Window> make)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(make);
        // Before the first window, also before the sign of a slow start.
        NativeFiles.OnlyFromWindows();
        // The sign has a thread of its own, so it comes after them.
        MakeListsOfWpf();
        // Nobody waits for a program that Windows started by itself.
        if (!arguments.Contains(Quietly)) StartSign.Begin(options.Name);
        try { return Work(options, arguments, make); }
        finally { StartSign.End(); }
    }

    private static bool hasLists;

    /// <summary>
    /// WPF keeps three lists of the parts of a program. While it makes one, .NET already tells it of every part that is loaded, a moment before the list is there. A part that another thread loads
    /// in that moment ends the program (<c>XamlSchemaContext.InitializeAssemblyLoadHook</c> in .NET 10). So all three are made while the start has only this thread. Whoever adds a thread to the start begins it after this.
    /// </summary>
    private static void MakeListsOfWpf()
    {
        if (hasLists) return;
        hasLists = true;
        _ = System.Windows.Markup.XamlReader.GetWpfSchemaContext();
        // The two for compiled pages come with a reader of one. This page has only its head: the length of its name, the name and three times version 0.96.
        byte[] page = [12, 0, 0, 0, .. Encoding.Unicode.GetBytes("MSBAML"), 0, 0, 96, 0, 0, 0, 96, 0, 0, 0, 96, 0];
        _ = new Baml2006Reader(new MemoryStream(page));
        _ = new Baml2006Reader(new MemoryStream(page), new System.Xaml.XamlReaderSettings { ValuesMustBeString = true });
    }

    private static int Work(AppOptions options, string[] arguments, Func<AppStarted, Window> make)
    {
        // Reading the styles finds their names and kinds, and that takes long. This thread touches no control before it has them, so the two never prepare the same thing in another order.
        // Each style itself is made when the window needs it, so it belongs to the thread of the window.
        styles = Task.Run(Theme.Resources);
        if (Enter(options, arguments) is not { } started) return 0;
        DrawingFiles.Load();
        var app = new Application();
        // The styles are still being read. Meanwhile this thread makes the part of WPF that draws, because it belongs to the thread of the window.
        try { _ = RenderCapability.Tier; }
        // The window meets the same trouble itself, and there it is shown in words.
        catch (Exception) { }
        started.Begin(app);
        // From here on an error is shown in words, also one from the first window.
        app.Startup += (_, _) => started.Show(() => make(started));
        return app.Run();
    }

    /// <summary>The same with the arguments of the program.</summary>
    public static int Run(AppOptions options, Func<AppStarted, Window> make) => Run(options, Environment.GetCommandLineArgs()[1..], make);

    /// <summary>
    /// For an application with an App.xaml of its own, first thing in OnStartup: <c>if (AppStart.Begin(this, options, e.Args) is { } app) app.Show(() => new MainWindow(app));</c>
    /// Leave StartupUri out.
    /// </summary>
    /// <returns>Null when the application is open already. It has the files then, and this start ends.</returns>
    public static AppStarted? Begin(Application app, AppOptions options, string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(app);
        var started = Enter(options, arguments);
        if (started is null) app.Shutdown();
        else
        {
            // WPF sets this only while it handles something. In a test that begins before that, the rest after an await would go on in another thread and could not touch a control.
            if (SynchronizationContext.Current is null) SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            started.Begin(app);
        }
        return started;
    }

    /// <summary>
    /// Every first window needs the same things: words, symbols, colours, styles, the settings of .NET, the font and the text engine of Windows. Other threads begin with them
    /// while this one looks for a program that is open already, reads what was kept and starts WPF. Who needs something sooner waits for it.
    /// </summary>
    internal static void ReadAhead()
    {
        // Whatever goes wrong on these two, the window meets the same trouble itself, and there it is shown in words. An error on a thread of its own would end the program without any.
        Task.Run(() =>
        {
            try
            {
                _ = SymbolShape.All;
                _ = Lang.Say("window.close");
                Theme.ReadAhead();
            }
            catch (Exception) { }
        });
        // The text engine belongs to a thread, so this one is its own and ends when it is done.
        var text = new Thread(() =>
        {
            try
            {
                Theme.Enter();
                _ = BaseCompatibilityPreferences.ReuseDispatcherSynchronizationContextInstance;
                _ = new FormattedText("Aa", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Words.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 16, null, 1).Width;
            }
            catch (Exception) { }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true, Name = "Read ahead" };
        text.SetApartmentState(ApartmentState.STA);
        text.Start();
    }

    /// <summary>
    /// .NET makes each part of a program ready when it is needed for the first time, one after the other. A start writes down which parts its window needed,
    /// and the next one lets another processor core go ahead with them. The file has names from the program and nothing of the person.
    /// Without it, or with one from before an update, a start only takes a little longer.
    /// </summary>
    private static void PrepareFrom(string folder)
    {
        ProfileOptimization.SetProfileRoot(folder);
        ProfileOptimization.StartProfile("start.cache");
    }

    /// <summary>The window is there. What it needed is written down for the next start.</summary>
    internal static void Prepared() => Task.Run(() => ProfileOptimization.StartProfile(null));

    private static Task<ResourceDictionary>? styles;

    /// <summary>The styles that were read ahead. They can be given away only once.</summary>
    internal static ResourceDictionary Styles() => Interlocked.Exchange(ref styles, null) is { } read ? read.GetAwaiter().GetResult() : Theme.Resources();

    private static AppStarted? Enter(AppOptions options, string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(arguments);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) throw new InvalidOperationException("Put [STAThread] above Main.");
        if (Current is not null) throw new InvalidOperationException("The application has started already.");
        // .NET looks for the native part of a package beside the program. In a portable application it lies in App.
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>
            NativeLibrary.TryLoad(Path.Combine(AppData.AppFolder, name), out nint part) || NativeLibrary.TryLoad(Path.Combine(AppData.AppFolder, name + ".dll"), out part) ? part : 0;
        // An application with an App.xaml of its own comes here first.
        MakeListsOfWpf();
        ReadAhead();
        // Any page in a browser can use the link too. So it only leads somewhere, and nothing that somebody hung on to it counts.
        string destination = Destination(arguments);
        if (arguments is [var link, ..] && link.StartsWith(LeadsTo, StringComparison.Ordinal)) arguments = [link];
        var files = Files(arguments);
        // Whoever opens a file or presses a message wants to see it, also when the entry of Windows says quietly.
        bool isQuiet = arguments.Contains(Quietly) && destination.Length == 0 && files.Length == 0;
        FirstStart? first = null;
        if (options.OnlyOne)
        {
            first = FirstStart.Enter(options.DataFolder ?? AppData.ProgramFolder, options.Name, new Wish(!isQuiet, destination, files), out var answer);
            if (first is null)
            {
                if (answer == Answered.Yes) return null;
                UseLanguage(options, new AppData(options.DataFolder));
                StartSign.End();
                MessageBox.Show(Lang.Say(answer == Answered.Refused ? "start.otherrights" : "start.unreachable", options.Name), options.Name, MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
        }
        var data = new AppData(options.DataFolder);
        // Nobody waits for a quiet start, and one that only hands something over would write down almost nothing.
        if (!isQuiet && data.CanSave) PrepareFrom(data.Folder);
        UseLanguage(options, data);
        return Current = new AppStarted(options, data, arguments, files, destination, isQuiet, first);
    }

    /// <summary>
    /// The words of the application, in the language that the person chose. For a start that ends without a window, such as an automatic task that only sends a message of Windows.
    /// <see cref="Run(AppOptions, string[], Func{AppStarted, Window})"/> and <see cref="Begin"/> do it by themselves.
    /// </summary>
    public static void Speak(AppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        UseLanguage(options, new AppData(options.DataFolder));
    }

    private static void UseLanguage(AppOptions options, AppData data)
    {
        foreach (string file in options.From?.GetManifestResourceNames().Where(name => name.StartsWith("Words/", StringComparison.Ordinal)) ?? [])
        {
            using var reader = new StreamReader(options.From!.GetManifestResourceStream(file)!);
            Lang.Add(reader.ReadToEnd());
        }
        if (options.Words.Length > 0) Lang.Add(options.Words);
        try { Lang.Use(data.Get("language", options.LanguageCode)); }
        catch (CultureNotFoundException) { Lang.Use(options.LanguageCode); }
    }

    /// <summary>The place in the link of a message, or empty.</summary>
    private static string Destination(string[] arguments)
    {
        if (arguments is not [var first, ..] || !first.StartsWith(LeadsTo, StringComparison.Ordinal) || first.IndexOf(':') is var colon && colon < 0) return "";
        string place = Uri.UnescapeDataString(first[(colon + 1)..]);
        return place.Length <= 500 && !place.Any(char.IsControl) ? place : "";
    }

    /// <summary>What a person dropped on the program or opened with it, with the whole path. The file may be gone in the meantime.</summary>
    private static string[] Files(string[] arguments)
    {
        var files = new List<string>();
        foreach (string argument in arguments)
        {
            if (argument.Length == 0 || argument[0] == '-') continue;
            try { files.Add(Path.GetFullPath(argument)); }
            catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { }
        }
        return [.. files];
    }
}

/// <summary>The application that has started: its data, its files and its look. Use it from the thread of the window.</summary>
public sealed class AppStarted
{
    private readonly FirstStart? first;
    private readonly Dictionary<string, (int Times, int Shown, long Last)> met = [];
    private Application app = null!;
    private Func<Window>? make;
    private Appearance look;
    private Accent accent;
    private bool compact;
    private double textSize;
    private string languageCode;
    private bool remembersPlace;
    private string made = "", place = "";
    private ErrorWindow? open;
    private bool leaving;

    internal AppStarted(AppOptions options, AppData data, string[] arguments, string[] files, string destination, bool isQuiet, FirstStart? first)
    {
        (Options, Data, Arguments, Files, Destination, IsQuiet, this.first) = (options, data, arguments, files, destination, isQuiet, first);
        look = data.Get("look", options.Look);
        accent = data.Get("accent", options.Accent);
        compact = data.Get("compact", options.Compact);
        remembersPlace = data.Get("remembersPlace", options.RemembersPlace);
        place = Kept(data.Get("window", ""));
        textSize = Fitting(data.Get("textSize", 0d));
        languageCode = data.Get("language", options.LanguageCode);
    }

    public AppOptions Options { get; }
    public AppData Data { get; }

    /// <summary>Everything from the command line, as it was written.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>
    /// The files and folders from the command line: all arguments that do not begin with "-", with their whole path.
    /// A window that is made again finds none, because the first one had them.
    /// </summary>
    public IReadOnlyList<string> Files { get; private set; }

    /// <summary>
    /// Where the pressed message of Windows leads: the words of <see cref="WindowsMessage.Destination"/>, or empty. Show that place and begin no work, because a link in a browser can bring the same words.
    /// A place that is gone, or words that you don't know, lead to the first page.
    /// </summary>
    public string Destination { get; private set; }

    /// <summary>Somebody pressed a message while the application was open. Its window is in front already. Subscribe where the window is made.</summary>
    public event Action<string>? DestinationAsked;

    /// <summary>It was started with <see cref="AppStart.Quietly"/> and without a file, so nobody waits for its window.</summary>
    public bool IsQuiet { get; }

    /// <summary>The main window, once it is there.</summary>
    public Window? Window { get; private set; }

    /// <summary>Somebody opened files with the application while it was open. Its window is in front already. Subscribe where the window is made.</summary>
    public event Action<IReadOnlyList<string>>? Opened;

    /// <summary>The look applies at once and is kept, and so do the next three.</summary>
    public Appearance Look { get => look; set => Draw("look", look = value); }
    public Accent Accent { get => accent; set => Draw("accent", accent = value); }
    public bool Compact { get => compact; set => Draw("compact", compact = value); }

    /// <summary>
    /// The window opens with the size and at the place it had the last time. Turned off, neither is kept and what was kept is removed, so each start has the usual ones. The width of the side panel stays.
    /// </summary>
    public bool RemembersPlace
    {
        get => remembersPlace;
        set
        {
            Data.Set("remembersPlace", remembersPlace = value);
            Data.Set("window", Kept(Data.Get("window", "")));
            KeepPlace();
        }
    }

    /// <summary>From 1 to 2.25, or 0 for the text size of Windows.</summary>
    public double TextSize { get => textSize; set => Draw("textSize", textSize = Fitting(value)); }

    /// <summary>"en", "ro" or empty for the language of Windows. It is kept, and the window is made again.</summary>
    public string LanguageCode
    {
        get => languageCode;
        set
        {
            Lang.Use(value);
            Data.Set("language", languageCode = value);
        }
    }

    /// <summary>Make the main window and show it where it was the last time, unless <see cref="RemembersPlace"/> is off. The application ends when it closes. After a change of language it is made again.</summary>
    public void Show(Func<Window> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        if (this.make is not null) throw new InvalidOperationException("The main window is there already.");
        this.make = make;
        Make();
        Lang.Changed += () => app.Dispatcher.BeginInvoke(MakeAgain);
        // The rest can wait until the person sees the window.
        app.Dispatcher.BeginInvoke(() =>
        {
            AppStart.Prepared();
            Data.Log("Started " + Facts);
            first?.Listen(wish => app.Dispatcher.BeginInvoke(() => ComeForward(wish)));
            // With a folder of its own for the settings it can be a test or an example. That must not lead the entries of the real application to itself.
            if (Options.DataFolder is null) _ = Task.Run(FollowFolder);
        }, Clocks.Late);
    }

    /// <summary>Beside the window, because the folder from before can lie on a computer that does not answer.</summary>
    private void FollowFolder()
    {
        try { MovedFolder.Follow(this); }
        // The settings still say where the entry leads.
        catch (Exception error) { Data.Log(error, "What Windows keeps still leads to the folder from before"); }
    }

    private void Make()
    {
        var (before, listeners, asked) = (Window, Opened, DestinationAsked);
        // The first window had them. It may read them at any time, for example once it is loaded, so they are not taken away after it shows.
        if (before is not null) (Files, Destination) = ([], "");
        // The new window listens itself. The old one would open every file a second time.
        (Opened, DestinationAsked) = (null, null);
        try
        {
            made = Lang.Current;
            var window = make!();
            if (window is AppShell shell)
            {
                if (place.Length > 0) shell.Place = place;
                if (before is AppShell { Page: { } page } old && old.Pages.ToList().IndexOf(page) is >= 0 and var number && number < shell.Pages.Count) shell.Page = shell.Pages[number];
            }
            window.Closing += (_, _) => KeepPlace();
            window.Closed += (_, _) =>
            {
                // While the application ends, a second start waits for that and then starts by itself.
                if (Window == window) first?.StopListening();
            };
            app.MainWindow = window;
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            // Only the first one can wait. One that is made again stands in the place of one that the person saw.
            if (before is null) window.ContentRendered += Appeared;
            if (before is null && IsQuiet && window is AppShell { Sign: not null } quiet) quiet.Wait();
            else window.Show();
            Window = window;
        }
        catch
        {
            (app.MainWindow, Opened, DestinationAsked) = (before, listeners, asked);
            throw;
        }
        Warn();
    }

    /// <summary>The person sees the first window. How long that took stands in the log, because only there it is known on their computer.</summary>
    private void Appeared(object? sender, EventArgs e)
    {
        // WPF reports this again for every new content.
        ((Window)sender!).ContentRendered -= Appeared;
        StartSign.End();
        if (IsQuiet) return;
        using var self = Process.GetCurrentProcess();
        Data.Log(string.Create(CultureInfo.InvariantCulture, $"The window shows after {(DateTime.Now - self.StartTime).TotalMilliseconds:0} ms"));
    }

    /// <summary>The words of a window are those of the language in which it was made.</summary>
    private void MakeAgain()
    {
        if (Window is not { IsVisible: true } old || leaving || made == Lang.Current) return;
        if (old is AppShell { Jobs: { Active.Count: > 0 } jobs })
        {
            // The window holds the running work. It is made again when that is done.
            jobs.Changed -= WorkChanged;
            jobs.Changed += WorkChanged;
            return;
        }
        KeepPlace();
        Make();
        if (old is AppShell shell) shell.Leave();
        else old.Close();
    }

    private void WorkChanged()
    {
        if (Window is not AppShell { Jobs: { Active.Count: 0 } jobs }) return;
        jobs.Changed -= WorkChanged;
        app.Dispatcher.BeginInvoke(MakeAgain);
    }

    /// <summary>Say in the window when settings were damaged or are not kept.</summary>
    private void Warn()
    {
        if (Window is not AppShell { Notices: { } notices }) return;
        if (Data.Notice is { Length: > 0 } words) notices.Tell(Outcome.Warning, words, subject: "settings");
        else notices.Clear("settings");
    }

    /// <summary>
    /// Log an unexpected error and show it in words, as the application does with every error that nobody handled.
    /// The same error again within ten seconds shows nothing new.
    /// </summary>
    public void Report(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (app.Dispatcher.CheckAccess()) Meet(error);
        else app.Dispatcher.BeginInvoke(() => Meet(error));
    }

    internal void Begin(Application application)
    {
        app = application;
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // An application can ask something before its first window. The person then has what they waited for, and the sign would stand in front of it.
        ComponentDispatcher.EnterThreadModal += (_, _) => StartSign.End();
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            Meet(e.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Report(e.Exception.InnerExceptions is [var only] ? only : e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject.ToString()));
        // The person sees this one already, in the panel or the page of the command.
        Command.Failed += error => Data.Log(error, "A command failed");
        // The person reads only that something did not work. What it was about can be private, so the log says no more than the error.
        Mistake.Made += (error, isLogged) =>
        {
            if (!isLogged) Data.Log(error, "A mistake in the application");
        };
        Data.NoticeChanged += () => app.Dispatcher.BeginInvoke(Warn);
        app.SessionEnding += (_, _) =>
        {
            KeepPlace();
            Data.Save();
        };
        app.Exit += (_, _) =>
        {
            // The settings are complete before the next start may read them.
            Data.Save();
            first?.Dispose();
        };
        if (!app.Resources.Contains("JsyWindow")) app.Resources.MergedDictionaries.Insert(0, AppStart.Styles());
        Draw();
    }

    private void Draw(string key, object value)
    {
        Data.Set(key, value);
        Draw();
    }

    private void Draw()
    {
        Theme.TextSize = textSize;
        Theme.Follow(app.Resources, look, accent, compact);
    }

    private static double Fitting(double size) => size is >= 1 and <= 2.25 ? size : 0;

    private void KeepPlace()
    {
        if (Window is not AppShell shell) return;
        // A window that is made again, as after a change of language, stands where the old one stood in any case.
        place = shell.Place;
        Data.Set("window", Kept(place));
    }

    private string Kept(string at) => remembersPlace ? at : AppShell.OnlyPanel(at);

    private void ComeForward(Wish wish)
    {
        if (Window is not { } window) return;
        if (window is AppShell { Sign: not null } shell) shell.BringBack();
        if (!window.IsVisible) return;
        if (window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(window);
        (window.OwnedWindows.Cast<Window>().LastOrDefault(owned => owned.IsVisible) ?? window).Activate();
        if (wish.Files.Length > 0) Opened?.Invoke(wish.Files);
        if (wish.Destination.Length > 0) DestinationAsked?.Invoke(wish.Destination);
    }

    private string Facts => $"{Options.Name} {Options.Version}, .NET {Environment.Version}, Windows {Environment.OSVersion.Version}, {RuntimeInformation.ProcessArchitecture}";

    private void Meet(Exception error)
    {
        // Without its first window nothing could go on, and after these errors nothing is certain any more. Who only called Begin has windows of their own.
        bool ends = Window is null && make is not null || error is OutOfMemoryException or SEHException or AccessViolationException or InvalidProgramException;
        string same = error.GetType() + error.StackTrace;
        var (times, shown, last) = met.GetValueOrDefault(same);
        // One that repeats without end fills neither the screen nor the log. It is quiet for longer each time, and written the 10th, 100th time and so on.
        int quiet = shown switch { 0 => 0, 1 => 10_000, 2 => 60_000, _ => 600_000 };
        bool show = ends ? !leaving : Environment.TickCount64 - last >= quiet && error is not OperationCanceledException;
        if (IsRound(++times) || show) Data.Log(error, times == 1 ? "Unexpected error" : $"Unexpected error, number {times}");
        met[same] = (times, show ? shown + 1 : shown, Environment.TickCount64);
        if (!show || app.Dispatcher.HasShutdownStarted) return;
        if (IsShownElsewhere(error))
        {
            if (ends) app.Shutdown(1);
            return;
        }
        leaving |= ends;
        // The error can come out of the middle of drawing, where no window may open.
        app.Dispatcher.BeginInvoke(() => Tell(error));
    }

    private bool IsShownElsewhere(Exception error)
    {
        StartSign.End();
        try { return Options.ShowError?.Invoke(error) == true; }
        catch (Exception second)
        {
            Data.Log(second, "Error while showing an error");
            return false;
        }
    }

    private static bool IsRound(int number)
    {
        while (number % 10 == 0) number /= 10;
        return number == 1;
    }

    private void Tell(Exception error)
    {
        string details = $"{Facts}{Environment.NewLine}{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{Environment.NewLine}{error}";
        if (open is not null)
        {
            open.Add(details);
            return;
        }
        var (title, message) = !leaving ? ("start.wrong", "start.continues") : Window is null && make is not null ? ("start.failed", "start.failed.why") : ("start.wrong", "start.closes");
        (title, message) = (Lang.Say(title, Options.Name), Lang.Say(message, Options.Name));
        try
        {
            open = new ErrorWindow(Options.Name, title, message, details, Data.LogFile, leaving);
            if ((app.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? Window) is { IsVisible: true } owner)
            {
                open.Owner = owner;
                open.ShowInTaskbar = false;
                open.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            open.ShowDialog();
        }
        catch (Exception second)
        {
            // Not even this window works, so Windows shows the words.
            Data.Log(second, "Error while showing an error");
            MessageBox.Show($"{title}\n\n{message}\n\n{error.Message}", Options.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { open = null; }
        if (leaving) app.Shutdown(1);
    }

    /// <summary>An error on another thread. .NET ends the program when this returns, so the person reads first what happened.</summary>
    private void Crash(Exception error)
    {
        Data.Log(error, "The program ends because of an error");
        Data.Save();
        if (IsShownElsewhere(error)) return;
        try
        {
            app.Dispatcher.Invoke(() =>
            {
                leaving = true;
                Tell(error);
            }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(3));
        }
        catch (Exception second) { Data.Log(second, "Error while showing an error"); }
    }
}

/// <summary>Says in words that something unexpected happened, with the details behind a press.</summary>
internal sealed class ErrorWindow : SmallWindow
{
    private readonly Notice notice;

    public ErrorWindow(string name, string title, string message, string details, string logFile, bool ends)
    {
        (Title, Width) = (name, 560);
        notice = new Notice { Outcome = Outcome.Failure, Title = title, Message = message, Details = details };

        var leave = new Button { Content = Lang.Say(ends ? "start.close" : "start.continue"), IsDefault = true, IsCancel = true };
        leave.SetResourceReference(StyleProperty, "Primary");
        var copy = new Button { Content = Lang.Say("start.copy") };
        AutomationProperties.SetLiveSetting(copy, AutomationLiveSetting.Polite);
        copy.Click += (_, _) =>
        {
            copy.MinWidth = copy.ActualWidth;  // Nothing beside it moves.
            copy.Content = Lang.Say(Copy() ? "copy.copied" : "copy.failed");
            Accessibility.Announce(copy);
        };
        var buttons = new Cluster(leave, copy);
        if (File.Exists(logFile))
        {
            var log = new Button { Content = Lang.Say("start.log") };
            log.Click += (_, _) => Open(logFile);
            buttons.Children.Add(log);
        }
        Fill(new Thickness(24), [notice], [buttons]);
        Loaded += (_, _) => leave.Focus();
    }

    /// <summary>Another error while the window is open.</summary>
    public void Add(string details) => notice.Details += $"{Environment.NewLine}{Environment.NewLine}{details}";

    private bool Copy()
    {
        try
        {
            Clipboard.SetDataObject(notice.Details, true);
            return true;
        }
        catch (ExternalException) { return false; }
    }

    private static void Open(string file)
    {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or FileNotFoundException) { AppStart.Current?.Data.Log(error); }
    }
}

/// <summary>
/// The first start from a folder. It holds a mutex as long as it runs and listens at a pipe, only for the same person and the same Windows session.
/// Each later start finds the mutex taken, hands over what it wants and lets the first one come to the front.
/// </summary>
internal sealed class FirstStart : IDisposable
{
    /// <summary>The first start on a new computer can take half a minute, and until its window is there it does not listen. Meanwhile this one shows the sign of a slow start.</summary>
    private const int Patience = 60_000;
    private const int Longest = 1 << 22;
    private readonly CancellationTokenSource left = new();
    private readonly Mutex mutex;
    private readonly string name;

    private FirstStart(Mutex mutex, string name) => (this.mutex, this.name) = (mutex, name);

    /// <param name="answer">Whether the one that runs has the wish.</param>
    /// <returns>Null when another start was first.</returns>
    public static FirstStart? Enter(string folder, string app, Wish wish, out Answered answer)
    {
        answer = Answered.No;
        string name = $"JSY.{Number($"{Path.GetFullPath(folder)}|{app}|{Environment.UserDomainName}\\{Environment.UserName}|{Session}".ToUpperInvariant()):x16}";
        Mutex mutex;
        try { mutex = new Mutex(false, @"Local\" + name); }
        catch (UnauthorizedAccessException)
        {
            // The first one runs as administrator.
            answer = Answered.Refused;
            return null;
        }
        // The first one may still be starting, or it is just ending. Then this one becomes the first.
        for (long end = Environment.TickCount64 + Patience; Environment.TickCount64 < end && answer == Answered.No;)
        {
            if (Take(mutex)) return new FirstStart(mutex, name);
            answer = Hand(name, wish);
        }
        mutex.Dispose();
        return null;
    }

    /// <summary>Let later starts come in. Each one gives its files, the place of a message, or nothing when it only wants the window.</summary>
    public void Listen(Action<Wish> come) => Task.Run(async () =>
    {
        while (!left.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(left.Token).ConfigureAwait(false);
                using var soon = CancellationTokenSource.CreateLinkedTokenSource(left.Token);
                soon.CancelAfter(5000);
                byte[] size = new byte[4];
                await pipe.ReadExactlyAsync(size, soon.Token).ConfigureAwait(false);
                if (BitConverter.ToInt32(size) is not (>= 1 and <= Longest and var length)) continue;
                byte[] words = new byte[length];
                await pipe.ReadExactlyAsync(words, soon.Token).ConfigureAwait(false);
                if (Wish.Read(words) is { Shows: true } wish) come(wish);
                await pipe.WriteAsync(new byte[] { 1 }, soon.Token).ConfigureAwait(false);
                // The other end reads the answer and closes.
                await pipe.ReadAsync(size, soon.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
            }
        }
    });

    public void StopListening() => left.Cancel();

    /// <summary>On the thread that entered, because a mutex belongs to its thread.</summary>
    public void Dispose()
    {
        left.Cancel();
        mutex.ReleaseMutex();
        mutex.Dispose();
    }

    private static bool Take(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }  // The one before ended without giving it back.
    }

    private static Answered Hand(string name, Wish wish)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(250);
            // The person started this one, so only this one may pass on the right to come to the front.
            if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int process)) AllowSetForegroundWindow(process);
            byte[] words = wish.Write();
            pipe.Write([.. BitConverter.GetBytes(words.Length), .. words]);
            return pipe.ReadByte() == 1 ? Answered.Yes : Answered.No;
        }
        // It listens to a start with the same rights only, and that does not change while this one waits.
        catch (UnauthorizedAccessException) { return Answered.Refused; }
        catch (Exception error) when (error is IOException or TimeoutException) { return Answered.No; }
    }

    /// <summary>All sessions of a PC share the names of their pipes.</summary>
    private static int Session => ProcessIdToSessionId(Environment.ProcessId, out int session) ? session : 0;

    /// <summary>FNV-1a: a short number for a long path. It guards nothing, and it is there without loading a library first.</summary>
    private static ulong Number(string text)
    {
        ulong number = 14695981039346656037;
        foreach (char letter in text) number = (number ^ letter) * 1099511628211;
        return number;
    }

    [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int process);

    [DllImport("kernel32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool ProcessIdToSessionId(int process, out int session);

    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool AllowSetForegroundWindow(int process);
}

/// <summary>What a later start hears from the first one. It refuses when only one of the two runs as administrator.</summary>
internal enum Answered { No, Yes, Refused }

/// <summary>What a later start wants from the first one.</summary>
/// <param name="Shows">The person waits for the window. A quiet start leaves it as it is.</param>
internal sealed record Wish(bool Shows, string Destination, string[] Files)
{
    /// <summary>One line for the first two, then one for each file. None of them can hold the end of a line.</summary>
    public byte[] Write() => Encoding.UTF8.GetBytes(string.Join('\n', [(Shows ? "+" : "-") + Destination, .. Files]));

    public static Wish Read(byte[] words) =>
        Encoding.UTF8.GetString(words).Split('\n') is [{ Length: > 0 } first, .. var files] ? new(first[0] == '+', first[1..], [.. files.Where(file => file.Length > 0)]) : new(true, "", []);
}
