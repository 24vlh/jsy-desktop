using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// A code that a phone reads, with a caption and the same value to copy. It is black on white in every look, because many phones read nothing else.
/// The application makes the squares, for example with a package for QR codes.
/// </summary>
public sealed class QrFrame : StackPanel
{
    /// <param name="squares">The dark squares by row and column, without the quiet edge.</param>
    /// <param name="caption">What to do with it, for example "Scan it with the camera of your phone."</param>
    /// <param name="value">What is in the code, for someone without a camera. Empty for a secret that should not show.</param>
    /// <param name="what">What the value is, for example "Address".</param>
    public QrFrame(bool[,] squares, string caption, string value = "", string what = "")
    {
        ArgumentNullException.ThrowIfNull(squares);
        ArgumentException.ThrowIfNullOrWhiteSpace(caption);
        var code = new Code(squares);
        AutomationProperties.SetName(code, caption);
        Children.Add(code);
        Children.Add(new Slot(0, 8, 0, 0) { Child = Words.Small(caption) });
        if (value.Length > 0) Children.Add(new Slot(0, 8, 0, 0) { Child = new Fact(what.Length > 0 ? what : Lang.Say("qr.value"), value) { CanCopy = true } });
    }

    private sealed class Code : FrameworkElement
    {
        // The standard asks for four empty squares around the code.
        private const int Edge = 4;
        private const double Usual = 200;
        private readonly bool[,] squares;

        public Code(bool[,] squares)
        {
            this.squares = squares;
            HorizontalAlignment = HorizontalAlignment.Left;
        }

        private int Side => Math.Max(squares.GetLength(0), squares.GetLength(1)) + 2 * Edge;

        /// <summary>Every square has the same whole number of pixels, so the edges stay sharp.</summary>
        private double Square => Math.Max(2, Math.Round(Usual / Side * Scale)) / Scale;

        private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.TextZoom;

        protected override Size MeasureOverride(Size room) => new(Side * Square, Side * Square);

        protected override void OnRender(DrawingContext context)
        {
            double one = Square;
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, Side * one, Side * one));
            var dark = new StreamGeometry();
            using (var lines = dark.Open())
                for (int row = 0; row < squares.GetLength(0); row++)
                    for (int column = 0; column < squares.GetLength(1); column++)
                    {
                        if (!squares[row, column]) continue;
                        // Squares beside each other are one bar, without a line between them.
                        int from = column;
                        while (column + 1 < squares.GetLength(1) && squares[row, column + 1]) column++;
                        double left = (from + Edge) * one, right = (column + 1 + Edge) * one, top = (row + Edge) * one;
                        lines.BeginFigure(new Point(left, top), true, true);
                        lines.PolyLineTo([new Point(right, top), new Point(right, top + one), new Point(left, top + one)], false, false);
                    }
            dark.Freeze();
            context.DrawGeometry(Brushes.Black, null, dark);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Image);
    }
}
