using System.Text;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// What a program printed: read-only, in a font with equal widths, to select and copy.
/// Lines added at the end stay in view. Whoever scrolled up or selected something is left alone.
/// It keeps the last <see cref="LineLimit"/> lines. For errors in colour, a search and many more lines there is <see cref="LogView"/>.
/// </summary>
public sealed class OutputText : TextBox
{
    /// <summary>
    /// A full part is about 25 ms of work, or 100 ms in scripts that the font does not have. Between two parts the window answers the person.
    /// Parts begin small, because Windows loads the fonts of other scripts with the first lines. They only grow, and never by the time they took:
    /// a part also pays for a picture, however few lines it has, so smaller parts would make a slow computer even slower.
    /// </summary>
    private const int FirstLines = 50, MostLines = 500, MostText = 50000;

    private readonly Queue<string> waiting = new();
    private bool queued, writing, following;
    private int linesAtOnce = FirstLines, kept;

    public OutputText()
    {
        IsReadOnly = true;
        IsUndoEnabled = false;
    }

    /// <summary>How many lines stay. The oldest go in portions, and never while something is selected. 0 keeps everything.</summary>
    public int LineLimit { get; set; } = 10000;

    /// <summary>
    /// Add a line at the end, from the thread of the window. Many lines in a row are shown together, so a fast program does not slow the window.
    /// Clearing the text also drops the lines that still wait.
    /// </summary>
    public void AddLine(string line)
    {
        waiting.Enqueue(line);
        // These would be too old before they are shown.
        if (LineLimit > 0 && waiting.Count > LineLimit) waiting.Dequeue();
        if (queued) return;
        queued = true;
        Dispatcher.BeginInvoke(Write, Clocks.Late);
    }

    private void Write()
    {
        var lines = new StringBuilder();
        for (int i = 0; i < linesAtOnce && lines.Length < MostText && waiting.TryDequeue(out string? line); i++) lines.Append(line).Append(Environment.NewLine);
        linesAtOnce = Math.Min(MostLines, 2 * linesAtOnce);
        queued = waiting.Count > 0;
        if (queued) Dispatcher.BeginInvoke(Write, Clocks.Late);
        if (lines.Length == 0) return;
        writing = true;
        try
        {
            AppendText(lines.ToString());
            kept += lines.ToString().AsSpan().Count('\n');
            if (LineLimit > 0 && kept > LineLimit + LineLimit / 10 && (SelectionLength == 0 || kept > 2 * LineLimit)) Forget();
        }
        finally { writing = false; }
    }

    /// <summary>Take the oldest lines out. What the person reads stays where it is.</summary>
    private void Forget()
    {
        string text = Text;
        int start = 0;
        for (; kept > LineLimit; kept--) start = text.IndexOf('\n', start) + 1;
        double place = VerticalOffset, gone = GetRectFromCharacterIndex(start).Top - GetRectFromCharacterIndex(0).Top;
        Select(0, start);
        SelectedText = "";
        if (!following && double.IsFinite(gone)) ScrollToVerticalOffset(Math.Max(0, place - gone));
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        if (!writing)
        {
            string text = Text;
            if (text.Length == 0) waiting.Clear();
            kept = text.AsSpan().Count('\n');
        }
        // The sizes are still those from before the change. A whole text that is set at once shows its beginning.
        bool added = writing || e.Changes.Any(change => change.Offset > 0), full = ExtentHeight > ViewportHeight + 2;
        bool end = following || (full ? VerticalOffset + ViewportHeight >= ExtentHeight - 2 : added);
        base.OnTextChanged(e);
        if (!end || SelectionLength > 0 || following) return;
        following = true;
        Dispatcher.BeginInvoke(() =>
        {
            following = false;
            ScrollToEnd();
        }, DispatcherPriority.Loaded);
    }
}
