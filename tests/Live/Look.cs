using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Jsy.Desktop;

/// <summary>The running controls against Values.json, and the standard controls that got new behaviour with the look.</summary>
internal static partial class LiveChecks
{
    private static readonly Lazy<JsonElement> Values = new(() =>
    {
        using var file = typeof(Theme).Assembly.GetManifestResourceStream("Values.json")!;
        return JsonDocument.Parse(file).RootElement.Clone();
    });

    /// <summary>No computer needs the font installed. Without it in the package Windows would draw other letters, and nothing would say so.</summary>
    private static void FontOfThePackage()
    {
        var text = Text("Ștergeți fișierul „raport” în 25 de zile");
        using var window = new Fixture(text);
        foreach (var weight in new[] { FontWeights.Normal, FontWeights.SemiBold, FontWeights.Bold })
        {
            Check(new Typeface(text.FontFamily, FontStyles.Normal, weight, FontStretches.Normal).TryGetGlyphTypeface(out var face), $"There is no font for {weight}.");
            Check(face.FontUri.ToString().Contains("JSY.Desktop.Wpf", StringComparison.OrdinalIgnoreCase), $"{weight} comes from {face.FontUri}.");
            Equal(weight, face.Weight, "The package lacks a weight.");
            string missing = string.Concat("ăâîșțĂÂÎȘȚ„”–0123456789€".Where(sign => !face.CharacterToGlyphMap.ContainsKey(sign)));
            Equal("", missing, $"{weight} lacks letters.");
        }
    }

