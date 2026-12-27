using Jsy.Desktop;
using System.Windows.Controls;

namespace Gallery;

/// <summary>The licences of the parts from others.</summary>
public partial class LicencesPage : UserControl
{
    public LicencesPage()
    {
        InitializeComponent();
        Notices.Text=Theme.Notices;
    }
}
