using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Faults that applications found while they used the library.</summary>
internal static partial class LiveChecks
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowExW(nint parent, nint after, string kind, string? title);
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool IsSeen(nint window);

    private static void MenuSaysItsRow()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddMenu(folder => "More for " + folder.Name, folder => folder.Files == 1 ? [] : (IEnumerable<Command?>)[new Command("Rename", () => { }), new Command("Remove", () => { }) { IsDanger = true }]);
        list.SetItems([new("a", "Photos", 5), new("b", "Letters", 1)]);
        using var window = new Fixture(list);
        var dots = Parts<MenuButton>(list).ToArray();
        dots[0].Open();
        window.Render();
        var menu = OpenMenu()!;
        Equal("Photos", AutomationProperties.GetName((UIElement)menu.Items[0]!), "The menu should begin with the name of its row.");
        Check(Parts<TextBlock>((UIElement)menu.Items[0]!).Any(text => text is { Text: "Photos", IsVisible: true }), "The name of the row cannot be seen.");
        Equal("Rename|Remove", string.Join('|', menu.Items.OfType<MenuItem>().Select(item => item.Header)), "The name became an action.");
        dots[0].Close();
        dots[1].Open();
        window.Render();
        Check(!dots[1].IsOpen, "A row without actions opened a menu with nothing but its name.");
    }

    private static void ErrorAfterThePanel()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        SidePanel Failing(string title, bool closes)
        {
            var panel = new SidePanel { Title = title, Body = Words.Body("Something") };
            panel.SetCommands(new Command("Save " + title, async () =>
            {
                if (closes) shell.ClosePanel();
                await Task.Yield();
                throw new InvalidOperationException($"No room for {title}.");
            }));
            return panel;
        }
        bool Says(DependencyObject place, string words) => Parts<TextBlock>(place).Any(text => text.IsVisible && text.Text.Contains(words));
        var closed = Failing("one", closes: true);
        shell.Open(closed);
        window.Invoke("Save one");
        window.Until(() => Says(shell, "No room for one."), "Nobody could see the error of a panel that is closed.");
        var open = Failing("two", closes: false);
        shell.Open(open);
        window.Invoke("Save two");
        window.Until(() => Says(open, "No room for two."), "The error of an open panel belongs into it.");
    }

    /// <summary>What a screen reader hears when a finger or the pointer is on something.</summary>
    private static void PageUnderTheFinger()
    {
        foreach (int pages in (int[])[1, 2])
        {
            var button = new Button { Content = "Press me", HorizontalAlignment = HorizontalAlignment.Left };
            var shell = new AppShell("Test") { Width = 900, Height = 600 };
            for (int i = 0; i < pages; i++) shell.AddPage("Page " + i, () => i == 0 || button.Parent is null ? new ContentPage(new Stack(Words.Body("Words"), button)) : new Stack());
            using var window = Show(shell);
            window.Render();
            var found = UIElementAutomationPeer.CreatePeerForElement(shell).GetPeerFromPoint(button.PointToScreen(new Point(20, 10)));
            Equal("Press me", found?.GetName(), $"With {pages} pages the button is not found under the finger.");
        }
    }

    private static void QuietInContrast()
    {
        var words = new Command("Leave it", () => { }).Button(Jsy.Desktop.Look.Quiet);
        var symbol = new Command("Close", () => { }, "close").SymbolButton();
        using var window = new Fixture(new StackPanel { Children = { words, symbol } });
        try
        {
            Theme.Apply(Application.Current.Resources, Appearance.Light);
            window.Render();
            Check(((SolidColorBrush)words.BorderBrush).Color.A == 0, "A quiet button should have no frame in light.");
            Theme.Apply(Application.Current.Resources, Appearance.Contrast);
            window.Render();
            Check(((SolidColorBrush)words.BorderBrush).Color.A == 255 && words.BorderThickness.Left > 0, "In contrast a button of words looks like text.");
            Check(symbol.BorderThickness.Left == 0, "A symbol needs no frame.");
        }
        finally { Theme.Apply(Application.Current.Resources, Appearance.Light); }
    }

    private const string AsksFirst = "--asks-first";

    private static void SignOfASlowStart()
    {
        bool Shows()
        {
            for (nint window = 0; (window = FindWindowExW(0, window, "JsyStartSign", null)) != 0;) if (IsSeen(window)) return true;
            return false;
        }
        // An application can ask something before its first window. The person thinks about it, and the sign would stand in front of the question.
        InAFolder((folder, begin) =>
        {
            var asks = begin([AsksFirst]);
            Wait(() => WindowsOf(asks).Length > 0, "The question of the application does not show.");
            for (int i = 0; i < 40; i++, Thread.Sleep(100)) Check(!Shows(), "The sign of the start shows together with a question.");
            PostMessage(WindowsOf(asks)[0], 0x10, 0, 0);
            Wait(() => Logged(folder, "The window shows after "), "After the question the window should show, and the log should say how long that took.");
        });
        var sign = typeof(AppStart).Assembly.GetType("Jsy.Desktop.StartSign")!;
        sign.GetMethod("Begin")!.Invoke(null, ["Folder Guard"]);
        Thread.Sleep(1000);
        Check(!Shows(), "A usual start should show no sign.");
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        nint main = process.MainWindowHandle;
        for (int i = 0; i < 40 && !Shows(); i++) Thread.Sleep(100);
        Check(Shows(), "A slow start shows nothing.");
        process.Refresh();
        Equal(main, process.MainWindowHandle, "Windows takes the sign for the main window.");
        sign.GetMethod("End")!.Invoke(null, null);
        for (int i = 0; i < 20 && Shows(); i++) Thread.Sleep(100);
        Check(!Shows(), "The sign stays when the window is there.");
    }

    private static void WordsInXaml()
    {
        const string page = """<TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:jsy="clr-namespace:Jsy.Desktop;assembly=JSY.Desktop.Wpf" Text="{jsy:Say 'panel.close'}"/>""";
        string before = Lang.Current;
        try
        {
            Lang.Use("en");
            Equal("Close", ((TextBlock)XamlReader.Parse(page)).Text, "The words in XAML are wrong.");
            Lang.Use("ro");
            Equal("Închide", ((TextBlock)XamlReader.Parse(page)).Text, "XAML does not speak the language in use.");
        }
        finally { Lang.Use(before); }
    }
}
