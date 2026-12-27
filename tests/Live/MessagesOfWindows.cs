using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;
using Microsoft.Win32;

/// <summary>A message of Windows, from the entries that it needs to the press on it after the application was closed.</summary>
internal static partial class LiveChecks
{
    private const string MessageId = @"Software\Classes\AppUserModelId\JSY.JSYtest", MessageLink = @"Software\Classes\jsy-jsytest";

    private static bool HasKey(string key)
    {
        using var open = Registry.CurrentUser.OpenSubKey(key);
        return open is not null;
    }

    /// <summary>Off, nothing is there. On, Windows takes a message and keeps it. Off again, nothing is left.</summary>
    private static void MessagesOfWindows()
    {
        var folder = Directory.CreateTempSubdirectory("jsy-message");
        WindowsMessage first = new("backup", "Letters has no new backup", "The last 3 attempts failed.", "A backup needs you.", "backup/Letters"), other = first with { About = "certificate", Title = "One certificate ends tomorrow" };
        // Any program with an icon does. Nobody presses these messages.
        const string program = @"C:\Windows\explorer.exe";
        var entry = new WindowsMessages("JSY test") { Program = program, Folder = folder.FullName };
        try
        {
            Check(entry.State == WindowsMessagesState.Off && !entry.Show(first) && !HasKey(MessageId) && !HasKey(MessageLink), "Before somebody turns them on, nothing may be there and nothing may show.");
            entry.TurnOn();
            Equal(WindowsMessagesState.On, entry.State, "They are not on.");
            Check(File.Exists(Path.Combine(folder.FullName, "message.png")), "The messages have no picture.");
            Check(entry.Show(first), "Windows did not take the message.");
            Check(entry.Show(first with { Text = "The last 4 attempts failed." }) && entry.Show(other), "Windows did not take the next messages.");
            Check(entry.Show(first with { Text = "\u001b[31mNo room\u001b[0m on \ud83d D: \ud83d\udcbe" }), "Colours for a terminal or half a sign in the output of a program cost the message.");
            // The banners are gone by then.
            Thread.Sleep(9000);
            Equal(2, Kept("JSY.JSYtest"), "Windows should keep one message for each thing.");
            entry.TakeBack("backup");
            Thread.Sleep(500);
            Equal(1, Kept("JSY.JSYtest"), "The message about something that is over should go.");

            var moved = new WindowsMessages("JSY test") { Program = @"C:\Windows\System32\notepad.exe", Folder = folder.FullName };
            Check(moved.State == WindowsMessagesState.Elsewhere && !moved.Show(first), "After a move the entry leads elsewhere, and a press would open the wrong program.");
            var line = SettingsPage.Messages(moved, "Windows tells you when a backup fails.");
            using (var window = new Fixture(new StackPanel { Children = { line } }))
            {
                var box = (CheckBox)line.Control;
                Check(box.IsChecked == false && line.Detail.Contains(program), $"The setting should be off and say where the entry leads. It says \"{line.Detail}\".");
                window.Click(box);
                Check(box.IsChecked == true && moved.State == WindowsMessagesState.On && line.Detail == "Windows tells you when a backup fails.", "Turning it on should correct the entry.");
                window.Click(box);
                Check(box.IsChecked == false && moved.State == WindowsMessagesState.Off, "Turning it off should take the entry out.");
            }
            Check(!HasKey(MessageId) && !HasKey(MessageLink) && !File.Exists(Path.Combine(folder.FullName, "message.png")), "Something stayed behind.");
            Equal(0, Kept("JSY.JSYtest"), "The messages should go with the entry.");
        }
        finally
        {
            entry.TurnOff();
            folder.Delete(true);
        }
    }

    /// <summary>The link of a message starts a program as a person would, and leads a running one to the place.</summary>
    private static void LinksLead() => InAFolder((folder, begin) =>
    {
        string Led()
        {
            try { return File.ReadAllText(Path.Combine(folder.FullName, "led")); }
            catch (IOException) { return ""; }
        }
        // What somebody hung on to the link must not count, also not the wish for a quiet start.
        using var first = Again("--at=jsy-quiettest:backup%2FLetters%20%C8%99i", AppStart.Quietly, BesideIn + folder.FullName);
        try
        {
            Wait(() => WindowsOf(first).Length == 1, "A press on a message should bring the window.");
            Wait(() => Led() == "backup/Letters și, 1 argument;", $"The program was not led to the place, or it took more than the link: \"{Led()}\".");
            using var later = Again("--at=jsy-quiettest:certificates", BesideIn + folder.FullName);
            Check(later.WaitForExit(20_000) && later.ExitCode == 0, "The second start should end.");
            Wait(() => Led().EndsWith("certificates;", StringComparison.Ordinal), $"The running program was not led to the place: \"{Led()}\".");
        }
        finally
        {
            if (!first.HasExited) first.Kill();
            first.WaitForExit();
        }
    });

