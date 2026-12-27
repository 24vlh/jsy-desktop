using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>Content that shows on request, for example a log. The words say what a press does: show it or hide it.</summary>
public sealed class Disclosure : Expander
{
    private string show, hide;

    /// <param name="show">For example "Show the log".</param>
    /// <param name="hide">For example "Hide the log".</param>
    public Disclosure(string show, string hide, UIElement content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(show);
        ArgumentException.ThrowIfNullOrWhiteSpace(hide);
        (this.show, this.hide) = (show, hide);
        SetResourceReference(StyleProperty, typeof(Expander));
        Content = new Slot(0, 8, 0, 0) { Child = content ?? throw new ArgumentNullException(nameof(content)) };
        Say();
    }

    public string ShowText { get => show; set { show = value; Say(); } }
    public string HideText { get => hide; set { hide = value; Say(); } }

    protected override void OnExpanded()
    {
        base.OnExpanded();
        Say();
    }

    protected override void OnCollapsed()
    {
        base.OnCollapsed();
        Say();
    }

    private void Say() => Header = IsExpanded ? hide : show;
}
