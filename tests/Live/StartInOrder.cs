using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using System.Xaml;
using Jsy.Desktop;
using static Jsy.Desktop.Testing.Checks;

/// <summary>What an application does before its first window, seen from inside the program that starts.</summary>
internal static partial class LiveChecks
{
    private const string InOrder = "--in-order", OwnApplication = "--own-application", IntoTheGap = "--into-the-gap";

    /// <summary>
    /// The reason for the order, without the library. A list of WPF first asks to hear of every new part and is made after that. Here the thread that makes one stands still between the two, because this thread holds what it needs next.
    /// Then .NET goes ahead, on a thread of its own, with what the last start wrote down, and loads parts there. WPF meets an error in the list that is not there yet. Nothing on that thread of .NET could catch it, so the program ends.
    /// In a real start Windows has to stop the thread in this very moment, which happens now and then. A check that waited for that was a matter of luck: once it took 16 starts, and once 40 were not enough.
    /// </summary>
    private static int LoadIntoTheGap(string folder)
    {
        string file = Path.Combine(folder, "gap"), met = "";
        AppDomain.CurrentDomain.UnhandledException += (_, happened) =>
        {
            File.WriteAllText(file, happened.ExceptionObject.ToString());
            Environment.Exit(3);
        };
        var list = StandInTheGap();
        AppDomain.CurrentDomain.FirstChanceException += (_, happened) => { if (met.Length == 0) met = happened.Exception.ToString(); };
        int parts = AppDomain.CurrentDomain.GetAssemblies().Length;
        ProfileOptimization.SetProfileRoot(folder);
        ProfileOptimization.StartProfile("start.cache");
        // The error ends the program from the other thread, long before this.
        Thread.Sleep(TimeSpan.FromSeconds(20));
        File.WriteAllText(file, $"{AppDomain.CurrentDomain.GetAssemblies().Length - parts} parts came, and the list was {(ListIn(list) is null ? "not there" : "there")}. {met}");
        return 0;
    }

    /// <summary>A list of WPF whose thread has asked to hear of new parts and goes no further.</summary>
    private static XamlSchemaContext StandInTheGap()
    {
        for (int tries = 0; tries < 10_000; tries++)
        {
            var list = (XamlSchemaContext)RuntimeHelpers.GetUninitializedObject(typeof(XamlSchemaContext));
            var maker = new Thread(() => Make(list)) { IsBackground = true };
            maker.Start();
            // WPF makes the key first, asks to hear of new parts and then takes the key. This thread takes it before.
            while (Volatile.Read(ref KeyOf(list)) is null) Thread.SpinWait(1);
            object key = KeyOf(list);
            Monitor.Enter(key);
            if (ListIn(list) is null)
            {
                while (!maker.ThreadState.HasFlag(System.Threading.ThreadState.WaitSleepJoin)) Thread.Sleep(1);
                // It waits for the old key for ever. Whoever tells the list of a new part finds a free one, as between the two lines in WPF.
                Volatile.Write(ref KeyOf(list), new object());
                return list;
            }
            // Too late, this list is made.
            Monitor.Exit(key);
            maker.Join();
        }
        throw new InvalidOperationException("The other thread was always faster.");
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = ".ctor")] private static extern void Make(XamlSchemaContext list);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_syncAccessingUnexaminedAssemblies")] private static extern ref object KeyOf(XamlSchemaContext list);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_unexaminedAssemblies")] private static extern ref IList<Assembly> ListIn(XamlSchemaContext list);

    private static void PartIntoTheGap() => InAFolder((folder, begin) =>
    {
        Check(begin(["--quit"]).WaitForExit(60_000) && File.Exists(Path.Combine(folder.FullName, "start.cache")), "The first start wrote nothing down.");
        string file = Path.Combine(folder.FullName, "gap");
        var program = begin([IntoTheGap]);
        Check(program.WaitForExit(60_000) && File.Exists(file), "The program with the parts did not end.");
        string end = File.ReadAllText(file);
        Check(program.ExitCode == 3, $"No error came. When .NET has closed the gap, AppStart needs MakeListsOfWpf no longer. {end}");
        Check(end.Contains(nameof(NullReferenceException), StringComparison.Ordinal) && end.Contains(nameof(XamlSchemaContext), StringComparison.Ordinal), $"Another error came: {end}");
    });

    /// <summary>Nothing may be loaded beside the first thread until every shared list of WPF is there. What comes sooner is written down, and what comes later too, because without that the check would see nothing.</summary>
    private static void TellWhatIsLoadedBeside(string folder)
    {
        int first = Environment.CurrentManagedThreadId;
        AppDomain.CurrentDomain.AssemblyLoad += (_, part) =>
        {
            if (Environment.CurrentManagedThreadId == first) return;
            bool isReady = AppDomain.CurrentDomain.GetAssemblies().Any(one => one.GetName().Name == "PresentationFramework") && MissingLists().Length == 0;
            lock (InOrder) File.AppendAllText(Path.Combine(folder, isReady ? "beside" : "too soon"), part.LoadedAssembly.GetName().Name + "; ");
        };
    }

    /// <summary>The shared lists that WPF has not made yet, found by their kind, so a fourth one would be found too. In a method of its own, because naming XamlReader loads the part of WPF that it is in.</summary>
    private static string[] MissingLists()
    {
        var lists = typeof(System.Windows.Markup.XamlReader).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .Where(field => field.FieldType is { IsGenericType: true } kind && kind.GetGenericTypeDefinition() == typeof(Lazy<>) && typeof(XamlSchemaContext).IsAssignableFrom(kind.GenericTypeArguments[0])).ToArray();
        if (lists.Length < 3) return ["WPF keeps its lists in another way now"];
        return [.. lists.Where(list => list.FieldType.GetProperty("IsValueCreated")!.GetValue(list.GetValue(null)) is not true).Select(list => list.Name)];
    }

    /// <summary>An application with an App.xaml of its own: WPF runs before AppStart does.</summary>
    private static int BeginsInItsOwn(string folder, string[] arguments)
    {
        var own = new Application();
        own.Startup += (_, _) => AppStart.Begin(own, new AppOptions(QuietName) { DataFolder = folder, LanguageCode = "en" }, arguments)?.Show(() =>
        {
            var shell = new AppShell(QuietName) { Width = 700, Height = 400 };
            shell.AddPage("Page", () => new ListPage(new Stack(Words.Section("Page"))));
            var soon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            soon.Tick += (_, _) => shell.Quit();
            soon.Start();
            return shell;
        });
        return own.Run();
    }

    private static void StartInOrder() => InAFolder((folder, begin) =>
    {
        // From the second start on, another thread of .NET goes ahead with the parts that the start before wrote down.
        foreach (var (how, more) in new (string, string[])[] { ("The first start", []), ("A start with what the last one wrote down", []), ("A start in an application of its own", [OwnApplication]) })
        {
            var program = begin([InOrder, "--quit", .. more]);
            Check(program.WaitForExit(60_000) && program.ExitCode == 0, $"{how} did not end well.");
            string soon = Path.Combine(folder.FullName, "too soon"), beside = Path.Combine(folder.FullName, "beside");
            Check(!File.Exists(soon), $"{how} loads parts on another thread before every list of WPF is there: {(File.Exists(soon) ? File.ReadAllText(soon) : "")}Now and then such a start ends with an error.");
            Check(File.Exists(beside), $"{how} loaded nothing on another thread, so this check sees nothing.");
            File.Delete(beside);
        }
    });
}
