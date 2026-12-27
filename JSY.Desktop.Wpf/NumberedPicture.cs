using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>One place in a <see cref="NumberedPicture"/>.</summary>
/// <param name="X">From 0 at the left to 1 at the right.</param>
/// <param name="Y">From 0 at the top to 1 at the bottom.</param>
/// <param name="Title">What is there, for example "Power".</param>
public sealed record PicturePlace(double X, double Y, string Title, string Detail = "");

/// <summary>
/// A picture with numbers, and the same numbers with words beside it, or below it when there is no room. For example the back of a device and which cable goes where.
/// The numbers can be read on every picture and in every look.
/// </summary>
public sealed class NumberedPicture : StackPanel
{
    private readonly Stack lines = new();
    private readonly Marks picture;

    /// <param name="name">What the picture shows, for a screen reader.</param>
    /// <param name="wide">How wide the picture is at most.</param>
    public NumberedPicture(ImageSource picture, string name, double wide, params PicturePlace[] places)
        : this(new Image { Source = picture ?? throw new ArgumentNullException(nameof(picture)), Stretch = Stretch.Uniform }, name, wide, places) { }

    /// <summary>With a drawing in the colours of the look, usually a <see cref="LookDrawing"/>.</summary>
    public NumberedPicture(FrameworkElement picture, string name, double wide, params PicturePlace[] places)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(places);
        this.picture = new Marks(picture, places) { MaxWidth = wide, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(this.picture, name);
        for (int i = 0; i < places.Length; i++)
        {
            var words = new StackPanel { Children = { Words.Body(places[i].Title) } };
            if (places[i].Detail.Length > 0) words.Children.Add(Words.Small(places[i].Detail));
            var line = new Region { Child = new DockPanel { Children = { new StepNumber(i + 1) { Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top }, words } } };
            AutomationProperties.SetName(line, $"{i + 1} · {places[i].Title}" + (places[i].Detail.Length > 0 ? " · " + places[i].Detail : ""));
            lines.Children.Add(line);
        }
        Children.Add(this.picture);
        Children.Add(lines);
    }

    private bool IsBeside(double room) => room >= picture.MaxWidth + 24 + 220;

    protected override Size MeasureOverride(Size room)
    {
        if (!IsBeside(room.Width) || double.IsInfinity(room.Width))
        {
            lines.Margin = new Thickness(0, 12, 0, 0);
            return base.MeasureOverride(room);
        }
        lines.Margin = new Thickness(24, 0, 0, 0);
        picture.Measure(new Size(picture.MaxWidth, room.Height));
        lines.Measure(new Size(room.Width - picture.DesiredSize.Width, room.Height));
        return new Size(room.Width, Math.Max(picture.DesiredSize.Height, lines.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (!IsBeside(size.Width)) return base.ArrangeOverride(size);
        picture.Arrange(new Rect(picture.DesiredSize));
        lines.Arrange(new Rect(picture.DesiredSize.Width, 0, size.Width - picture.DesiredSize.Width, size.Height));
        return size;
    }

    private sealed class Marks : Panel
    {
        private readonly PicturePlace[] places;
        private readonly FrameworkElement image;

        public Marks(FrameworkElement picture, PicturePlace[] places)
        {
            this.places = places;
            Children.Add(image = picture);
            for (int i = 0; i < places.Length; i++)
            {
                // The ground around the number keeps it apart from the picture.
                var number = new StepNumber(i + 1);
                number.Mark(StepMark.Now);
                Children.Add(number);
            }
        }

        protected override Size MeasureOverride(Size room)
        {
            foreach (UIElement part in Children) part.Measure(room);
            return image.DesiredSize;
        }

        protected override Size ArrangeOverride(Size size)
        {
            image.Arrange(new Rect(size));
            for (int i = 0; i < places.Length; i++)
            {
                var number = Children[i + 1].DesiredSize;
                double left = Math.Clamp(places[i].X * size.Width - number.Width / 2, 0, Math.Max(0, size.Width - number.Width));
                double top = Math.Clamp(places[i].Y * size.Height - number.Height / 2, 0, Math.Max(0, size.Height - number.Height));
                Children[i + 1].Arrange(new Rect(new Point(left, top), number));
            }
            return size;
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Image);
    }
}
