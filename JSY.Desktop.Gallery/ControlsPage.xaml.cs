using Jsy.Desktop;
using System.Windows;
using System.Windows.Controls;

namespace Gallery;

/// <summary>Every control in its states.</summary>
public partial class ControlsPage : UserControl
{
    public ControlsPage()
    {
        InitializeComponent();
        var destination = new TextBox { Text = Lang.Say(@"D:\Reports") };
        var simulateCancel = new CheckBox { Content = Lang.Say("Cancel the next choice") };
        var change = new TextBlock { Text = Lang.Say("Type a folder or choose one with Browse (F4)."), TextWrapping = TextWrapping.Wrap };
        destination.TextChanged += (_, _) => change.Text = Lang.Say("Destination changed. Check it again before saving.");
        ConsentSample.Children.Add(new PathField(Lang.Say("Report folder"), destination, current =>
        {
            if (simulateCancel.IsChecked == true)
            {
                simulateCancel.IsChecked = false;
                change.Text = Lang.Say("Selection cancelled. The previous text is unchanged.");
                return null;
            }
            return Lang.Say(current == Lang.Say(@"D:\Reports") ? @"E:\Archive" : @"D:\Reports");
        }));
        ConsentSample.Children.Add(simulateCancel);
        ConsentSample.Children.Add(change);
        ConsentSample.Children.Add(new StateLabel(Lang.Say("Read-only copy"), State.Inactive, "lock"));
        var permission=new CheckBox {Content=Lang.Say("Include file names in the report")};
        var preview=new Button {Content=Lang.Say("Review file list"),IsEnabled=false};
        var outcome=new TextBlock {TextWrapping=TextWrapping.Wrap};
        var counts=new Button {Content=Lang.Say("Review counts only")};
        counts.Click+=(_,_)=>{permission.IsChecked=false;outcome.Text=Lang.Say("3 files · names omitted");};
        preview.Click+=(_,_)=>{if(permission.IsChecked==true)outcome.Text=Lang.Say("Plan.txt · Sketch.png · Notes.txt");};
        permission.Checked+=(_,_)=>{preview.IsEnabled=true;outcome.Text="";};
        permission.Unchecked+=(_,_)=>{preview.IsEnabled=false;outcome.Text="";};
        ConsentSample.Children.Add(new ConsentPanel(permission,Lang.Say("The file list stays hidden. You can still review the count."),
            Lang.Say("Review the names before including them. This is a local example."),counts));
        ConsentSample.Children.Add(preview);
        ConsentSample.Children.Add(outcome);
        AddLines();
        AddFields();
        var sample = new ContentControl { Focusable=false, HorizontalContentAlignment=HorizontalAlignment.Stretch };
        var files = new LineButton("compare", Lang.Say("Compare files"), Lang.Say("See what is different and what is missing."));
        var edit = new LineButton("edit", Lang.Say("Review changes"), Lang.Say("Compare the proposed schedule with its saved values."));
        void Compare(bool changes)
        {
            var values = new ValueComparison(Lang.Say(changes ? "Before" : "First copy"), Lang.Say(changes ? "After saving" : "Second copy"));
            if (changes)
            {
                values.Add(Lang.Say("Frequency"), Lang.Say("Monthly"), Lang.Say("Weekly"), Lang.Say("Changed"));
                values.Add(Lang.Say("Reminder"), Lang.Say("None"), Lang.Say("Friday"), Lang.Say("Added"), State.Active);
                values.Add(Lang.Say("Exclusion"), Lang.Say("Drafts"), Lang.Say("None"), Lang.Say("Removed"), State.Caution);
            }
            else
            {
                const string digest = "28ee08b3b07bafe84d96d159984f20cca429e7815c90d52d45467e802ff5362f";
                values.Add(Lang.Say("Digest of the file"), digest, digest, Lang.Say("Match"), State.Active);
                values.Add(Lang.Say("File name"), Lang.Say("Project.zip"), Lang.Say("Archive.zip"), Lang.Say("No match"), State.Error);
                values.Add(Lang.Say("Owner"), Lang.Say("Studio"), Lang.Say("Unavailable"), Lang.Say("Unknown"), State.Inactive);
            }
            sample.Content = values;
        }
        files.Click += (_, _) => Compare(false);
        edit.Click += (_, _) => Compare(true);
        ComparisonSample.Children.Add(files);
        ComparisonSample.Children.Add(edit);
        ComparisonSample.Children.Add(sample);
        Compare(false);
        Drive.ItemsSource=new[] {new SampleDrive(Lang.Say("Studio SSD"),"D:"),new SampleDrive(Lang.Say("Archive"),"E:")};
        Long.Text=string.Join('\n',Enumerable.Range(1,14).Select(n=>Lang.Say("Line {0:00} of a sample log that is wider than the window, so both scroll bars have something to do. The text itself has no meaning and only fills the space. It goes on a little longer, because a wide window would otherwise show all of it.", n)));
    }

