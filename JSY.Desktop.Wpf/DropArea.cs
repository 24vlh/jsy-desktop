using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// An area to drop files on. Give it a button that does the same, because dropping needs a pointer,
/// and Windows does not let files be dropped on an app that runs as administrator.
/// </summary>
public sealed class DropArea : Grid
{
    private readonly Rectangle edge = new() { RadiusX = 12, RadiusY = 12, StrokeThickness = 1 };
    private readonly Button? action;
    private UIElement? surface;
    private bool held, leaving, cover;

    /// <param name="title">What to do here, for example "Drop key files here".</param>
    /// <param name="detail">Which files, or what happens to them. It can be empty.</param>
    /// <param name="button">Chooses the same files with a dialog.</param>
    public DropArea(string title, string detail = "", Button? button = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var heading = Words.Body(title);
        heading.TextAlignment = TextAlignment.Center;
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 23, 16, 23), Children = { heading } };
        if (!string.IsNullOrWhiteSpace(detail))
        {
            var words = Words.Small(detail);
            words.TextAlignment = TextAlignment.Center;
            content.Children.Add(words);
        }
        if (button is not null)
        {
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(button);
        }
        // The whole area can be pressed like its button.
        if (button is not null)
        {
            MouseEnter += (_, _) => Draw();
            MouseLeave += (_, _) => Draw();
            MouseLeftButtonUp += (_, e) =>
            {
                if (!button.IsEnabled || e.Handled) return;
                e.Handled = true;
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
            };
        }
        action = button;
        Children.Add(edge);
        Children.Add(content);
        AutomationProperties.SetName(this, title);
        Surface = this;
        Draw();
    }

    /// <summary>
    /// May these files be dropped? Without it every file and folder may. It is asked while they are held, so answer from the names alone.
    /// What comes from a mail program has a name without a folder.
    /// </summary>
    public Func<IReadOnlyList<string>, bool>? Accepts { get; set; }

    /// <summary>The full paths of the files and folders that were dropped.</summary>
    public event Action<IReadOnlyList<string>>? Dropped;

    /// <summary>
    /// The same files with their content, when a name and a content are enough for you. Only with this event the area also takes attachments from a mail program,
    /// files from a browser and files out of a ZIP folder: they have no path and stay in memory.
    /// </summary>
    public event Action<IReadOnlyList<TakenFile>>? Taken;

    /// <summary>The element that takes the files. At first this area, but it can be the whole page around it.</summary>
    public UIElement Surface
    {
        get => surface!;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (surface is not null)
            {
                surface.PreviewDragEnter -= Enter;
                surface.PreviewDragOver -= Over;
                surface.PreviewDragLeave -= Leave;
                surface.PreviewDrop -= Take;
                surface.AllowDrop = false;
            }
            surface = value;
            surface.AllowDrop = true;
            surface.PreviewDragEnter += Enter;
            surface.PreviewDragOver += Over;
            surface.PreviewDragLeave += Leave;
            surface.PreviewDrop += Take;
        }
    }

    /// <summary>
    /// Show the area only while files are held over <see cref="Surface"/>. Put it above the page in the same Grid.
    /// </summary>
    public bool Cover
    {
        get => cover;
        set
        {
            cover = value;
            IsHitTestVisible = !value;
            Draw();
        }
    }

    /// <summary>Files that may be dropped are held over the surface.</summary>
    public bool IsHeld => held;

    private void Enter(object sender, DragEventArgs e) => Over(sender, e);

    private void Over(object sender, DragEventArgs e)
    {
        if (Names(e) is not { } files) return;
        leaving = false;
        // A text field inside the surface would otherwise refuse the files for the whole surface.
        e.Handled = true;
        bool fits = Accepts?.Invoke(files) != false;
        e.Effects = fits ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
        Hold(fits && e.Effects != DragDropEffects.None);
    }

    private void Leave(object sender, DragEventArgs e)
    {
        // Windows also reports this between two elements of the surface, and then goes on at once.
        leaving = true;
        Dispatcher.BeginInvoke(() => { if (leaving) Hold(false); }, Clocks.Late);
    }

    private void Take(object sender, DragEventArgs e)
    {
        if (Names(e) is not { } files) return;
        e.Handled = true;
        leaving = false;
        Hold(false);
        if (Accepts?.Invoke(files) == false) return;
        e.Effects = e.AllowedEffects & DragDropEffects.Copy;
        // The content is read before the other program takes it back. Explorer waits until this event ends, and the app may want to ask something first.
        var paths = Dragged.Paths(e.Data);
        var taken = paths is not null ? [.. paths.Select(TakenFile.At)] : Dragged.Read(e.Data, Dragged.Entries(e.Data)!);
        Dispatcher.BeginInvoke(() =>
        {
            if (paths is not null) Dropped?.Invoke(paths);
            Taken?.Invoke(taken);
        });
    }

    private string[]? Names(DragEventArgs e) => Dragged.Paths(e.Data) ?? (Taken is null ? null : Dragged.Entries(e.Data)?.Select(entry => entry.Name).ToArray());

    private void Hold(bool now)
    {
        if (held == now) return;
        held = now;
        Draw();
    }

    private void Draw()
    {
        bool ready = held || action is { IsEnabled: true } && IsMouseOver;
        edge.SetResourceReference(Shape.FillProperty, ready ? "accent-soft" : "surface-soft");
        edge.SetResourceReference(Shape.StrokeProperty, ready ? "accent" : "border-strong");
        edge.StrokeDashArray = ready ? null : [4, 3];
        if (cover) Visibility = held ? Visibility.Visible : Visibility.Collapsed;
        else ClearValue(VisibilityProperty);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
