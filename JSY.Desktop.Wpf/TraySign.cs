using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// The sign beside the clock of an application that goes on working without its window, for example one that keeps keys ready for other programs.
/// Give it to <see cref="AppShell.Sign"/>: closing the window then only hides it. Offer "Quit" in its menu with <see cref="AppShell.Quit"/>.
/// </summary>
public sealed class TraySign : IDisposable
{
    private const int Called = 0x8001, Add = 0, Change = 1, Remove = 2, SetVersion = 4, Chosen = 0x400, ChosenByKey = 0x401, MenuAsked = 0x7B;
    private readonly HwndSource window;
    private readonly DispatcherTimer again = Clocks.New(TimeSpan.FromSeconds(2));
    private readonly int taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly ContextMenu menu = new() { Placement = PlacementMode.MousePoint };
    private readonly Func<IEnumerable<Command?>> commands;
    private readonly ImageSource? icon;
    private nint drawn;
    private string words = "";
    private State? state;

    /// <param name="name">The application. The pointer shows it together with <see cref="Words"/>.</param>
    /// <param name="icon">Null takes the icon of the program.</param>
    /// <param name="commands">The menu, made each time it opens. A null draws a line.</param>
    public TraySign(string name, ImageSource? icon, Func<IEnumerable<Command?>> commands)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        this.icon = icon;
        this.commands = commands ?? throw new ArgumentNullException(nameof(commands));
        const int popup = unchecked((int)0x80000000), tool = 0x80;
        // Windows tells only real windows that the taskbar was made again, so this one is real and never shown.
        window = new HwndSource(new HwndSourceParameters(name) { WindowStyle = popup, ExtendedWindowStyle = tool, Width = 0, Height = 0 });
        window.AddHook(Listen);
        again.Tick += (_, _) => Show();
        Show();
    }

    public string Name { get; }

    /// <summary>What is true now, for example "Keys open until 18:30". Together with the name at most 127 letters.</summary>
    public string Words { get => words; set { words = value ?? ""; Show(); } }

    /// <summary>A dot in the colour of a state at the corner of the icon. Say the same in <see cref="Words"/>. Null shows none.</summary>
    public State? State { get => state; set { state = value; Show(); } }

    /// <summary>The person pressed the sign. In a shell the window comes back by itself.</summary>
    public event Action? Pressed;

    /// <summary>
    /// While Windows starts, its taskbar can be missing or too busy to answer. It may also have taken a sign and said no, so the next attempt changes the one that is there before it adds one.
    /// An application without a window depends on this sign.
    /// </summary>
    private void Show()
    {
        // The application can still set words after the person turned the sign off.
        if (window.IsDisposed) return;
        nint before = drawn;
        drawn = Draw();
        var data = Now();
        bool isThere = Shell_NotifyIconW(Change, ref data) || Shell_NotifyIconW(Add, ref data);
        if (isThere) Shell_NotifyIconW(SetVersion, ref data);
        if (again.IsEnabled == isThere) again.IsEnabled = !isThere;
        if (before != 0) DestroyIcon(before);
    }

    private Data Now() => new()
    {
        Size = Marshal.SizeOf<Data>(), Window = window.Handle, Id = 1, Flags = 1 | 2 | 4 | 0x80, Message = Called, Icon = drawn,
        Tip = Cut(words.Length > 0 ? $"{Name}: {words}" : Name), Info = "", InfoTitle = "", Version = 4
    };

    private static string Cut(string text) => text.Length < 128 ? text : text[..126] + "…";

    private nint Listen(nint handle, int message, nint wide, nint exact, ref bool handled)
    {
        if (message == taskbarCreated) Show();
        if (message != Called) return 0;
        handled = true;
        switch ((int)(exact & 0xFFFF))
        {
            case Chosen or ChosenByKey: Pressed?.Invoke(); break;
            case MenuAsked: Open(); break;
        }
        return 0;
    }

    private void Open()
    {
        menu.Items.Clear();
        foreach (var item in MenuButton.Items(commands())) menu.Items.Add(item);
        menu.IsOpen = true;
        // Only a menu in front goes away again when the person presses somewhere else.
        if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
    }

    /// <summary>The icon of the application in the size of the taskbar, with the dot.</summary>
    private nint Draw()
    {
        int size = Math.Max(16, GetSystemMetrics(49));
        var source = icon is BitmapFrame { Decoder: { Frames.Count: > 1 } decoder }
            ? decoder.Frames.Where(frame => frame.PixelWidth >= size).MinBy(frame => (frame.PixelWidth, -frame.Format.BitsPerPixel)) ?? decoder.Frames.MaxBy(frame => frame.PixelWidth)! : icon ?? ProgramIcon.At(size) ?? ProgramIcon.Usual();
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(source, new Rect(0, 0, size, size));
            if (state is { } known && Application.Current?.TryFindResource(Tone.Of(known).Colour) is Brush colour)
            {
                double half = size * .22;
                var middle = new Point(size - half - .5, size - half - .5);
                // The edge keeps the dot apart from the icon.
                context.DrawEllipse(Application.Current.TryFindResource("raised") as Brush, null, middle, half + .5, half + .5);
                context.DrawEllipse(colour, null, middle, half - .5, half - .5);
            }
        }
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[size * size * 4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
        var parts = new IconParts { IsIcon = true, Mask = CreateBitmap(size, size, 1, 1, new byte[(size + 15) / 16 * 2 * size]), Colour = CreateBitmap(size, size, 1, 32, pixels) };
        nint made = CreateIconIndirect(ref parts);
        DeleteObject(parts.Mask);
        DeleteObject(parts.Colour);
        return made;
    }

    /// <summary>Take the sign away.</summary>
    public void Dispose()
    {
        if (window.IsDisposed) return;
        again.Stop();
        menu.IsOpen = false;
        var data = Now();
        Shell_NotifyIconW(Remove, ref data);
        if (drawn != 0) DestroyIcon(drawn);
        drawn = 0;
        window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int Size;
        public nint Window;
        public int Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconParts
    {
        [MarshalAs(UnmanagedType.Bool)] public bool IsIcon;
        public int X, Y;
        public nint Mask, Colour;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(int what, ref Data data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern nint CreateIconIndirect(ref IconParts parts);
    [DllImport("gdi32.dll")] private static extern nint CreateBitmap(int width, int height, int planes, int depth, byte[] pixels);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
}
