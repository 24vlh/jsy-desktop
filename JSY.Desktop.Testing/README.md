# JSY.Desktop.Testing

Tests for Windows applications made with JSY Desktop. A test uses the application as a person does: with keys, the pointer and what a screen reader hears. It also photographs every screen in every size, look and language, and names words that are cut off. A quiet ground stands behind the window in each picture, so the desktop of the test computer never shows.

Keyboard and pointer are really used, so run the tests in a virtual machine or on a computer that nobody needs meanwhile. The screen should have at least 1920 by 1080 points. `Validity.Today` keeps sample dates the same on every day.

## Set up

Make a console program for net10.0-windows with `UseWPF`, reference your application and this package, and add `using static Jsy.Desktop.Testing.Checks;`.

```csharp
[STAThread]
static int Main(string[] arguments)
{
    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
    var started = AppStart.Begin(app, new AppOptions("My tests") { DataFolder = Path.GetTempPath(), From = typeof(MainWindow).Assembly, ShowError = Unexpected }, [])!;
    MainWindow Window() => new(started, Samples.Keys);

    if (arguments is ["pictures", var folder, .. var part])
        return new Pictures(Window)
            .Add("keys", _ => { })
            .Add("key", screen => screen.Row(0))
            .Add("new-key", screen => screen.Press("New key"))
            .Add("remove", screen => screen.Menu(0).Item("Remove…"))
            .Run(folder, part is [var one] ? one : "1/1");

    return Run(arguments, before: null,
        ("Enter saves a new key", () =>
        {
            using var window = new TestWindow(Window());
            window.Invoke("New key");
            window.Press(Key.Enter);
            Check(window.Heard().Any(words => words.Contains("name")), "The missing name was not said.");
        }));
}
```

## What there is

| Name | For |
| --- | --- |
| `TestWindow` | One window or one part. `Press`, `Click`, `Point` and `Drag` use it, `Invoke` presses a button and `Toggle` turns a switch as a screen reader does, `Invoke("Open")` also finds "Open, Licence" when no other button begins like that, `DragContent` drops files without a path as a mail program does, `Heard` gives what was announced, with the words of that moment, `Find` and `Ask` what a screen reader knows, and both find the first "Open, Licence" for "Open" when nothing is called just that, `Until` waits for something |
| `Checks` | `Check`, `Equal` and `Throws` stop a check with a message. `Parts` finds what is drawn inside something, `HasOutline` the ring of the keyboard. `Run` runs all checks and prints the results. A mistake in the code of a job, a command or a setting fails the check, although the person only reads that something did not work. `Unexpected` as `AppOptions.ShowError` lets an error that nobody handled fail the check, where the application would show it and wait for a person |
| `OpenedOutside` | While it lives, nothing that `Outside` opens starts. `All` has one line for each, for example `https://example.com`. Use it in a check that presses such a button, otherwise a browser opens in the test |
| `InventedDrives` | The drives, folders and files of an invented computer. While it is there, a `PathField` asks it and never the real one, so a test says the same on every computer: `new InventedDrives().Drive("D:", 412_000_000_000).Folder(@"D:\Linux")`. A folder with `mayWrite: false` refuses, and `Gone("D:")` takes a drive away |
| `Pictures` | Every screen in the usual window in light, dark and contrast, and narrow and with large text in light, all of that in every language. Size, look and language are three things: `Run("folder", looks: Looks.Dark, sizes: Sizes.Wide, languages: "ro")` takes only these, and the file is called `keys-wide-dark-ro.png`. `Add("home", …, Sizes.All)` adds the whole screen. `Add("home", …, inEveryColour: true)` adds the other six colours that a person can choose, in light and dark, such as `home-wide-dark-en-blue.png`. That is enough for the first page, the page with the most controls and the settings. Lead to a screen with the words of the application, `screen.Press(Lang.Say("item.add"))`, because they are others in each language. `Screen.Shot` says which picture it is. `Run(folder, "2/3")` makes the second third, to share the work between computers, and `Run(folder, "keys,help")` only the screens with these words. A screen that never ends stops the run and is named. It names words that are cut off, controls that a screen reader could not name, buttons that a person sees and cannot press because something without a picture lies over them, windows with more than one main button and words that a language lacks. Beside each picture, `keys-wide-light-en.press.json` lists what a person can press in it and where it stands, see `Pressable`. Under SAME it lists sentences that are the same in every language, so somebody forgot them. A window that keeps a secret out of screen pictures is open to these pictures only, so give it invented data |
| `Pressable` | One thing in a picture that a person can press: `Text` is its whole name as a screen reader says it, `On` the words that stand on it when the name says more, `Row` marks a row of a list, `From` the words of the application when a part of them changes, such as "More for {0}" (those of `On` when the name says more), and then its kind and place. `Pressable.Read(file)` reads the list of a picture, `Pressable.In(window)` makes one. What is off, covered or out of view is not in it |
| `Pictures.Tour` | Goes through every screen with Tab. `Tour("tour.txt")` names controls that Tab never reaches, that show no ring, stay out of view or have no name, and writes the way through each screen into the file |
| `Pictures.Widths` | `pictures.Widths()` in place of `Run` gives every screen every width from 320 to 1440, growing and shrinking, about 10 seconds for a page. It names screens whose layout never comes to rest, where the window would hang, those that look different after another width, and what moves by itself. `Checks.Widths` does the same with one part |
| `Screen` | The way to a picture: `Page`, `Row`, `Tick`, `Menu`, `Item`, `Press`, `Type`, `Over`, `To` a heading, `End`. `Row` presses the row as a person does, and fails when it chose nothing or its panel stayed closed. `Tick` ticks rows. Raising `Click` on a tick box ticks nothing. `Item` refuses a line of a menu that is off and says why it is. A check takes the same way with `window.Steps` |