    private static void Look()
    {
        static void Fits(string key, string wanted, string place)
        {
            var colour = ((SolidColorBrush)Colour(key)).Color;
            Equal(wanted, $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}", $"The colour {key} is wrong in {place}.");
        }
        var colours = Values.Value.GetProperty("colour");
        foreach (string mode in new[] { "light", "dark" })
            foreach (var accent in Enum.GetValues<Accent>())
            {
                Theme.Apply(app.Resources, mode == "light" ? Appearance.Light : Appearance.Dark, accent);
                foreach (var colour in colours.GetProperty(mode).EnumerateObject().Where(colour => colour.Name != "backdrop")) Fits(colour.Name, colour.Value.GetString()!, mode);
                var chosen = Values.Value.GetProperty("accent").GetProperty(accent.ToString().ToLowerInvariant());
                foreach (var (key, name) in new[] { ("accent", mode), ("on-accent", "on_" + mode), ("accent-soft", "soft_" + mode) })
                    Fits(key, chosen.GetProperty(name).GetString()!, $"{mode} with {accent}");
            }
        if (!SystemParameters.HighContrast)
        {
            Theme.Apply(app.Resources, Appearance.Contrast);
            foreach (var colour in colours.GetProperty("contrast").EnumerateObject()) Fits(colour.Name.Replace('_', '-'), colour.Value.GetString()!, "contrast");
        }

        Theme.Apply(app.Resources, Appearance.Light);
        Control[] fields = [new Button { Content = "Save" }, new BusyButton { Content = "Save" }, new TextBox { Text = "Name" }, new PasswordBox { Password = "sample" }, new ComboBox { Items = { "One" }, SelectedIndex = 0 }];
        var dots = new MenuButton("More", () => []) { HorizontalAlignment = HorizontalAlignment.Left };
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(3));
        var texts = Values.Value.GetProperty("type").GetProperty("steps").EnumerateObject().Where(step => step.Name is "title" or "heading" or "lead" or "body" or "small").ToArray();
        var words = texts.Select(step =>
        {
            var text = Text("Words");
            text.SetResourceReference(FrameworkElement.StyleProperty, char.ToUpperInvariant(step.Name[0]) + step.Name[1..] + "Text");
            return text;
        }).ToArray();
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (UIElement part in (UIElement[])[.. fields, dots, .. words, list]) panel.Children.Add(part);
        using var window = new Fixture(panel, height: 760);
        Equal(5, texts.Length, "The text sizes are missing.");
        for (int i = 0; i < texts.Length; i++)
        {
            Equal(texts[i].Value[0].GetDouble(), words[i].FontSize, $"The text size {texts[i].Name} is wrong.");
            Equal(texts[i].Value[1].GetDouble(), words[i].ActualHeight, $"The line height of {texts[i].Name} is wrong.");
        }
        foreach (bool compact in new[] { true, false })
        {
            Theme.Apply(app.Resources, Appearance.Light, Accent.Rust, compact);
            window.Render();
            var sizes = Values.Value.GetProperty("density").GetProperty(compact ? "compact" : "regular");
            foreach (var field in fields) Equal(sizes.GetProperty("control").GetDouble(), field.ActualHeight, $"The {field.GetType().Name} has the wrong height.");
            Equal(new Size(sizes.GetProperty("control").GetDouble(), sizes.GetProperty("control").GetDouble()), dots.RenderSize, "The button with three dots is not square.");
            Equal(sizes.GetProperty("row").GetDouble(), Parts<ListBoxItem>(list).First().ActualHeight, "The rows of a list have the wrong height.");
        }
    }

    private static void Tabs()
    {
        var inside = new TextBox();
        var tabs = new TabControl { Items = { new TabItem { Header = "Details", Content = inside }, new TabItem { Header = "History", Content = Text("Nothing yet") }, new TabItem { Header = "Off", IsEnabled = false } } };
        using var window = new Fixture(new StackPanel { Children = { tabs } });
        var (first, second) = ((TabItem)tabs.Items[0]!, (TabItem)tabs.Items[1]!);
        InEveryTheme(window, mode =>
        {
            Check(Part<Border>(first, "Line") is { IsVisible: true } line && line.Background == Colour("accent") && first.Foreground == Colour("text"), $"The chosen tab ignores {mode}.");
            Check(!Part<Border>(second, "Line").IsVisible && second.Foreground == Colour("text-muted"), $"The other tab ignores {mode}.");
            Check(((TabItem)tabs.Items[2]!).Foreground == Colour("disabled"), $"The disabled tab ignores {mode}.");
        });
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(first.IsKeyboardFocused && HasOutline(first), "Tab does not lead to the chosen tab.");
        window.Press(Key.Right);
        Check(second is { IsSelected: true, IsKeyboardFocused: true }, "The right arrow does not choose the next tab.");
        window.Press(Key.Right);
        Check(first.IsSelected, "After the last tab the arrow should start again.");
        window.Press(Key.Tab);
        Check(inside.IsKeyboardFocused, "Tab does not lead into the content.");
        window.Press(Key.Tab);
        Check(window.After.IsKeyboardFocused, "Tab does not leave the tabs.");
        window.Click(second);
        Check(second.IsSelected, "A click does not choose the tab.");
        Equal("Tab", window.Find("Details") is { Type: "TabItem" } ? "Tab" : "", "A screen reader cannot find the tab.");
        double width = first.ActualWidth;
        Theme.SetCount(first, "5");
        window.Render();
        var count = Part<TextBlock>(first, "Count");
        Check(count is { IsVisible: true, Text: "5", FontSize: 14 } && count.Foreground == Colour("text-muted") && count.FontWeight == FontWeights.Normal, "The number of the tab is missing or has the wrong look.");
        Equal("5", window.Find("Details")?.Status, "The number of the tab is not read.");
        Theme.SetCount(first, "");
        window.Render();
        Check(!count.IsVisible && first.ActualWidth == width, "A tab without a number should take no room for it.");
    }

    private static void ShownPassword()
    {
        var box = new PasswordBox { Password = "sample" };
        AutomationProperties.SetName(box, "Key password");
        var plain = new PasswordBox();
        PasswordReveal.SetIsOffered(plain, false);
        using var window = new Fixture(new StackPanel { Width = 300, Children = { box, plain } });
        PasswordReveal Eye() => Parts<PasswordReveal>(box).Single();
        TextBox? Shown() => Parts<TextBox>(box).SingleOrDefault();
        double height = box.ActualHeight;
        int changes = 0;
        box.PasswordChanged += (_, _) => changes++;
        Check(!Parts<PasswordReveal>(plain).Single().IsVisible, "The button shows although it is not offered.");
        Check(Shown() is null, "The password shows without being asked for.");

        window.Before.Focus();
        window.Press(Key.Tab);
        Check(box.IsKeyboardFocused && Part<Border>(box, "Ring").IsVisible, "Tab does not lead to the field.");
        window.Press(Key.Tab);
        Check(Eye().IsKeyboardFocused, "Tab does not lead to the button in the field, but to " + Keyboard.FocusedElement + ".");
        Check(!Part<Border>(box, "Ring").IsVisible && HasOutline(Eye()), "The button should have the ring, not the field.");
        Equal("Show password", AutomationProperties.GetName(Eye()), "The button has the wrong name.");
        window.Press(Key.Space);
        Equal("sample", Shown()?.Text, "The password does not show.");
        Check(Eye().IsKeyboardFocused && AutomationProperties.GetName(Eye()) == "Hide password", "The button lost the keyboard or kept its name.");
        Equal(height, box.ActualHeight, "The field changed its height.");
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        Check(Shown()!.IsKeyboardFocused, "Shift+Tab does not lead to the text, but to " + Keyboard.FocusedElement + ".");
        Shown()!.Text = "sample two";
        Equal("sample two", box.Password, "Typing in the shown text does not change the password.");
        Equal(1, changes, "One change was reported more than once.");
        window.Press(Key.Tab, with: ModifierKeys.Shift);
        Check(window.Before.IsKeyboardFocused, "Shift+Tab does not leave the field, but stays on " + Keyboard.FocusedElement + ".");
        box.Focus();
        window.Render();
        Check(Shown()!.IsKeyboardFocused, "The field itself should hand the keyboard to the shown text.");
        box.Password = "from the app";
        window.Render();
        Equal("from the app", Shown()?.Text, "The shown text does not follow the app.");
        window.Click(Eye());
        Check(Shown() is null && box is { Password: "from the app", IsKeyboardFocused: true }, "Hiding lost the password or the keyboard.");
        window.Click(Eye());
        Check(Shown() is { IsKeyboardFocused: true } text && text.CaretIndex == text.Text.Length, "After a click the typing should go on at the end.");
        box.Clear();
        window.Render();
        Check(Shown() is null && box.IsKeyboardFocused, "A cleared field should hide its text and keep the keyboard.");
        box.Password = "again";
        window.Click(Eye());
        box.Visibility = Visibility.Collapsed;
        window.Render();
        box.Visibility = Visibility.Visible;
        window.Render();
        Check(Shown() is null, "The password still shows after the field was away.");
        Theme.SetIsInvalid(box, true);
        window.Render();
        Check(Part<Border>(box, "Outline") is { BorderThickness.Top: 2 } edge && edge.BorderBrush == Colour("negative"), "A wrong password is not marked.");
    }

    private static void OwnWords()
    {
        Lang.Use("ro");
        try
        {
            var text = new TextBox { Text = "Backup plan" };
            using var window = new Fixture(new StackPanel { Children = { text } });
            text.Focus();
            text.SelectAll();
            window.Press(Key.Apps);
            var menu = OpenMenu() ?? throw new InvalidOperationException("The text box has no menu.");
            Equal("Decupează|Copiază|Lipește", string.Join('|', menu.Items.OfType<MenuItem>().Select(item => item.Header)), "The menu of a text box speaks another language.");
            window.Press(Key.Escape);
        }
        finally { Lang.Use("en"); }
    }
}
