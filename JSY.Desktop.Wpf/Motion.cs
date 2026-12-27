using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Jsy.Desktop;

/// <summary>
/// A short movement that shows where something came from: a panel slides in, everything else fades in.
/// Only the finished picture moves. Nothing is laid out again, and the element is in its place and ready for the keyboard from the start.
/// </summary>
public static class Motion
{
    private const int Panel = 180, Quick = 120;
    private const double Way = 24;

    /// <summary>False when Windows shows no animations, over remote desktop and without a graphics card. Then everything is there at once.</summary>
    public static bool IsOn => SystemParameters.ClientAreaAnimation && !SystemParameters.IsRemoteSession && RenderCapability.Tier >> 16 >= 2;

    /// <summary>For a panel that just took its place: it comes from the right, in 0.18 seconds.</summary>
    public static void Slide(UIElement? element)
    {
        if (element is null || !IsOn) return;
        var way = new TranslateTransform();
        element.RenderTransform = way;
        Picture(element, Panel, () =>
        {
            // A new slide of the same panel has its own.
            if (element.RenderTransform == way) element.ClearValue(UIElement.RenderTransformProperty);
        });
        way.BeginAnimation(TranslateTransform.XProperty, Move(Way, 0, Panel));
    }

    /// <summary>For everything else that appears, such as a page or a message, in 0.12 seconds.</summary>
    public static void Fade(UIElement? element)
    {
        if (element is not null && IsOn) Picture(element, Quick, () => { });
    }

    /// <summary>Show the element as one picture while it appears.</summary>
    private static void Picture(UIElement element, int time, Action done)
    {
        var picture = new BitmapCache(VisualTreeHelper.GetDpi(element).DpiScaleX * Theme.TextZoom) { SnapsToDevicePixels = true };
        element.CacheMode = picture;
        var appear = Move(0, 1, time);
        appear.Completed += (_, _) =>
        {
            if (element.CacheMode == picture) element.ClearValue(UIElement.CacheModeProperty);
            done();
        };
        element.BeginAnimation(UIElement.OpacityProperty, appear);
    }

    /// <summary>It ends at the value that the element has anyway, so nothing stays behind.</summary>
    private static DoubleAnimation Move(double from, double to, int time) => new(from, to, TimeSpan.FromMilliseconds(time), FillBehavior.Stop)
    {
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
    };
}
