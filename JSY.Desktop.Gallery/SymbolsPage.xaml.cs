using Jsy.Desktop;
using System.Windows;
using System.Windows.Controls;

namespace Gallery;

/// <summary>All symbols with their names.</summary>
public partial class SymbolsPage : UserControl
{
    public SymbolsPage()
    {
        InitializeComponent();
        FilterIcons(this,new RoutedEventArgs());
    }

    private void FilterIcons(object sender,RoutedEventArgs e)
    {
        if (Icons==null) return;
        Icons.Children.Clear();
        foreach (string key in Symbol.Names.Where(k=>k.Contains(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
        {
            var stack=new StackPanel { Width=135, Margin=new Thickness(5,14,5,14) };
            var glyph=new Symbol(key,30);
            glyph.SetResourceReference(Control.ForegroundProperty,"accent");
            stack.Children.Add(glyph);
            stack.Children.Add(new TextBlock { Text=key, FontSize=14, TextAlignment=TextAlignment.Center, Margin=new Thickness(0,8,0,0) });
            Icons.Children.Add(stack);
        }
        Count.Text=Lang.Count("{1} of {0} symbols · Type to filter",Symbol.Names.Count(),Icons.Children.Count);
    }
}