    /// <summary>The whole way with the finished Gallery: it sends the message and ends, the banner goes, the person opens the notification centre and presses the message.</summary>
    private static void PressedAfterItClosed()
    {
        string program = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(LiveChecks).Assembly.Location)!, @"..\gallery\JSY Desktop Gallery.exe"));
        var folder = Directory.CreateTempSubdirectory("jsy-message");
        var entry = new WindowsMessages("JSY Desktop Gallery") { Program = program, Folder = folder.FullName };
        Process[] Galleries() => Process.GetProcessesByName("JSY Desktop Gallery");
        using var window = new Fixture(new StackPanel());
        try
        {
            entry.TurnOn();
            using (var task = Process.Start(new ProcessStartInfo(program, ["--tell"]) { UseShellExecute = false })!)
                Check(task.WaitForExit(20_000) && task.ExitCode == 0, "The Gallery could not send its message.");
            Thread.Sleep(9000);
            Equal(0, Galleries().Length, "The Gallery should have ended.");
            const byte windows = 0x5B, n = 0x4E;
            keybd_event(windows, 0, 0, 0);
            keybd_event(n, 0, 0, 0);
            keybd_event(n, 0, 2, 0);
            keybd_event(windows, 0, 2, 0);
            // Which window shows the messages depends on the version of Windows. The notification centre lies above the desktop and stands in no list of windows, so only the question for the window in front finds it.
            var seen = new SortedSet<string>();
            static AutomationElement? Front()
            {
                try { return GetForegroundWindow() is not 0 and var front ? AutomationElement.FromHandle(front) : null; }
                // It went away meanwhile.
                catch (ElementNotAvailableException) { return null; }
            }
            IEnumerable<AutomationElement> Windows()
            {
                if (Front() is { } front) yield return front;
                foreach (AutomationElement each in AutomationElement.RootElement.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition)) yield return each;
            }
            Rect found = Rect.Empty;
            var place = window.Client(() =>
            {
                for (var watch = Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < 15; Thread.Sleep(250))
                    foreach (var top in Windows())
                    {
                        try
                        {
                            seen.Add($"{top.Current.ClassName} \"{top.Current.Name}\"");
                            if (top.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Letters has no new backup")) is { } words && words.Current.BoundingRectangle is { IsEmpty: false } box)
                            {
                                // The notification centre slides in, so the words are still on their way when they can first be found.
                                found = box;
                                for (int rests = 0; rests < 4 && watch.Elapsed.TotalSeconds < 15; Thread.Sleep(100))
                                {
                                    var now = words.Current.BoundingRectangle;
                                    rests = now == box ? rests + 1 : 0;
                                    box = now;
                                }
                                return box;
                            }
                        }
                        // It went away meanwhile.
                        catch (ElementNotAvailableException) { }
                    }
                return Rect.Empty;
            });
            Check(!place.IsEmpty, Kept("JSY.JSYDesktopGallery") == 0 ? "Windows did not keep the message of the Gallery." : $"Windows keeps the message, and no window shows it. These were there: {string.Join(", ", seen)}.");
            SetCursorPos((int)(place.X + place.Width / 2), (int)(place.Y + place.Height / 2));
            Thread.Sleep(300);
            mouse_event(2, 0, 0, 0, 0);
            mouse_event(4, 0, 0, 0, 0);
            Wait(() => Galleries() is [var one] && WindowsOf(one).Length == 1, $"A press on the message did not open the Gallery. The message was found at {found} and pressed at {place}.");
            string tab = window.Client(() =>
            {
                for (int tries = 0; tries < 40; tries++, Thread.Sleep(250))
                    // A slow start shows its sign first, and that one goes when the real window comes. So each try looks for the windows again.
                    foreach (nint shown in Galleries().SelectMany(each => WindowsOf(each)))
                    {
                        try
                        {
                            foreach (AutomationElement each in AutomationElement.FromHandle(shown).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)))
                                if (((SelectionItemPattern)each.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected && each.Current.Name.StartsWith("Answers", StringComparison.Ordinal)) return each.Current.Name;
                        }
                        catch (ElementNotAvailableException) { }
                    }
                return "";
            });
            Check(tab.Length > 0, "The Gallery opened at another place.");
        }
        finally
        {
            foreach (var one in Galleries())
            {
                one.Kill();
                one.WaitForExit();
            }
            entry.TurnOff();
            folder.Delete(true);
        }
    }

    /// <summary>How many messages of an application lie in the notification centre.</summary>
    private static int Kept(string id)
    {
        nint Text(string words)
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(words, words.Length, out nint made));
            return made;
        }
        nint kind = Text("Windows.UI.Notifications.ToastNotificationManager"), whose = Text(id);
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(kind, typeof(IKeeper).GUID, out nint found));
            var keeper = (IKeeper)Marshal.GetObjectForIUnknown(found);
            Marshal.Release(found);
            ((IHistory)keeper.GetHistory()).GetHistoryOf(whose, out var all);
            all.Size(out int count);
            return count;
        }
        // Windows no longer knows an application whose entry is gone, and then it keeps nothing of it.
        catch (COMException error) when (error.HResult == unchecked((int)0x80070490)) { return 0; }
        finally
        {
            _ = WindowsDeleteString(kind);
            _ = WindowsDeleteString(whose);
        }
    }

    [ComImport, Guid("7ab93c52-0e48-4750-ba9d-1a4113981847"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKeeper
    {
        void A(); void B(); void C();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetHistory();
    }

    [ComImport, Guid("3bc3d253-2f31-4092-9129-8ad5abf067da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IHistory
    {
        void A(); void B(); void C();
        void GetOwnHistory();
        void GetHistoryOf(nint id, out IMessages messages);
    }

    // The identifier of a list depends on what it holds. This one follows from the rule of Windows for lists of ToastNotification.
    [ComImport, Guid("a819f3de-60aa-5159-8407-f0a7fb1f6832"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMessages
    {
        void A(); void B(); void C();
        void GetAt();
        void Size(out int count);
    }

    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint kind, in Guid wanted, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string words, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint words);
}
