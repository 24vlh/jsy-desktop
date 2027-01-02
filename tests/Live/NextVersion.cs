using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jsy.Desktop;
using Jsy.Desktop.Testing;
using static Jsy.Desktop.Testing.Checks;

/// <summary>What two applications met on 1.0.0-rc.3.</summary>
internal static class NextVersion
{
    private static void Until(Func<bool> done, string message)
    {
        for (int i = 0; i < 100 && !done(); i++)
        {
            System.Threading.Thread.Sleep(20);
            System.Windows.Application.Current.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        Check(done(), message);
    }

    private static void WithWindow(UIElement content, Action<Window> use)
    {
        var window = new Window { Width = 700, Height = 500, Left = 60, Top = 60, Content = content };
        window.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
        window.Show();
        try { window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); window.UpdateLayout(); use(window); }
        finally { window.Close(); }
    }

    /// <summary>The first run has no answer before it, so it must not speak of one. A run after an answer does.</summary>
    public static void FirstRun()
    {
        var header = new ResultHeader();
        WithWindow(header, window =>
        {
            string[] Said() { window.UpdateLayout(); return [.. Parts<TextBlock>(header).Where(text => text.IsVisible).Select(text => text.Text)]; }
            string again = Lang.Say("answer.again");
            header.Show(Answer.Running, "Backing up 2 folders");
            Check(Said().Contains("Backing up 2 folders"), "The work should stand in the sentence.");
            Check(!Said().Contains(again), "A first run must not speak of a last answer.");
            header.Run("Accounts follows");
            Check(Said().Contains("Accounts follows") && Said().Contains("Backing up 2 folders"), "What happens now should stand below the sentence.");
            header.Show(Answer.Yes, "Both are saved");
            header.Run();
            Check(Said().Contains(again) && Said().Contains("Both are saved"), "A check after an answer should keep it and say so.");
            header.Show(Answer.Running, "Backing up 2 folders");
            Check(!Said().Contains(again), "New work with words of its own has no answer before it.");
            header.IsSmall = true;
            Check(Said().Contains("Backing up 2 folders"), "The small form should keep the sentence of its work.");
        });
    }

    /// <summary>An empty name is no sign. A wrong name still draws one, so somebody notices it.</summary>
    public static void NoSign()
    {
        static bool Draws(string name)
        {
            var sign = new Symbol(name, 24) { Foreground = Brushes.Black };
            sign.Measure(new Size(24, 24));
            sign.Arrange(new Rect(0, 0, 24, 24));
            var picture = new RenderTargetBitmap(24, 24, 96, 96, PixelFormats.Pbgra32);
            picture.Render(sign);
            byte[] points = new byte[24 * 24 * 4];
            picture.CopyPixels(points, 24 * 4, 0);
            return points.Any(point => point != 0);
        }
        Check(!Draws(""), "An empty name should draw nothing, as in the ring of an ordinary point of a Timeline.");
        Check(Draws("check") && Draws("no such symbol"), "A name should draw its symbol, and a wrong one the information symbol.");
    }

    /// <summary>With a fixed clock the words for a time are the same on every day.</summary>
    public static void FixedClock()
    {
        try
        {
            Lang.Clock = new DateTime(2026, 12, 24, 10, 0, 0);
            Equal(Lang.Say("time.today", "08:10"), Lang.When(new DateTime(2026, 12, 24, 8, 10, 0)), "The day of the clock is today.");
            Equal(Lang.Say("time.yesterday", "08:10"), Lang.When(new DateTime(2026, 12, 23, 8, 10, 0)), "The day before it is yesterday.");
            Equal(Lang.Say("time.in", Lang.Duration(TimeSpan.FromDays(12))), Lang.FromNow(new DateTime(2027, 1, 5, 10, 0, 0)), "The distance begins at the clock.");
        }
        finally { Lang.Clock = null; }
        Check((DateTime.Now - Lang.Now).Duration() < TimeSpan.FromMinutes(1), "Without a fixed clock it is the clock of the PC.");
    }

    /// <summary>A narrow list beside a panel takes room from the other columns before it breaks a word of a name.</summary>
    public static void WholeWords()
    {
        var pictures = new Pictures(() =>
        {
            var list = new RecordList<string>("Disks", name => name, name => name);
            list.AddColumn("Disk", _ => new RecordTitle("disk"), (cell, name) => (cell.Title, cell.Detail) = (name, "Ubuntu"));
            list.AddText("Linux", _ => "Used by Ubuntu since this morning").Width = 2;
            list.AddText("Free", _ => "120 GB of 250 GB").Width = 2;
            list.SetItems([.. Enumerable.Range(1, 60).Select(i => "Disk " + i), "My containers"]);
            var window = new Window { Content = list };
            window.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
            return window;
        });
        pictures.Add("words", screen => { });
        pictures.Add("end", screen => screen.End());
        Equal(0, pictures.Widths(from: 400, to: 880, step: 80), "No word of a name should break while the row has room.");
    }

