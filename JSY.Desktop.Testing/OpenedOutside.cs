using System.Collections.Concurrent;
using System.Diagnostics;

namespace Jsy.Desktop.Testing;

/// <summary>
/// What the application would open outside of itself. While this exists, <see cref="Outside"/> starts nothing and only notes it here, so a check opens no browser and no folder.
/// <code>
/// using var opened = new OpenedOutside();
/// window.Invoke("Open the folder");
/// window.Until(() => opened.All is ["D:\\Backups\\"], "The folder did not open.");
/// </code>
/// </summary>
public sealed class OpenedOutside : IDisposable
{
    private readonly ConcurrentQueue<ProcessStartInfo> starts = new();
    private readonly Action<ProcessStartInfo>? before = Outside.Heard;

    /// <summary>From here on nothing opens.</summary>
    public OpenedOutside() => Outside.Heard = starts.Enqueue;

    /// <summary>Each as one line, the file or address and then the arguments.</summary>
    public string[] All => [.. starts.Select(start => string.Join(' ', ((string[])[start.FileName, start.Arguments, .. start.ArgumentList]).Where(word => word.Length > 0)))];

    /// <summary>The same with everything that Windows would get.</summary>
    public IReadOnlyCollection<ProcessStartInfo> Starts => starts;

    /// <summary>What opens from here on opens really.</summary>
    public void Dispose() => Outside.Heard = before;
}
