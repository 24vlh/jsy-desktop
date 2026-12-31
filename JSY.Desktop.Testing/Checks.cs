using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop.Testing;

/// <summary>Checks with a name, and what they are made of. Write <c>using static Jsy.Desktop.Testing.Checks;</c> to use the short names.</summary>
public static class Checks
{
    /// <summary>Stop this check with the message unless it is so.</summary>
    public static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>Stop this check unless both are equal. The message says what is wrong.</summary>
    public static void Equal<T>(T expected, T actual, string message) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{message} Expected \"{expected}\", got \"{actual}\".");

    /// <summary>Stop this check unless this kind of error comes.</summary>
    /// <param name="says">Words that the error has to have. Give them when another cause could bring the same kind of error, so that the check does not take one for the other.</param>
    public static void Throws<T>(Action action, string message, string says = "") where T : Exception
    {
        try { action(); }
        catch (T error) when (error.Message.Contains(says, StringComparison.Ordinal)) { return; }
        catch (T error) { throw new InvalidOperationException($"{message} It was refused for another reason: {error.Message}", error); }
        throw new InvalidOperationException(message);
    }

    /// <summary>
    /// Give a part every width, growing and shrinking. The result names the widths where the layout never comes to rest, so that the window would hang, and where it depends on the width from before.
    /// </summary>
    /// <param name="resize">Sets the width, for example <c>width => host.Width = width</c>.</param>
    public static string[] Widths(Window window, Action<double> resize, int from = 320, int to = 1440, int step = 8)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(resize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        return Testing.Widths.Look(window, resize, from, to, step).Faults;
    }

    /// <summary>The ring around the control with the keyboard shows.</summary>
    public static bool HasOutline(UIElement target)
    {
        var brush = ((FrameworkElement)target).FindResource("focus");
        return AdornerLayer.GetAdornerLayer(target)?.GetAdorners(target)?.Any(adorner =>
            Parts<Border>(adorner).Any(border => border.IsVisible && border.ActualWidth > 0 && border.BorderBrush == brush && border.BorderThickness.Top > 0)) == true;
    }

    /// <summary>Everything of one kind that is drawn inside, from the top.</summary>
    public static IEnumerable<T> Parts<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T part) yield return part;
            foreach (var deeper in Parts<T>(child)) yield return deeper;
        }
    }

    /// <summary>
    /// Run checks one after the other and print each result. Words after the program name choose the checks whose name has one of them, and "2/3" the second third of them.
    /// </summary>
    /// <param name="before">Done before each check, for example setting the theme.</param>
    /// <returns>How many failed, for the exit code of the program. A word that no check has in its name counts too.</returns>
    public static int Run(string[] arguments, Action? before, params (string Name, Action Do)[] checks)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(checks);
        // "2/3" runs the second third, so that several computers can share the checks.
        int[] share = arguments.FirstOrDefault(argument => argument.Split('/') is [var one, var all] && int.TryParse(one, out _) && int.TryParse(all, out _))?.Split('/').Select(int.Parse).ToArray() ?? [1, 1];
        string[] words = [.. arguments.Where(argument => !argument.StartsWith("--") && !argument.Contains('/'))];
        // A word that names nothing any more would pass without a check.
        string[] strange = [.. words.Where(word => !checks.Any(check => check.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))];
        foreach (string word in strange) Console.WriteLine($"FAILED  No check has \"{word}\" in its name.");
        if (words.Length > 0) checks = [.. checks.Where(check => words.Any(word => check.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))];
        checks = [.. checks.Where((_, i) => i % share[1] == share[0] - 1)];
        CatchHere();
        using var watch = new HangWatch(100);
        int failed = 0;
        var slow = new List<string>();
        foreach (var (name, run) in checks)
        {
            watch.Begin(name);
            long begin = Environment.TickCount64;
            var open = Shown();
            before?.Invoke();
            try
            {
                run();
                Rethrow();
                Console.WriteLine("Passed  " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine($"FAILED  {name}\n        {(error is InvalidOperationException ? error.Message : error)}");
                // Often the reason why it waited in vain. Left where it is, it would fail the next check.
                foreach (var also in Came()) Console.WriteLine($"        Meanwhile: {also}");
                // What it leaves open would fail the next check too.
                // A window can leave another one behind when it closes, for example the next question.
                for (int i = 0; i < 5 && Shown().Except(open).ToArray() is { Length: > 0 } left; i++)
                {
                    Close(left);
                    Wait(TimeSpan.FromMilliseconds(100));
                }
            }
            if (Environment.TickCount64 - begin is > 10_000 and var took) slow.Add($"{name} {took / 1000} s");
        }
        // Who shares the checks out has to know which ones need long.
        if (slow.Count > 0) Console.WriteLine("Longer than 10 seconds: " + string.Join(", ", slow));
        Console.WriteLine(failed == 0 ? $"All {checks.Length} checks passed." : $"{failed} of {checks.Length} checks failed.");
        return failed + strange.Length;
    }

    internal static Window[] Shown() => [.. Application.Current?.Windows.OfType<Window>().Where(window => window.IsVisible) ?? []];

    /// <summary>Close windows that nobody needs any more. A question lets nobody answer it in its first moment, so a window that stays gets a second chance.</summary>
    internal static void Close(IEnumerable<Window> windows)
    {
        foreach (var window in windows.ToArray())
        {
            for (int tries = 0; tries < 2 && window.IsVisible; tries++)
            {
                if (tries > 0) Wait(TimeSpan.FromMilliseconds(700));
                window.Close();
            }
            if (window.IsVisible) window.Hide();
        }
    }

    /// <summary>Let the windows live for this time, also when they are busy.</summary>
    internal static void Wait(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(time, DispatcherPriority.Normal, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        // An error inside the window comes out here.
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
    }

    /// <summary>Wait until the window has nothing left to do. A window that never comes to rest fails here in words, not after a minute without any.</summary>
    internal static void Rest(Dispatcher window)
    {
        try { window.Invoke(() => { }, DispatcherPriority.ApplicationIdle, CancellationToken.None, TimeSpan.FromSeconds(20)); }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The window draws without a pause, so nothing else gets its turn. An endless movement needs Timeline.DesiredFrameRate, for example 30.");
        }
    }

    /// <summary>
    /// The same, and everything that slides or fades in stands in its place. A panel needs 0.18 seconds for that, so a check that measured it on the way got another place each time.
    /// </summary>
    internal static void Rest(Window window)
    {
        Rest(window.Dispatcher);
        // An application can have a movement of its own without an end. Nobody waits for that one.
        for (long begin = Environment.TickCount64; Motion.IsOn && Environment.TickCount64 - begin < 1000 && Parts<UIElement>(window).Any(IsArriving);)
        {
            Wait(TimeSpan.FromMilliseconds(15));
            Rest(window.Dispatcher);
        }
    }

    /// <summary>What <see cref="Motion"/> does to an element until it is there.</summary>
    private static bool IsArriving(UIElement part) => part is { CacheMode: BitmapCache, HasAnimatedProperties: true, Opacity: < 1 };

    private static readonly System.Collections.Concurrent.ConcurrentQueue<Exception> errors = new();

    /// <summary>
    /// Give it to the application as <c>AppOptions.ShowError</c>. An error that nobody expected then fails the check or the picture during which it came.
    /// Otherwise the application would show it in a window and wait for a person who is not there.
    /// </summary>
    public static bool Unexpected(Exception error)
    {
        errors.Enqueue(error ?? throw new ArgumentNullException(nameof(error)));
        return true;
    }

    /// <summary>Fail with the errors that came since the last call.</summary>
    internal static void Rethrow()
    {
        // .NET speaks of a failed task that nobody waited for only when it cleans up.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Rest(Dispatcher.CurrentDispatcher);
        // A program with AppStart hears of a lost task there too.
        if (Came() is { Length: > 0 } came) throw new AggregateException("Something unexpected happened.", came);
    }

    private static Exception[] Came()
    {
        Exception[] came = [.. errors.Distinct()];
        errors.Clear();
        return came;
    }

    private static bool caught;

    /// <summary>An error inside the window comes out in the check that caused it. Otherwise the application would show it and wait for a person.</summary>
    internal static void CatchHere()
    {
        if (caught) return;
        caught = true;
        // The steps of a check run outside the window loop. Without this the rest after an await would go on in another thread.
        if (SynchronizationContext.Current is null) SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Dispatcher.CurrentDispatcher.UnhandledExceptionFilter += (_, e) => e.RequestCatch = false;
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            errors.Enqueue(e.Exception.InnerExceptions is [var only] ? only : e.Exception);
        };
        Lang.Remember();
        // The person only reads that something did not work, so whoever wrote it would not notice.
        Mistake.Made += (error, _) => errors.Enqueue(error);
    }
}
