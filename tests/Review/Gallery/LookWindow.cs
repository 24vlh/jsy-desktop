using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

/// <summary>Two pages for the review only: every colour with its name, and the distances, heights and corners.</summary>
internal sealed class LookWindow : AppShell
{
    public LookWindow() : base("JSY Desktop")
    {
        Header.Title = "JSY Desktop";
        AddPage(Lang.Say("Colours"), () => new ContentPage(new Stack(
            Words.Heading(Lang.Say("Surfaces and lines")),
            Row(("canvas", Lang.Say("Sheet with the work")), ("surface-soft", Lang.Say("Ground, and a group on the sheet")), ("surface", Lang.Say("Small mark")), ("raised", Lang.Say("Menu and field"))),
            Row(("border", Lang.Say("Line")), ("border-strong", Lang.Say("Edge of a field")), ("focus", Lang.Say("Keyboard focus"))),
            Words.Heading(Lang.Say("Text")),
            new Stack(Words.Body(Lang.Say("Text that is read")), Words.Body(Lang.Say("Text that explains"), muted: true)) { Gap = Gap.Tight },
            Words.Heading(Lang.Say("The accent, chosen by the application or the person")),
            Row(("accent", Lang.Say("Main button")), ("button", Lang.Say("Second button")), ("accent-soft", Lang.Say("Chosen row")), ("chosen", Lang.Say("Chosen entry of a menu"))),
            Words.Heading(Lang.Say("What a state means")),
            Row(("positive", Lang.Say("Good")), ("warning", Lang.Say("Needs you")), ("negative", Lang.Say("Failed")), ("info", Lang.Say("To know"))),
            Row(("positive-soft", Lang.Say("Good")), ("warning-soft", Lang.Say("Needs you")), ("negative-soft", Lang.Say("Failed")), ("info-soft", Lang.Say("To know"))))));
        AddPage(Lang.Say("Distances"), () => new ContentPage(new Stack(
            Words.Heading(Lang.Say("Room between parts")),
            Bars((4, Lang.Say("Name and its detail")), (8, Lang.Say("Two buttons")), (12, Lang.Say("Lines of a form")), (16, Lang.Say("Two groups")), (24, Lang.Say("Edge of the sheet")), (32, Lang.Say("Two parts of a page")), (40, Lang.Say("Two halves of a page"))),
            Words.Heading(Lang.Say("Corners")),
            new Cluster(Corner(4, Lang.Say("4, a mark")), Corner(8, Lang.Say("8, a button")), Corner(12, Lang.Say("12, a card and the sheet"))),
            Words.Heading(Lang.Say("Heights")),
            new Cluster(new Button { Content = Lang.Say("36, compact") }, new Button { Content = Lang.Say("44, with more room"), MinHeight = 44 }),
            Words.Heading(Lang.Say("Movement")),
            Words.Body(Lang.Say("A panel slides in 180 ms, everything else fades in 120 ms. Nothing moves when Windows shows no animations, over remote desktop or without a graphics card.")))));
    }

    /// <summary>The words stand below the colour, so they are readable in every look.</summary>
    private static StackPanel Swatch(string key, string words)
    {
        var box = new Border { Height = 52, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 6) };
        box.SetResourceReference(Border.BackgroundProperty, key);
        // The second button is as white as the page, and only its line shows where it ends.
        box.SetResourceReference(Border.BorderBrushProperty, key == "button" ? "button-line" : "border");
        return new StackPanel { Children = { box, Words.Body(words), Words.Small(key) }, Margin = new Thickness(0, 0, 16, 0) };
    }

    private static UIElement Row(params (string Key, string Words)[] all)
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 4 };
        foreach (var each in all) row.Children.Add(Swatch(each.Key, each.Words));
        return row;
    }

    private static UIElement Bars(params (int Size, string Words)[] all)
    {
        var lines = new StackPanel();
        foreach (var (size, words) in all)
        {
            var bar = new Border { Width = size, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
            bar.SetResourceReference(Border.BackgroundProperty, "accent");
            var line = new Grid { Margin = new Thickness(0, 0, 0, 8), ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(48) }, new ColumnDefinition { Width = new GridLength(48) }, new ColumnDefinition() } };
            var number = Words.Body(size.ToString());
            var text = Words.Body(words);
            Grid.SetColumn(number, 1);
            Grid.SetColumn(text, 2);
            foreach (var part in (UIElement[])[bar, number, text]) line.Children.Add(part);
            lines.Children.Add(line);
        }
        return lines;
    }

    private static Border Corner(double radius, string words)
    {
        var made = new Border { Child = Words.Body(words), Padding = new Thickness(20, 16, 20, 16), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius) };
        made.SetResourceReference(Border.BackgroundProperty, "surface-soft");
        made.SetResourceReference(Border.BorderBrushProperty, "border-strong");
        return made;
    }
}
