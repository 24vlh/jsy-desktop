using System.IO;
using System.Windows;
using System.Windows.Input;
using Jsy.Desktop;
using Jsy.Desktop.Testing;
using JsyApp;
using static Jsy.Desktop.Testing.Checks;

/// <summary>Checks the application as a person uses it, or photographs its screens: pictures FOLDER [1/3].</summary>
internal static class Tests
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        var place = Directory.CreateTempSubdirectory();
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var started = AppStart.Begin(app, JsyApp.Program.Options with { DataFolder = place.FullName, LanguageCode = "en", ShowError = Unexpected }, [])!;
            MainWindow Window(params Item[] items)
            {
                started.Data.Set("items", items);
                return new MainWindow(started);
            }
            Item[] sample = [new("1", "Letters", "From 2019 until today"), new("2", "Photos", "Only the best ones"), new("3", "Contracts", "Signed copies")];

            if (arguments is ["pictures", var folder, .. var part])
                return new Pictures(() => Window(sample))
                    // The first page, the one with the most controls and the settings are enough to show every colour that a person can choose.
                    .Add("items", _ => { }, inEveryColour: true)
                    .Add("item", screen => screen.Row(0))
                    .Add("add", screen => screen.Press(Lang.Say("item.add")), inEveryColour: true)
                    .Add("remove", screen => screen.Menu(0).Item(Lang.Say("item.remove")))
                    .Add("settings", screen => screen.Press(Lang.Say("settings.title")), inEveryColour: true)
                    .Add("help", screen => screen.Press(Lang.Say("help.title")))
                    .Add("about", screen => screen.Press(Lang.Say("settings.title")).Press(Lang.Say("about.title")))
                    .Run(folder, part is [var one] ? one : "1/1");

            return Run(arguments, before: null,
                ("Every text has both languages", () =>
                {
                    Equal("", string.Join(", ", Lang.Differences()), "Texts are missing");
                    Equal("", string.Join(", ", Lang.Replaced), "A text here has the name of one in the library and takes its place");
                    Equal("", string.Join(", ", new HelpSubjects(typeof(MainWindow).Assembly).Differences()), "Help is missing");
                }),
                ("A new item needs a name", () =>
                {
                    using var window = new TestWindow(Window());
                    window.Press(Key.N, with: ModifierKeys.Control);
                    window.Press(Key.Enter);
                    Check(window.Heard().Any(words => words.Contains("Give it a name.")), "Nobody said what is missing.");
                    ((System.Windows.Controls.TextBox)Keyboard.FocusedElement).Text = "Letters";
                    window.Press(Key.Enter);
                    Equal(1, started.Data.Get("items", Array.Empty<Item>()).Length, "The item was not kept");
                }),
                ("A row shows its work and the result", () =>
                {
                    using var window = new TestWindow(Window(sample[0]));
                    RowState State() => Parts<RowState>(window.Window).First();
                    Equal("Not checked", State().Label, "The state before the check is wrong");
                    window.Click(Parts<System.Windows.Controls.ListBoxItem>(window.Window).First());
                    window.Invoke("Check now");
                    window.Until(() => State().IsRunning && State().Label.StartsWith("Checking"), $"The row does not show the check. It says {State().Label}.");
                    window.Until(() => State() is { IsRunning: false, Label: "In order" }, $"The row does not show the result. It says {State().Label}.");
                }));
        }
        finally { place.Delete(true); }
    }
}
