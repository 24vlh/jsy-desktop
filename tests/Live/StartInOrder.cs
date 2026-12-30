using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime;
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
    /// The reason for the order, without the library. .NET goes ahead, on a thread of its own, with what the last start wrote down, and loads parts there. Beside it this thread makes lists as WPF does, one after the other.
    /// A list first asks to hear of every new part and is made after that. When Windows stops this thread between the two and lets the other go on, WPF meets an error there. One processor makes that happen often enough.
    /// Nothing on that thread of .NET could catch it, so the program ends. On other threads .NET drops it without a word.
    /// </summary>
    private static int LoadIntoTheGap(string folder)
    {
        string met = "";
        Process.GetCurrentProcess().ProcessorAffinity = 1;
        AppDomain.CurrentDomain.FirstChanceException += (_, happened) => { if (met.Length == 0) met = happened.Exception.ToString(); };
        AppDomain.CurrentDomain.UnhandledException += (_, happened) =>
        {
            File.WriteAllText(Path.Combine(folder, "gap"), happened.ExceptionObject.ToString());
            Environment.Exit(3);
        };
        // A list that nobody needs any more would still hear of every part, and the parts would come too slowly.
        var forget = typeof(XamlSchemaContext).GetMethod("Finalize", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ProfileOptimization.SetProfileRoot(folder);
        ProfileOptimization.StartProfile("start.cache");
        int parts = AppDomain.CurrentDomain.GetAssemblies().Length, made = 0;
        for (var end = DateTime.UtcNow.AddSeconds(2); DateTime.UtcNow < end; made++)
        {
            var list = new XamlSchemaContext();
            _ = forget.Invoke(list, null);
            GC.SuppressFinalize(list);
        }
        File.WriteAllText(Path.Combine(folder, "gap"), $"{made} lists, {AppDomain.CurrentDomain.GetAssemblies().Length - parts} parts. {met}");
        return 0;
    }

    private static void PartIntoTheGap() => InAFolder((folder, begin) =>
    {
        Check(begin(["--quit"]).WaitForExit(60_000) && File.Exists(Path.Combine(folder.FullName, "start.cache")), "The first start wrote nothing down.");
        string file = Path.Combine(folder.FullName, "gap"), said = "";
        // One start loads each part only once, so it can miss the moment.
        for (int start = 1; start <= 40; start++)
        {
            File.Delete(file);
            var program = begin([IntoTheGap]);
            Check(program.WaitForExit(60_000) && File.Exists(file), "The program with the parts did not end.");
            string end = File.ReadAllText(file);
            said += $" Start {start}: {end}";
            if (program.ExitCode != 3) continue;
            Check(end.Contains(nameof(NullReferenceException), StringComparison.Ordinal) && end.Contains(nameof(XamlSchemaContext), StringComparison.Ordinal), $"Another error came: {end}");
            Console.WriteLine($"       {said}");
            return;
        }
        Check(false, $"No part met the gap. When .NET has closed it, AppStart needs MakeListsOfWpf no longer.{said}");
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
