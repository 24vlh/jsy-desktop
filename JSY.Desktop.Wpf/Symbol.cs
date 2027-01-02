using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>A JSY symbol rendered in the inherited foreground, on a 24 unit grid.</summary>
public sealed class Symbol : Control
{
    public static IEnumerable<string> Names => field ??= Array.AsReadOnly(SymbolShape.All.Keys.Order(StringComparer.Ordinal).ToArray());

    /// <summary>An unknown name draws the information symbol, an empty one nothing. Use this to catch a wrong name in a test.</summary>
    public static bool Exists(string name) => SymbolShape.All.ContainsKey(name);

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(Symbol),
        new FrameworkPropertyMetadata("information", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    private static readonly DependencyProperty ShadeProperty = DependencyProperty.Register(
        "Shade", typeof(double), typeof(Symbol), new FrameworkPropertyMetadata(.16, FrameworkPropertyMetadataOptions.AffectsRender));

    static Symbol()
    {
        // As a default and not as a value of its own, which would win over the size that a template gives.
        WidthProperty.OverrideMetadata(typeof(Symbol), new FrameworkPropertyMetadata(20d));
        HeightProperty.OverrideMetadata(typeof(Symbol), new FrameworkPropertyMetadata(20d));
    }

    public Symbol()
    {
        Focusable=false;
        IsHitTestVisible=false;
        SetResourceReference(ShadeProperty, "symbol-shade");
    }
    public Symbol(string glyph,double size=20) : this() { Glyph=glyph; Width=Height=size; }

    protected override void OnRender(DrawingContext dc)
    {
        // An empty name asks for no sign. Only a wrong one draws the information symbol.
        if (string.IsNullOrEmpty(Glyph)) return;
        if (!SymbolShape.All.TryGetValue(Glyph,out var shape)) shape=SymbolShape.All["information"];
        double scale=Math.Min(ActualWidth, ActualHeight)/24;
        dc.PushTransform(new ScaleTransform(scale,scale));
        // A large symbol keeps the thin line of a small one.
        var pen=new Pen(Foreground,1.5/Math.Max(scale,.8))
        {
            StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round
        };
        dc.PushOpacity((double)GetValue(ShadeProperty));
        dc.DrawGeometry(Foreground,null,shape.Shade);
        dc.Pop();
        dc.DrawGeometry(shape.Solid ? Foreground : null,shape.Solid ? null : pen,shape.Outline);
        dc.Pop();
    }
}

/// <summary>The lines of a symbol. They are read apart from the control, because <see cref="AppStart"/> reads them ahead in another thread, where nothing of WPF may begin.</summary>
internal sealed record SymbolShape(string Stroke, string Fill, bool Solid)
{
    public static readonly Dictionary<string, SymbolShape> All = Load();
    private Geometry? outline, shade;

    public Geometry Outline => outline ??= Parse(Stroke);
    public Geometry Shade => shade ??= Parse(Fill);

    private static Geometry Parse(string data)
    {
        if (data.Length == 0) return Geometry.Empty;
        var lines = Geometry.Parse(data);
        lines.Freeze();
        return lines;
    }

    /// <summary>Without the serializer, which would add its own start time to every application.</summary>
    private static Dictionary<string, SymbolShape> Load()
    {
        using var text = typeof(SymbolShape).Assembly.GetManifestResourceStream("Symbols.json")!;
        using var file = JsonDocument.Parse(text);
        return file.RootElement.EnumerateObject().ToDictionary(shape => shape.Name, shape => new SymbolShape(
            shape.Value.GetProperty("Stroke").GetString()!, shape.Value.GetProperty("Fill").GetString()!, shape.Value.GetProperty("Solid").GetBoolean()));
    }
}