    private sealed record SampleDrive(string Name,string Letter);

    private async void BeBusy(object sender,RoutedEventArgs e)
    {
        var button=(BusyButton)sender;
        button.IsBusy=true;
        await Task.Delay(2500);
        button.IsBusy=false;
        ActionResult.Outcome=Outcome.Verified;
        ActionResult.Message=Lang.Say("Finished once, however often you pressed.");
    }

    private void OpenMenu(object sender,RoutedEventArgs e)
    {
        var button=(Button)sender;
        button.ContextMenu.PlacementTarget=button;
        button.ContextMenu.IsOpen=true;
    }

    private void AddLines()
    {
        var result = Words.Body(Lang.Say("Choose a sample action."), muted: true);
        var mount = new LineButton("physicalDrive", Lang.Say("Mount Tools"), Lang.Say("A Windows drive. The file manager opens after it."));
        mount.Click += (_, _) => result.Text = Lang.Say("Mount requested once for Tools. No real disk is attached.");
        var verify = new LineButton("backup", Lang.Say("Verify the project backup"), Lang.Say("The source is not available."), Lang.Say("Last week")) { IsEnabled = false };
        var locate = new LineButton("search", Lang.Say("Locate the project backup"));
        locate.Click += (_, _) => result.Text = Lang.Say("Locate selected. No verification was requested.");
        foreach (var part in (UIElement[])[mount, verify, locate, result]) ConsentSample.Children.Add(part);
    }

    private void AddFields()
    {
        var name = new TextBox { Text = "CentOS-Lab" };
        var distribution = new Field(Lang.Say("_Distribution name"), name, Lang.Say("Letters, numbers and hyphens. Right-click or press Shift+F10 for the menu of the field."));
        name.TextChanged += (_, _) => distribution.Error = name.Text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-')
            ? name.Text.Length > 0 ? "" : Lang.Say("Enter a name.") : Lang.Say("Leave out spaces and signs other than a hyphen.");
        var port = new Field(Lang.Say("_Port"), new TextBox { Text = "70000" }, Lang.Say("From 1 to 65535.")) { Error = Lang.Say("Enter a number from 1 to 65535.") };
        FieldSample.Children.Add(new FieldPair(distribution, port));
        FieldSample.Children.Add(new SearchField(Lang.Say("Search disks")) { Width = 320, HorizontalAlignment = HorizontalAlignment.Left });
        MenuButton menu = new(Lang.Say("Add something"), () =>
        [
            MenuButton.Heading(Lang.Say("On this computer"), Lang.Say("2 GB are free.")),
            MenuButton.Item("openFolder", Lang.Say("A folder"), () => Say(Lang.Say("A folder"))),
            MenuButton.Item("diskImage", Lang.Say("A disk image"), () => Say(Lang.Say("A disk image"))),
            MenuButton.Heading(Lang.Say("Somewhere else")),
            MenuButton.Item("server", Lang.Say("A server"), () => Say(Lang.Say("A server")), Lang.Say("There is no connection in this example."))
        ]) { Content = Lang.Say("Add") };
        void Say(string what) => (ActionResult.Outcome, ActionResult.Message) = (Outcome.Information, Lang.Say("{0} · Example only. No changes were made.", what));
        FieldSample.Children.Add(menu);
        Command Act(string words, string glyph = "") => new(words, () => Say(words), glyph);
        // One press does the usual thing, and the other ways are behind the arrow. A pair does either with one press.
        FieldSample.Children.Add(new Cluster(
            new SplitButton(Act(Lang.Say("Save")), [Act(Lang.Say("Save a copy…"), "copy"), Act(Lang.Say("Save as a ZIP file…"), "archive"), null, Act(Lang.Say("Send it…"), "send")]),
            SplitButton.Pair(Act(Lang.Say("Open")), Act(Lang.Say("Open the folder"), "openFolder"))));
        // On a page of its own the first of the two is the main one. This page has its main button already.
        EmptySample.Content = new EmptyPage("physicalDrive", Lang.Say("No disks yet"), Lang.Say("Attach a disk to use its files in Linux."), new Button { Content = Lang.Say("Attach a disk…") }, new Button { Content = Lang.Say("Read how it works") });
    }

    private void ShowAction(object sender,RoutedEventArgs e)
    {
        // A button that works says itself how it ended.
        if (e.OriginalSource is not Button button || button is BusyButton) return;
        string? words=button.Content as string;
        ActionResult.Outcome=words==Lang.Say("Remove") ? Outcome.Warning : words==Lang.Say("Cancel") ? Outcome.Cancelled : Outcome.Information;
        ActionResult.Message=Lang.Say("{0} · Example only. No changes were made.",button.Content);
    }
}