    /// <summary>The name of a column under the row stands on the first line of its value.</summary>
    public static void FirstLine()
    {
        var list = new RecordList<string>("Disks", name => name, name => name);
        list.AddText("Disk", name => name);
        list.AddText("Kept until", name => name == "one" ? "Tomorrow" : "Until somebody answers the question that stands in the window of the other program since this morning").StackBelow = 900;
        list.SetItems(["one", "two"]);
        WithWindow(list, window =>
        {
            // At first as the window opened, with every row laid out once, and then with more lines.
            Names(1.5);
            window.Width = 420;
            window.UpdateLayout();
            Names(1.8);
        });

        void Names(double least)
        {
            var names = Parts<TextBlock>(list).Where(text => text.IsVisible && text.Text == "Kept until").ToArray();
            Equal(2, names.Length, "Both rows should name the column.");
            foreach (var (name, value) in names.Zip((string[])["Tomorrow", "Until"]))
            {
                var words = Parts<TextBlock>(list).First(text => text.IsVisible && text.Text.StartsWith(value, StringComparison.Ordinal));
                if (value == "Until") Check(words.ActualHeight > least * name.ActualHeight, "The value should have several lines.");
                double Line(TextBlock text) => text.TranslatePoint(new Point(0, text.ContentStart.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).Bottom), list).Y;
                Check(Math.Abs(Line(name) - Line(words)) < 2.5, $"The name should stand on the first line of \"{value}\": {Line(name):0.0} and {Line(words):0.0}.");
            }
        }
    }

    /// <summary>A reason that appears while the person types comes into view once. The page stays where they scroll it afterwards, and the field never leaves it.</summary>
    public static void ReasonInView()
    {
        var input = new TextBox();
        var field = new Field("Name", input);
        input.TextChanged += (_, _) => field.Error = input.Text.Length > 2 ? "At most two letters, and this has " + input.Text.Length + "." : "";
        var page = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { new Border { Height = 600 }, field, new Border { Height = 600 } } } };
        WithWindow(page, window =>
        {
            void Rest() { window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); window.UpdateLayout(); }
            double End(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight), page).Y;
            window.Activate();
            input.Focus();
            page.ScrollToVerticalOffset(600 + 62 - page.ViewportHeight);
            Rest();
            // WPF itself brings the field into view with the first letter.
            input.Text = "a";
            Rest();
            double before = page.VerticalOffset;
            input.Text = "ab";
            Rest();
            Equal(before, page.VerticalOffset, "Without a reason nothing should move.");
            input.Text = "abc";
            Rest();
            Check(page.VerticalOffset > before, "The page should move for the reason.");
            Check(End(field) <= page.ViewportHeight + 5, $"The reason should be in view: it ends at {End(field):0} of {page.ViewportHeight:0}.");
            page.ScrollToVerticalOffset(before);
            Rest();
            input.Text = "abcd";
            Rest();
            Equal(before, page.VerticalOffset, "The next letter should not move the page again.");
        });
    }

    /// <summary>With large text the title bar of a small window grows with it, and the window is as high as its words.</summary>
    public static void LargeBar()
    {
        double size = Theme.TextSize;
        Theme.Follow(Application.Current.Resources, Appearance.Light);
        try
        {
            foreach (double zoom in (double[])[1, 1.5])
            {
                Theme.TextSize = zoom;
                var answer = new Question("Use the key?", "Another program asks for it.", "Deny", "Allow").Ask();
                Window? asked = null;
                Until(() => (asked = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.GetType().Name == "QuestionWindow" && window.IsLoaded)) is not null, "The question should open, and these windows are there: " + string.Join(", ", Application.Current.Windows.OfType<Window>().Select(window => window.GetType().Name)));
                asked!.UpdateLayout();
                var close = Parts<Button>(asked).FirstOrDefault(button => (button.Tag as string) == "close");
                if (zoom == 1) Check(close is null, "In the usual size Windows draws the bar.");
                else
                {
                    Check(close is not null && Parts<TextBlock>(asked).Any(text => text.IsVisible && text.Text == asked.Title), "With large text the bar should have the name and the button to close.");
                    var button = close!.TransformToAncestor(asked).TransformBounds(new Rect(close.RenderSize));
                    Check(Math.Abs(button.Height - 48) < 1.5 && Math.Abs(button.Right - asked.ActualWidth) < 1.5 && button.Top < 1.5, $"The button should grow and stay in the corner: {button} in {asked.ActualWidth}.");
                    var content = (FrameworkElement)asked.Content;
                    Check(Math.Abs(content.TransformToAncestor(asked).TransformBounds(new Rect(content.RenderSize)).Bottom - asked.ActualHeight) < 2, "Nothing should stay free below the answers.");
                }
                // In its first moment a question takes no answer, and each try begins that moment again.
                System.Threading.Thread.Sleep(800);
                asked.Close();
                Until(() => answer.IsCompleted, "The question should close.");
            }
        }
        finally
        {
            Theme.TextSize = size;
            Theme.Unfollow(Application.Current.Resources);
        }
    }

    /// <summary>The widths of a screen whose row is pressed, while another window lies over it.</summary>
    public static void RowUnderAnother()
    {
        string chosen = "";
        var cover = new Window { Topmost = true, Left = 0, Top = 0, Width = 1500, Height = 900, Title = "Another window" };
        cover.Show();
        try
        {
            var pictures = new Pictures(() =>
            {
                var list = new RecordList<string>("Names", name => name, name => name);
                list.AddText("Name", name => name);
                list.Chosen += name => chosen = name;
                list.SetItems(["one", "two", "three"]);
                var window = new Window { Content = list };
                window.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
                return window;
            });
            pictures.Add("covered", screen => screen.Row(1));
            Equal(0, pictures.Widths(from: 480, to: 640, step: 80), "A covered window should still let its widths be looked at.");
            Equal("two", chosen, "The row should be chosen as by a press.");
        }
        finally { cover.Close(); }
    }
}
