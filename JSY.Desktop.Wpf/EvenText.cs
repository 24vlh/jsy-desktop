using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>Text in which every character is equally wide: output, logs and fingerprints.</summary>
internal static class EvenText
{
    /// <summary>
    /// Consolas comes first, because WPF forms a line in it three times as fast as in Cascadia Mono. A font with ligatures or kerning always takes the slow way.
    /// A text box forms every line it gets, also those that nobody sees.
    /// </summary>
    public static readonly FontFamily Font = new("Consolas, Cascadia Mono");
}
