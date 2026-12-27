using Jsy.Desktop;
using System.Windows;
using System.Windows.Controls;

namespace Gallery;

/// <summary>What a person reads after an action.</summary>
public partial class FeedbackPage : UserControl
{
    public FeedbackPage()
    {
        InitializeComponent();
        Busy.IsIndeterminate=SystemParameters.ClientAreaAnimation;
    }

    private void TryAgain(object sender,RoutedEventArgs e)
    {
        Answer.Outcome=Outcome.Verified;
        Answer.Title=Lang.Say("Backup saved");
        Answer.Message=Lang.Say("All 42 files match the source.");
        Answer.Action=null;
    }

    private void NoticeDismissed(object? sender,EventArgs e)=>ShowAnswer.Visibility=Visibility.Visible;

    private void ShowNotice(object sender,RoutedEventArgs e)
    {
        var again=new Button {Content=Lang.Say("Try again")};
        again.Click+=TryAgain;
        Answer.Outcome=Outcome.Failure;
        Answer.Title=Lang.Say("Backup not saved");
        Answer.Message=Lang.Say("The destination is full. Free some space, then try again.");
        Answer.Action=again;
        Answer.Visibility=Visibility.Visible;
        // Move on before the pressed button goes away.
        UpdateLayout();
        again.Focus();
        ShowAnswer.Visibility=Visibility.Collapsed;
    }
}
