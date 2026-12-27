using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Things outside the computer: a card that is written, a picture that says which cable goes where, a light and a code for a phone. All devices are made up.</summary>
public sealed class DevicesPage
{
    /// <summary>https://example.net/start</summary>
    private static readonly string[] Code =
    [
        "#######..#..#.##..#######",
        "#.....#...######..#.....#",
        "#.###.#.###.#..#..#.###.#",
        "#.###.#..###..#...#.###.#",
        "#.###.#...#....#..#.###.#",
        "#.....#..#...###..#.....#",
        "#######.#.#.#.#.#.#######",
        "........###.##..#........",
        "###.#####.##.######...#..",
        ".#..##....##......#.....#",
        "#.######.#...#.....##.###",
        "....#..#...#.#####.....#.",
        ".....##.....##..###..#.##",
        "....##.#...####.###..#..#",
        "#.#.###..#.####.#.##..###",
        ".#..##..##..#####...#..#.",
        "#..####.#.####.#######...",
        "........##.#.####...##.##",
        "#######.###.#..##.#.##.##",
        "#.....#.#.####..#...##...",
        "#.###.#.#.#..#..######...",
        "#.###.#..##.##.#...####..",
        "#.###.#.#.#.#.#.#...#...#",
        "#.....#.###..##.#.#.##.#.",
        "#######.#.#..#.#####...##"
    ];

    public DevicesPage()
    {
        var squares = new bool[Code.Length, Code[0].Length];
        for (int row = 0; row < Code.Length; row++)
            for (int column = 0; column < Code[row].Length; column++) squares[row, column] = Code[row][column] == '#';
        Page = new ContentPage(
            new Stack(
                Words.Heading(Lang.Say("A guide that ends with its result")),
                new Border { Child = Guides.Card(), Height = 330 },
                Words.Heading(Lang.Say("Which cable goes where")),
                new NumberedPicture(Board(), Lang.Say("The back of the board with its connectors"), 340,
                    new PicturePlace(.17, .62, Lang.Say("Power"), Lang.Say("USB-C, 5 volts")),
                    new PicturePlace(.45, .62, Lang.Say("Internet"), Lang.Say("The cable from the wall or the modem")),
                    new PicturePlace(.75, .62, Lang.Say("This PC"), Lang.Say("The cable to the computer or a switch"))),
                Words.Heading(Lang.Say("What does the red light do?")),
                Lights()) { Gap = Gap.Wide },
            new Stack(
                Words.Heading(Lang.Say("Choose a card or drive")),
                Cards(),
                Words.Heading(Lang.Say("Go on with a phone")),
                new QrFrame(squares, Lang.Say("Scan it with the camera of your phone."), "https://example.net/start", Lang.Say("Address"))));
    }

    public UIElement Page { get; }

    /// <summary>A plain drawing with colours of the look. An application draws its own device, or takes a photograph.</summary>
    private static LookDrawing Board() => new LookDrawing(340, 130)
        .Fill("surface-soft", "M 10,0 H 330 A 10,10 0 0 1 340,10 V 120 A 10,10 0 0 1 330,130 H 10 A 10,10 0 0 1 0,120 V 10 A 10,10 0 0 1 10,0 Z", "border-strong")
        .Fill("surface", "M 46,70 H 70 A 8,8 0 0 1 78,78 V 84 A 8,8 0 0 1 70,92 H 46 A 8,8 0 0 1 38,84 V 78 A 8,8 0 0 1 46,70 Z", "border-strong")
        .Fill("surface", "M 118,46 H 188 V 108 H 118 Z M 220,46 H 290 V 108 H 220 Z", "border-strong")
        .Line("border-strong", "M 134,108 V 96 H 172 V 108 M 236,108 V 96 H 274 V 108")
        .Text("5 V", 49, 48).Text("WAN", 141, 24).Text("LAN", 245, 24);

    /// <summary>What is plugged in now. Two buttons play the hand of the person.</summary>
    private static Stack Cards()
    {
        Device disk = new("disk", "Studio SSD", "C:") { Blocked = Lang.Say("Windows runs from this disk.") }, old = new("old", Lang.Say("Archive"), Lang.Say("E:, {0} used", Lang.Size(412d * (1 << 30)))), card = new("card", "SD 64 GB", Lang.Say("F:, empty"));
        var choice = new DeviceChoice(Lang.Say("Put the card into the reader."));
        choice.Show([disk, old]);
        return new Stack(Words.Small(Lang.Say("A card that you plug in now is chosen for you. The disk with Windows can't be chosen.")), choice,
            new Cluster(new Command(Lang.Say("Show a new card"), () => choice.Show([disk, old, card])).Button(), new Command(Lang.Say("Show it empty"), () => choice.Show([])).Button()));
    }

    private static FrameworkElement Lights()
    {
        RadioButton Light(string rhythm, string words, string detail) => Choice.Card("light", new LightSign(rhythm), words, detail);
        return Choice.Cards(Lang.Say("The red light"),
            Light(".", Lang.Say("It is dark"), Lang.Say("No power arrives.")),
            Light("#", Lang.Say("It stays on"), Lang.Say("The board starts, or it waits for its card.")),
            Light("#.#.....", Lang.Say("Two beats, then a pause"), Lang.Say("Linux runs. All is well.")),
            Light("#.", Lang.Say("It blinks fast"), Lang.Say("The card can't be read.")));
    }
}
