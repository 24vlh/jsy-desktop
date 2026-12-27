using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Jsy.Desktop;
using Microsoft.Win32;

/// <summary>A code on paper, files without a path, the menu "Open with", work in a guide and pictures on cards.</summary>
internal static partial class LiveChecks
{
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int left, int top, int how);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    /// <summary>How many different colours another program sees at the place of this part. A window that is kept out of pictures has one.</summary>
    private static int ColoursInAPicture(FrameworkElement part)
    {
        var corner = part.PointToScreen(new Point());
        int width = (int)part.ActualWidth, height = (int)part.ActualHeight;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height), before = SelectObject(memory, bitmap);
        BitBlt(memory, 0, 0, width, height, screen, (int)corner.X, (int)corner.Y, 0x00CC0020 | 0x40000000);
        SelectObject(memory, before);
        var picture = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
        DeleteObject(bitmap);
        DeleteDC(memory);
        ReleaseDC(0, screen);
        int[] pixels = new int[width * height];
        picture.CopyPixels(pixels, width * 4, 0);
        return pixels.Distinct().Count();
    }

    private static void PaperCodes()
    {
        const string words = "7k3a m9xb 2dwc hp5d r8te c4nf v6jg q1zh";
        int asked = 0, used = 0;
        var paper = new PaperCode(new PaperSheet("Recovery code") { Detail = "Vault Example", Lines = ["It opens the vault."] }, () => { asked++; return new Secret(words); }) { ShowFor = TimeSpan.FromSeconds(2) };
        paper.Used += () => used++;
        var host = new StackPanel { Children = { paper } };
        using var window = new Fixture(host);
        bool Holds(DependencyObject part, string text) => Parts<TextBlock>(part).Any(block => block.Text.Contains(text));
        Check(asked == 0 && !paper.IsShown && !Holds(paper, "7k3a") && window.Find("Group 1: Hidden") is not null, "The code is there before anybody asked for it.");
        window.Until(() => ColoursInAPicture(paper) > 3, "A covered code should be in a screen picture.");

        window.Invoke("Show the code");
        window.Render();
        Check(paper.IsShown && asked == 1 && used == 1 && Holds(paper, "7k3a") && Holds(paper, "q1zh") && window.Find("Group 1: 7 k 3 a") is not null, "The code does not show in its groups.");
        window.Wait(TimeSpan.FromMilliseconds(150));
        Equal(1, ColoursInAPicture(paper), "The code can be seen in a screen picture.");
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsy-paper.png");
        Jsy.Desktop.Testing.Pictures.Save(window.Window, file);
        using (var stream = File.OpenRead(file)) Check(Colours(BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)) > 10, "The test package can't draw the window with the invented code.");
        File.Delete(file);
        window.Wait(TimeSpan.FromMilliseconds(100));
        Equal(1, ColoursInAPicture(paper), "After its own picture the window is open to other programs.");

        window.Until(() => !paper.IsShown, "The code should cover itself again.");
        Check(!Holds(paper, "7k3a"), "The code is still in the window.");
        window.Until(() => ColoursInAPicture(paper) > 3, "The window should be in screen pictures again.");
        window.Invoke("Show the code");
        host.Visibility = Visibility.Collapsed;
        window.Render();
        host.Visibility = Visibility.Visible;
        window.Render();
        Check(!paper.IsShown, "The code should cover itself when it goes out of sight.");

        Clipboard.Clear();
        window.Invoke("Copy");
        window.Render();
        Check(Clipboard.GetText() == words && Clipboard.GetDataObject()!.GetDataPresent("CanIncludeInClipboardHistory") && !paper.IsShown, "A copy should work without showing the code and stay out of the history.");
        Clipboard.Clear();

        var page = paper.Paper(794, 1123).Pages[0].GetPageRoot(false);
        Check(Holds(page, "7k3a") && Holds(page, "Recovery code") && Holds(page, "It opens the vault.") && Parts<TextBlock>(page).All(text => text.Foreground == Brushes.Black), "The paper should have the title, every group and the lines, in black.");
        Equal("1 2 3 4 5 6 7 8", string.Join(' ', Parts<TextBlock>(page).Select(text => text.Text).Where(text => text.Length == 1)), "The groups on the paper have other numbers.");
        // A printer gets the page through the same writer, with its fonts in it.
        string printed = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsy-paper.xps");
        File.Delete(printed);
        using (var target = new System.Windows.Xps.Packaging.XpsDocument(printed, FileAccess.ReadWrite))
            System.Windows.Xps.Packaging.XpsDocument.CreateXpsDocumentWriter(target).Write(paper.Paper(794, 1123));
        using (var result = new System.Windows.Xps.Packaging.XpsDocument(printed, FileAccess.Read))
        {
            var root = result.GetFixedDocumentSequence().DocumentPaginator.GetPage(0).Visual;
            string all = string.Join(' ', Parts<Glyphs>(root).Select(glyphs => glyphs.UnicodeString));
            Check(all.Contains("7k3a") && all.Contains("q1zh") && all.Contains("Recovery code"), $"The printer gets another page: {all}");
        }
        File.Delete(printed);
    }

    private static int Colours(BitmapSource picture)
    {
        var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        int[] pixels = new int[plain.PixelWidth * plain.PixelHeight];
        plain.CopyPixels(pixels, plain.PixelWidth * 4, 0);
        return pixels.Distinct().Count();
    }

    private static void PaperCodeEntry()
    {
        // A group is good when it ends with "a".
        var code = new PaperCodeField("_Recovery code", 4) { IsGroupGood = (_, group) => group[3] == 'a' };
        var form = new Form(code);
        string? taken = null;
        var submit = form.Submit("Open", () =>
        {
            using var given = code.Take();
            taken = given.ToText();
        });
        using var window = new Fixture(new StackPanel { Children = { form, submit.Button(Jsy.Desktop.Look.Main) } });
        TextBox[] boxes = [.. Parts<TextBox>(code)];
        Equal(4, boxes.Length, "There should be a box for each group.");
        void Type(string text)
        {
            foreach (char sign in text) TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, Keyboard.FocusedElement, sign.ToString()));
            window.Render();
        }
        boxes[0].Focus();
        Type("7K3A");
        Check(boxes[0].Text == "7k3a" && boxes[1].IsKeyboardFocused, "A complete group should lead to the next one, and capitals should not matter.");
        Check(boxes[0].Foreground == Brushes.Transparent, "A right group should be covered once the person is in the next one.");
        Type("oLia");
        Equal("011a", boxes[1].Text, "Signs that look alike should be read as the ones in the code.");
        window.Heard();
        Type("222x");
        Check(boxes[2].IsKeyboardFocused && Theme.GetIsInvalid(boxes[2]) && !Theme.GetIsInvalid(boxes[1]) && code.Error.Contains('3') && boxes[2].Foreground != Brushes.Transparent, $"The wrong group should be marked, stay readable and keep the keyboard. It says \"{code.Error}\".");
        Check(window.Heard().Any(words => words.Contains('3')), "Nobody says which group is wrong.");
        window.Press(Key.Back);
        Type("a");
        Check(code.Error.Length == 0 && boxes[3].IsKeyboardFocused, $"The corrected group should lead on. It says \"{code.Error}\".");
        window.Press(Key.Back);
        Check(boxes[2].IsKeyboardFocused && boxes[2].Text == "222", "Backspace in an empty group should go back into the one before.");
        Type("a");
        window.Invoke("Open");
        window.Render();
        Check(taken is null && code.Error.Contains('4') && boxes[3].IsKeyboardFocused, $"A missing group should be named. It says \"{code.Error}\".");

        Clipboard.SetText("1aaa-2aaa 3aaa\r\n4aaa");
        boxes[2].Focus();
        window.Press(Key.V, with: ModifierKeys.Control);
        window.Render();
        Check(string.Join('|', boxes.Select(box => box.Text)) == "1aaa|2aaa|3aaa|4aaa" && code.IsComplete && code.Good.Length > 0, $"A whole code from the clipboard should fill every group. There is {string.Join('|', boxes.Select(box => box.Text))}, and it says \"{code.Good}{code.Error}\".");
        Clipboard.Clear();
        window.Invoke("Open");
        window.Render();
        Check(taken == "1aaa2aaa3aaa4aaa" && code.IsEmpty && boxes.All(box => box.Text.Length == 0), $"The code should be handed over once, not \"{taken}\".");
        InEveryTheme(window, mode => Check(boxes[0].ActualHeight >= 34, $"The boxes are too small in {mode}."));
    }

    private static void FilesWithoutPath()
    {
        byte[] letter = [.. Enumerable.Range(0, 70_000).Select(i => (byte)(i * 7))], note = "abc"u8.ToArray();
        var area = new DropArea("Drop documents here") { Height = 120 };
        var source = new Border { Height = 30, Background = Brushes.Transparent };
        var attached = new PathField("_Attachments", PathMode.Files, "test.attached") { TakesContent = true };
        var usual = new PathField("_File", PathMode.File, "test.usual");
        using var window = new Fixture(new StackPanel { Children = { source, area, attached, usual } });

        // Without an event for them such files are not welcome.
        var paths = new List<string>();
        area.Dropped += files => paths.AddRange(files);
        window.DragContent(source, area, area, ("letter.pdf", letter));
        Equal(0, paths.Count, "A file without a path came as a path.");
        var taken = new List<TakenFile>();
        IReadOnlyList<string> asked = [];
        area.Accepts = files => { asked = files; return true; };
        area.Taken += taken.AddRange;
        window.DragContent(source, area, area, (@"..\..\Windows\letter.pdf", letter), ("note.txt", note));
        Equal("letter.pdf|note.txt", string.Join('|', taken.Select(file => file.Name)), "The names should arrive without a way to another folder.");
        Equal("letter.pdf|note.txt", string.Join('|', asked), "The area asks for other names.");
        Check(taken.All(file => file.IsInMemory && file.Path.Length == 0 && file.Problem.Length == 0), "Such a file has no path.");
        byte[] Read(TakenFile file)
        {
            using var stream = file.Open();
            using var all = new MemoryStream();
            stream.CopyTo(all);
            return all.ToArray();
        }
        Check(Read(taken[0]).SequenceEqual(letter) && Read(taken[1]).SequenceEqual(note), "The content is another one.");
        Equal(0, paths.Count, "Files without a path came as paths too.");
        taken.Clear();
        window.Drag(source, area, area, @"C:\Windows\win.ini");
        Check(paths.SequenceEqual([@"C:\Windows\win.ini"]) && taken is [{ IsInMemory: false, Name: "win.ini", Size: > 0 }], "A file of a folder should arrive in both events.");

        window.DragContent(source, attached.Editor, attached.Editor, ("letter.pdf", letter), ("note.txt", note));
        window.Until(() => attached.IsGood, "The field does not take files without a path.");
        Check(attached.Values.Count == 0 && attached.Contents.Count == 2 && attached.Editor.Text.Contains("letter.pdf") && attached.Good.Length > 0, $"The field should name both files and say where they are. It says \"{attached.Good}\".");
        attached.Editor.Text = @"C:\Windows\win.ini";
        window.Until(() => attached.IsGood, "A typed path should be good again.");
        Check(attached.Contents is [{ IsInMemory: false }], "What was typed should take the place of the dropped files.");
        window.DragContent(source, usual.Editor, usual.Editor, ("letter.pdf", letter));
        Equal("", usual.Editor.Text, "A field that needs a path took a file without one.");
    }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(int action, int x, int y, int data, nint extra);
    [DllImport("user32.dll")] private static extern bool MoveWindow(nint window, int x, int y, int width, int height, bool draw);

    /// <summary>Explorer hands a file out of a ZIP folder over in the same way as a mail program its attachment: a name and the content.</summary>
    private static void OutOfAZip()
    {
        var folder = Directory.CreateTempSubdirectory("jsy-zip");
        string zip = System.IO.Path.Combine(folder.FullName, "attachments.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("letter.txt").Open())) writer.Write("from a zip folder");
        var area = new DropArea("Drop documents here");
        var taken = new List<TakenFile>();
        area.Taken += taken.AddRange;
        using var window = new Fixture(area, 600, 500);
        (window.Window.Left, window.Window.Top, window.Window.Topmost) = (1100, 60, true);
        window.Render();
        System.Diagnostics.Process.Start("explorer.exe", $"\"{zip}\"")?.Dispose();
        nint explorer = 0;
        try
        {
            var to = area.PointToScreen(new Point(area.ActualWidth / 2, area.ActualHeight / 2));
            string wrong = window.Client(() =>
            {
                AutomationElement? found = null, item = null;
                for (int tries = 0; tries < 60 && item is null; tries++)
                {
                    Thread.Sleep(500);
                    found ??= AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, "CabinetWClass")).Cast<AutomationElement>().FirstOrDefault(each => each.Current.Name.Contains("attachments"));
                    if (found is null) continue;
                    if (explorer == 0) MoveWindow(explorer = found.Current.NativeWindowHandle, 20, 40, 1000, 700, true);
                    item = found.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().FirstOrDefault(each => each.Current.Name.StartsWith("letter"));
                }
                if (item is null) return found is null ? "Explorer did not open the ZIP folder." : "Explorer does not show the file.";
                SetForegroundWindow(explorer);
                Thread.Sleep(600);
                var place = item.Current.BoundingRectangle;
                int x = (int)place.Left + 40, y = (int)(place.Top + place.Height / 2);
                SetCursorPos(x, y);
                Thread.Sleep(150);
                mouse_event(2, 0, 0, 0, 0);
                for (int step = 1; step <= 30; step++)
                {
                    Thread.Sleep(40);
                    SetCursorPos((int)(x + (to.X - x) * step / 30), (int)(y + (to.Y - y) * step / 30));
                    mouse_event(1, step % 2 == 0 ? 1 : -1, 0, 0, 0);
                }
                Thread.Sleep(300);
                mouse_event(4, 0, 0, 0, 0);
                return "";
            });
            Equal("", wrong, "The way out of the ZIP folder ended early.");
            window.Until(() => taken.Count > 0, "A file out of a ZIP folder did not arrive.");
            using var reader = new StreamReader(taken[0].Open());
            Check(taken is [{ Name: "letter.txt", IsInMemory: true, Problem: "" }] && reader.ReadToEnd() == "from a zip folder", $"The file is another one: {taken[0].Name}, {taken[0].Problem}");
        }
        finally
        {
            if (explorer != 0) PostMessage(explorer, 0x10, 0, 0);
            window.Wait(TimeSpan.FromMilliseconds(300));
            try { folder.Delete(true); } catch (IOException) { }
        }
    }

    /// <summary>The window of Windows for a new file, with several kinds of file in it.</summary>
    private static void SaveInOneOfSeveralKinds()
    {
        // Windows does not know "jsyt". Endings that it does not know are the hard ones: it puts another one behind them.
        FileKind text = new("Text", "txt"), own = new("Own", "jsyt"), pdf = new("Document", "pdf");
        FileKind[] kinds = [text, own, pdf];
        var folder = Directory.CreateTempSubdirectory("jsy-save");
        using var window = new Fixture(new StackPanel());
        int mine = Environment.ProcessId;
        // The window of Windows only takes what comes from the keyboard. A text that a program puts into the field does not count when endings are hidden.
        void Type(AutomationElement field, string words)
        {
            void Strike(int key, bool up = false) => keybd_event((byte)key, 0, up ? 2 : 0, 0);
            field.SetFocus();
            Thread.Sleep(150);
            Strike(0x11); Strike(0x41); Strike(0x41, true); Strike(0x11, true);
            foreach (char letter in words)
            {
                int key = VkKeyScan(letter);
                if ((key & 0x100) != 0) Strike(0x10);
                Strike(key & 0xff);
                Strike(key & 0xff, true);
                if ((key & 0x100) != 0) Strike(0x10, true);
                Thread.Sleep(20);
            }
            Thread.Sleep(200);
        }
        (NewFile? File, string Before, string After) Save(string name, string? type, string? typed)
        {
            string before = "", after = "";
            var person = Task.Run(() =>
            {
                AutomationElement? dialog = null, field = null;
                try
                {
                    for (int tries = 0; tries < 60 && field is null; tries++)
                    {
                        Thread.Sleep(200);
                        dialog = AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, mine)).Cast<AutomationElement>()
                            .SelectMany(each => each.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, "#32770")).Cast<AutomationElement>().Prepend(each)).FirstOrDefault(each => each.Current.ClassName == "#32770");
                        field = dialog?.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1001"), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
                    }
                    if (dialog is null || field is null) return dialog is null ? "The window did not open." : "The window has no field for the name.";
                    Thread.Sleep(700);
                    string Name() => ((ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
                    before = Name();
                    if (type is not null)
                    {
                        var list = dialog.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "FileTypeControlHost"));
                        ((ExpandCollapsePattern)list.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
                        Thread.Sleep(400);
                        var item = list.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().First(each => each.Current.Name.StartsWith(type));
                        ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                        Thread.Sleep(200);
                        ((ExpandCollapsePattern)list.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
                        Thread.Sleep(500);
                        after = Name();
                    }
                    if (typed is not null) Type(field, typed);
                    Thread.Sleep(200);
                    ((InvokePattern)dialog.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1"), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    return "";
                }
                catch (Exception problem)
                {
                    if (dialog is not null) PostMessage(dialog.Current.NativeWindowHandle, 0x10, 0, 0);
                    return problem.Message;
                }
            });
            var file = FileChoice.SaveFile("test.kinds", name, kinds, "Save the report", folder.FullName);
            Equal("", person.Result, "The window of Windows could not be used.");
            return (file, before, after);
        }
        string Said((NewFile? File, string Before, string After) save) => $"The file is {save.File?.Path} as {save.File?.Kind.Words}. The name was \"{save.Before}\", then \"{save.After}\".";
        void Is((NewFile? File, string Before, string After) save, FileKind kind, string file, string what) =>
            Check(save.File is { } made && made.Kind == kind && System.IO.Path.GetFileName(made.Path) == file, $"{what} {Said(save)}");
        // Windows shows the endings of names or hides them, as the person set it in Explorer.
        uint[] state = new uint[16];
        const uint endings = 2;
        SHGetSetSettings(state, endings, false);
        uint usual = state[0];
        try
        {
            foreach (bool shows in (bool[])[true, false])
            {
                state[0] = shows ? usual | endings : usual & ~endings;
                SHGetSetSettings(state, endings, true);
                var other = Save("Report.txt", "Own", null);
                Is(other, own, "Report.jsyt", "Another kind should change the ending.");
                if (shows) Check(other.Before == "Report.txt" && other.After == "Report.jsyt", $"The name should show its new ending. {Said(other)}");
                Is(Save("Report.txt", null, null), own, "Report.jsyt", "The window should begin with the kind of the last time.");
                Is(Save("Report.txt", null, "Other.pdf"), pdf, "Other.pdf", "A typed ending should choose its kind.");
                Is(Save("Report 2026.12.24", null, null), pdf, "Report 2026.12.24.pdf", "A date in a name is no ending.");
                Is(Save("", null, "Third.jsyt"), own, "Third.jsyt", "An ending that Windows does not know should choose its kind too.");
                Is(Save("", null, "Last.txt"), text, "Last.txt", "A typed ending should choose its kind.");
            }
        }
        finally
        {
            state[0] = usual;
            SHGetSetSettings(state, endings, true);
            folder.Delete(true);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScan(char letter);
    [DllImport("shell32.dll")] private static extern void SHGetSetSettings([In, Out] uint[] state, uint mask, [MarshalAs(UnmanagedType.Bool)] bool set);

    private static void OpenWithMenu()
    {
        const string classes = @"Software\Classes", mine = "JSY.JSYtest", usual = @"Software\Classes\.jsytest", explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.jsytest";
        string? Read(string key, string name = "")
        {
            using var open = Registry.CurrentUser.OpenSubKey(key);
            return open?.GetValue(name)?.ToString();
        }
        bool Is(string key)
        {
            using var open = Registry.CurrentUser.OpenSubKey(key);
            return open is not null;
        }
        try
        {
            var entry = new OpenWith("JSY test", ".JSYtest", "jsytest2");
            Equal(OpenWithState.Off, entry.State, "Nothing was turned on yet.");
            // Something of another program stands at the second kind of file.
            using (var other = Registry.CurrentUser.CreateSubKey($@"{classes}\.jsytest2\OpenWithProgids")) other.SetValue("Other.Program", "");
            entry.TurnOn();
            Equal(OpenWithState.On, entry.State, "The application is not in the menu.");
            Equal($"\"{Environment.ProcessPath}\" \"%1\"", Read($@"{classes}\{mine}\shell\open\command"), "The entry starts something else.");
            Check(Read(usual) is null, "It must not become the usual program.");
            // Windows makes a copy for its own menu.
            using (var copy = Registry.CurrentUser.CreateSubKey($@"{explorer}\OpenWithProgids")) copy.SetValue(mine, Array.Empty<byte>(), RegistryValueKind.None);

            var moved = new OpenWith("JSY test", "jsytest", "jsytest2") { Program = @"C:\Windows\System32\notepad.exe" };
            Equal(OpenWithState.Elsewhere, moved.State, "After a move the entry leads elsewhere.");
            var line = SettingsPage.OpenWith(moved);
            using (var window = new Fixture(new StackPanel { Children = { line } }))
            {
                var box = (CheckBox)line.Control;
                Check(box.IsChecked == false && line.Detail.Contains(Environment.ProcessPath!), $"The setting should be off and say where the entry leads. It says \"{line.Detail}\".");
                window.Click(box);
                Check(box.IsChecked == true && moved.State == OpenWithState.On && !line.Detail.Contains(Environment.ProcessPath!), "Turning it on should correct the entry.");
                window.Click(box);
                Check(box.IsChecked == false && moved.State == OpenWithState.Off, "Turning it off should take the entry out.");
            }
            Check(!Is($@"{classes}\{mine}") && !Is(usual) && !Is(explorer), "Something stayed behind.");
            Check(Is($@"{classes}\.jsytest2\OpenWithProgids") && Read($@"{classes}\.jsytest2\OpenWithProgids", "Other.Program") is not null, "The entry of another program is gone.");
        }
        finally
        {
            foreach (string key in (string[])[$@"{classes}\{mine}", usual, $@"{classes}\.jsytest2", explorer]) Registry.CurrentUser.DeleteSubKeyTree(key, false);
        }
    }

    private static void GuideForWork()
    {
        int erased = 0, again = 0;
        var name = new TextBox { Text = "Card" };
        var guide = new Guide(new Command("Write another", () => { again++; })) { StepsAbove = true, HasSummary = false };
        var card = guide.AddStep("Card", new Stack(new Field("Name", name)));
        (card.IsDanger, card.NextWords) = (true, "Erase and write");
        var write = guide.AddStep("Write", new Stack(Words.Body("It is being written.")));
        write.GoesOnByItself = true;
        int stopped = 0;
        write.Command = new Command("Stop writing", () => { stopped++; });
        write.Opened += () => erased++;
        guide.AddStep("Done", new Stack(Words.Body("The card is ready.")));
        using var window = new Fixture(guide, 900);
        Button Step(string step) => Parts<Button>(guide).First(button => AutomationProperties.GetName(button) == step || window.Window.IsVisible && Parts<TextBlock>(button).Any(text => text.Text == step));
        double Top(string step) => Step(step).TranslatePoint(new Point(), guide).Y;
        Check(Top("Card") == Top("Write") && Top("Write") == Top("Done") && Step("Done").TranslatePoint(new Point(), guide).X > Step("Write").TranslatePoint(new Point(), guide).X, "The steps should stand in one line.");
        var next = Parts<Button>(guide).Single(button => button.IsVisible && button.Style == app.TryFindResource("Danger"));
        name.Focus();
        window.Press(Key.Enter);
        Equal(0, guide.Step, "Enter in a field should not press a red button.");
        window.Click(next);
        window.Until(() => guide.Step == 1, $"The red button did not lead on. Its place is cut: {LayoutInformation.GetLayoutClip(next) is not null}.");
        Check(erased == 1 && window.Find("Next") is null && window.Find("Back") is null && window.Find("Step 2 of 3 · Write · It goes on by itself.") is not null && !Step("Card").IsEnabled, "A step that goes on by itself should say so and have neither Next nor Back.");
        Check(guide.IsKeyboardFocusWithin, "The keyboard should go along to the new step.");
        window.Press(Key.Enter);
        Equal(1, guide.Step, "Enter should not leave a step that goes on by itself.");
        Check(next.Style == app.TryFindResource(typeof(Button)) && next.ActualHeight >= 28, "The button of a step should look like every second button, not like one of Windows.");
        next.Focus();
        window.Press(Key.Enter);
        Check(stopped == 1 && guide.Step == 1, "The command of the step should do its own work and lead nowhere.");
        write.Command = null;
        window.Render();
        Check(!next.IsVisible && guide.IsKeyboardFocusWithin, $"Without a command there should be no button, and the page should have the keyboard, not {Keyboard.FocusedElement}.");
        guide.GoOn();
        window.Until(() => guide.Step == 2, "The end of the work did not lead on.");
        Check(guide.IsKeyboardFocusWithin, $"The keyboard should go along to the result, not to {Keyboard.FocusedElement}. The window has the keyboard: {window.Window.IsActive}.");
        Check(Step("Card").IsEnabled && !Step("Write").IsEnabled, "The result should lead back to a step of the person, and not to one that goes on by itself.");
        Check(next.IsVisible && next.Style == app.TryFindResource("Primary") && window.Find("Write another") is not null, "The last page should have the last button.");
        window.Invoke("Write another");
        Equal(1, again, "The last button did nothing.");
        window.Invoke("Back");
        window.Render();
        Check(guide.Step == 0 && erased == 1, $"Back should lead past the step that went on by itself, to the card. It led to {guide.Step}, and the card was erased {erased} times.");
        guide.Step = 1;
        window.Before.Focus();
        window.Heard();
        guide.GoOn();
        window.Until(() => guide.Step == 2, "The work did not lead on while the person was elsewhere.");
        Check(window.Before.IsKeyboardFocused && window.Heard().Any(words => words == "Step 3 of 3 · Done"), "Elsewhere the keyboard should stay, and the new step should be read out.");
        window.Window.Width = 380;
        window.Render();
        Check(Parts<TextBlock>(Step("Done")).Any(text => text.IsVisible && text.Text == "Done") && Parts<Button>(guide).Where(button => button.IsVisible).All(button => button.TranslatePoint(new Point(button.ActualWidth, 0), guide).X <= guide.ActualWidth + 1), "In a narrow window the open step should keep its name and nothing may stand outside.");
    }

    /// <summary>A line of steps with long names in a page that scrolls, at every width. With the names that show deciding about themselves, the window hung at 480.</summary>
    private static void GuideWidths()
    {
        var name = new TextBox { Text = "Card" };
        var guide = new Guide(new Command("Write another", () => { })) { StepsAbove = true, HasSummary = false };
        foreach (string step in (string[])["Choose the card", "Write the card", "Put it in", "Find the board"])
            guide.AddStep(step, new Stack(step == "Choose the card" ? new Field("Name", name) : new TextBox(), Words.Body("One sentence about this step.")));
        var host = new Border { Child = guide, HorizontalAlignment = HorizontalAlignment.Left, Width = 1000 };
        using var window = new Fixture(host, 1280);
        TextBlock[] Named(string words) => [.. Parts<TextBlock>(guide).Where(text => text.IsVisible && text.Text == words)];
        void Everywhere(string where)
        {
            string[] faults = Widths(window.Window, width => host.Width = width, 200, 1200, 4);
            Equal("", string.Join(" | ", faults), where + ":");
        }
        Everywhere("At the first step");
        for (int i = 1; i < 4; i++)
        {
            window.Invoke("Next");
            window.Until(() => guide.Step == i, "Next did not lead on.");
            Everywhere("At step " + (i + 1));
        }
        for (int width = 280; width <= 1200; width += 40)
        {
            host.Width = width;
            window.Render();
            Equal(1, Named("Find the board").Length, $"At {width} the name of the open step should show once, in the line or above the page.");
            Check(Parts<Button>(guide).Where(button => button.IsVisible).All(button => button.TranslatePoint(new Point(button.ActualWidth, 0), guide).X <= guide.ActualWidth + 1), $"At {width} a step is outside.");
        }
    }

    /// <summary>The list beside a guide goes away in a narrow place, and then the page is shorter. Beside a scroll bar both forms could take turns for ever.</summary>
    private static void GuideBesideScrollBar()
    {
        var guide = new Guide(new Command("Create it", () => { }));
        for (int i = 1; i <= 9; i++) guide.AddStep("Step number " + i, new Stack(Words.Body("Short.")));
        var comparison = new ValueComparison("Before", "After");
        comparison.Add("Owner", "Ann", "Ben", "Changed");
        var path = new PathField("Folder", new TextBox(), now => now);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(scroll, 1280, 900);
        foreach (FrameworkElement part in (FrameworkElement[])[guide, comparison, path])
        {
            scroll.Content = part;
            for (int height = 90; height <= 450; height += 30)
            {
                scroll.Height = height;
                string[] faults = Widths(window.Window, width => scroll.Width = width, 280, 760, 4);
                Equal("", string.Join(" | ", faults), $"{part.GetType().Name} in a page of {height}:");
            }
        }
    }

    /// <summary>A guide in a page that scrolls opens each step from its top, with the line that says where the person is.</summary>
    private static void GuideStaysInView()
    {
        var guide = new Guide(new Command("Finish", () => { })) { StepsAbove = true, HasSummary = false };
        guide.AddStep("Read", new Stack(Words.Body("Long."), new Border { Height = 900 }));
        var field = new TextBox();
        guide.AddStep("Fill in", new Stack(Words.Body("Words before the field."), new Field("Name", field), new Border { Height = 900 }));
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 300 }, guide } }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        using var window = new Fixture(scroll, 700, 500);
        Button Step(string step) => Parts<Button>(guide).First(button => AutomationProperties.GetName(button) == step);
        scroll.ScrollToEnd();
        window.Render();
        var next = Parts<Button>(guide).Single(button => button.IsVisible && button.Style == app.TryFindResource("Primary"));
        next.Focus();
        window.Press(Key.Enter);
        window.Until(() => guide.Step == 1, "Next did not lead on.");
        window.Render();
        double top = Step("Fill in").TranslatePoint(new Point(), scroll).Y, at = field.TranslatePoint(new Point(), scroll).Y;
        Check(field.IsKeyboardFocused && top >= 0 && top < 60 && at > top && at + field.ActualHeight < scroll.ActualHeight, $"The new step should show from its line of steps on. The line is at {top:0} and the field at {at:0} of {scroll.ActualHeight:0}.");
    }

    private static void MovingPictures()
    {
        var steady = Choice.Card("light", new LightSign("#"), "Steady", "It starts.");
        var beats = Choice.Card("light", new LightSign("#.#....."), "Two beats", "It runs.");
        var host = new Border { Width = 700, Child = Choice.Cards("The light", steady, beats) };
        using var window = new Fixture(new StackPanel { Children = { host } });
        var glow = Parts<Ellipse>(beats).Last();
        var seen = new HashSet<double>();
        for (int i = 0; i < 40; i++)
        {
            window.Wait(TimeSpan.FromMilliseconds(40));
            seen.Add(glow.Opacity);
        }
        Check(Motion.IsOn ? seen.SetEquals([0, 1]) : seen.SetEquals([1]), $"With movement {(Motion.IsOn ? "on" : "off")} the light shows {string.Join(' ', seen)}.");
        int Blocks(DependencyObject card) => Parts<Rectangle>(card).Count(block => block.Height == 8);
        Check(Blocks(steady) == 1 && Blocks(beats) == 4, "The strip should tell the rhythms apart without movement.");
        host.Visibility = Visibility.Hidden;
        window.Render();
        Check(!glow.HasAnimatedProperties, "A light that nobody sees goes on blinking.");
        host.Visibility = Visibility.Visible;
        window.Render();
        window.Click(beats);
        Check(beats.IsChecked == true, "A press on the picture should choose the card.");

        var drawing = new LookDrawing(200, 80).Fill("surface-soft", "M 0,0 H 200 V 80 H 0 Z", "border-strong").Text("LAN", 90, 30);
        var numbered = new NumberedPicture(drawing, "The back of the device", 300, new PicturePlace(.5, .5, "This PC", "The cable to the computer"));
        ((StackPanel)host.Parent).Children.Add(numbered);
        window.Render();
        InEveryTheme(window, mode => Check(Parts<System.Windows.Shapes.Path>(drawing).Single().Fill == Colour("surface-soft") && Parts<System.Windows.Shapes.Path>(drawing).Single().Stroke == Colour("border-strong"), $"The drawing ignores {mode}."));
        Check(drawing.ActualWidth is > 200 and <= 300 && window.Find("The back of the device") is not null, "The drawing should fill its place and have a name.");
    }
}
