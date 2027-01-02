using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jsy.Desktop.Testing;

/// <summary>Ends the program when one step takes too long, and says what the window did last. Otherwise a mistake that goes in circles costs the whole run.</summary>
internal sealed class HangWatch : IDisposable
{
    private const int Kept = 12;
    private readonly int limit;
    // The name of the method is not public. Without it only the priority shows.
    private static readonly PropertyInfo? Called = typeof(DispatcherOperation).GetProperty("Name", BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly Queue<string> last = new();
    private readonly Timer timer;
    private readonly Dispatcher window = Dispatcher.CurrentDispatcher;
    private readonly DispatcherHooks hooks = Dispatcher.CurrentDispatcher.Hooks;
    private string name = "";
    private long count;

    public HangWatch(int limit)
    {
        this.limit = limit;
        timer = new Timer(_ => End(), null, Timeout.Infinite, Timeout.Infinite);
        hooks.OperationStarted += Started;
    }

    public void Begin(string what)
    {
        lock (last) (name, count) = (what, 0);
        timer.Change(limit * 1000, Timeout.Infinite);
    }

    private void Started(object? sender, DispatcherHookEventArgs e)
    {
        lock (last)
        {
            count++;
            last.Enqueue($"{e.Operation.Priority} {Called?.GetValue(e.Operation)}");
            if (last.Count > Kept) last.Dequeue();
        }
    }

    private void End()
    {
        lock (last)
        {
            Console.WriteLine($"HANGS   {name}: {count} steps of the window so far. The last ones:");
            foreach (string step in last) Console.WriteLine("        " + step);
        }
        if (TestWindow.Announces) Console.WriteLine("        An announcement for the screen reader went out and never came back. In Wine it never does, so run this check in real Windows.");
        Look();
        Console.Out.Flush();
        Environment.Exit(99);
    }

    /// <summary>A window that waits for a person looks the same from outside as one that hangs.</summary>
    private void Look()
    {
        try
        {
            window.Invoke(() =>
            {
                foreach (var open in Application.Current?.Windows.OfType<Window>().Where(open => open.IsVisible) ?? [])
                    Console.WriteLine($"        Open: \"{open.Title}\" with {string.Join(" | ", Checks.Parts<TextBlock>(open).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => text.Text).Take(8))}");
            }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(3));
        }
        catch (TimeoutException) { Console.WriteLine("        The window itself does not answer."); }
    }

    public void Dispose()
    {
        timer.Dispose();
        hooks.OperationStarted -= Started;
    }
}
