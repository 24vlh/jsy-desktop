using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// When something of the library gets its turn. A slow computer that shows an endless movement can be busy with drawing all the time.
/// WPF then never comes to the priority Background, which its clocks have by default: a secret would stay in the clipboard, and running work would seem to stand still.
/// </summary>
internal static class Clocks
{
    /// <summary>For work that comes after drawing and lets the person go first. It has its turn twice a second also while the window draws all the time.</summary>
    public const DispatcherPriority Late = DispatcherPriority.Input;

    /// <summary>Pictures a second of an endless movement. Between two of them there is time for everything else.</summary>
    public const int Pictures = 30;

    /// <summary>A clock that is on time.</summary>
    public static DispatcherTimer New(TimeSpan interval = default) => new(DispatcherPriority.Normal) { Interval = interval };
}
