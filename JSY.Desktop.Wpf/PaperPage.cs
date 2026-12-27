using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>What stands on the paper beside the code.</summary>
/// <param name="Title">What it is, for example "SSH Manager, recovery code 2".</param>
public sealed record PaperSheet(string Title)
{
    /// <summary>A small line below the title, for example "Vault Personal, 25 December 2026".</summary>
    public string Detail { get; init; } = "";

    /// <summary>What the code opens and where the paper should be kept, one sentence each.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
}

/// <summary>One printed page. Paper is white and its words are black, whatever look the window has.</summary>
internal static class PaperPage
{
    private const double Edge = 72;

    public static FixedDocument Make(PaperSheet sheet, IEnumerable<string> parts, double width, double height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 300);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 300);
        var all = new StackPanel { Width = width - 2 * Edge };
        all.Children.Add(Line(sheet.Title, 22, 0, FontWeights.SemiBold));
        if (sheet.Detail.Length > 0) all.Children.Add(Line(sheet.Detail, 14, 4, FontWeights.Normal));
        var groups = new GroupRow { Margin = new Thickness(24, 20, 24, 22), Between = 32 };
        foreach (string part in parts)
            groups.Children.Add(new StackPanel
            {
                Children = { Line((groups.Children.Count + 1).ToString(Lang.Culture), 14, 0, FontWeights.Normal), new TextBlock { Text = part, FontFamily = EvenText.Font, FontSize = 28, Foreground = Brushes.Black } }
            });
        all.Children.Add(new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 28, 0, 20), Child = groups });
        foreach (string line in sheet.Lines) all.Children.Add(Line(line, 16, 8, FontWeights.Normal));

        var page = new FixedPage { Width = width, Height = height, Background = Brushes.White };
        FixedPage.SetLeft(all, Edge);
        FixedPage.SetTop(all, Edge);
        page.Children.Add(all);
        var place = new PageContent();
        ((IAddChild)place).AddChild(page);
        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = new Size(width, height);
        document.Pages.Add(place);
        page.Measure(new Size(width, height));
        page.Arrange(new Rect(0, 0, width, height));
        page.UpdateLayout();
        return document;
    }

    private static TextBlock Line(string text, double size, double above, FontWeight weight) => new()
    {
        Text = text, FontFamily = Words.Font, FontSize = size, FontWeight = weight,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, above, 0, 0), Foreground = Brushes.Black
    };
}
