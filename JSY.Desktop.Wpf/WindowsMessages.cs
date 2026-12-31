using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>Whether Windows shows messages of the application.</summary>
public enum WindowsMessagesState
{
    Off,
    On,
    /// <summary>They are on here, but the person or an administrator turned them off in Windows.</summary>
    Refused,
    /// <summary>The entry leads to another copy of the application, or to a drive that is missing. Turn it on again. After its folder was moved the application corrects the entry by itself.</summary>
    Elsewhere
}

/// <summary>One message of Windows.</summary>
/// <param name="About">What it is about, for example "backup". A later message about the same thing takes the place of this one, and <see cref="WindowsMessages.TakeBack"/> removes it.</param>
/// <param name="Title">What is wrong, in a few words, for example "Ubuntu has no new backup".</param>
/// <param name="Text">One sentence with what to do, for example "The last 3 attempts failed, because the drive D: is missing."</param>
/// <param name="WhileLocked">
/// The same without any name of a file, a key, a certificate or a person, for example "A backup needs you." While the PC is locked, everybody can read a message.
/// Then only the name of the application and this sentence show.
/// </param>
/// <param name="Destination">Where a press leads in the application, in your own words, for example "backup/Ubuntu". See <see cref="AppStarted.Destination"/>.</param>
public sealed record WindowsMessage(string About, string Title, string Text, string WhileLocked, string Destination = "");

/// <summary>
/// Messages of Windows, for work that runs while nobody has the window open, for example an automatic backup that has failed for days. A press on one opens the application at the right place,
/// also when it is closed, and Windows keeps it in its notification centre until then. While the window is open the window says it, and a task that the person waits for needs no message.
/// Windows wants to know a portable application first. The two entries are for the person who uses this computer, without administrator rights: they come with <see cref="TurnOn"/>
/// and go with <see cref="TurnOff"/>. For the settings use <see cref="SettingsPage.Messages(AppStarted, string)"/>.
/// The application decides what is worth a message and how often. It has to run in the session of the person, because Windows shows nothing from a service.
/// </summary>
public sealed class WindowsMessages
{
    private const string Classes = @"Software\Classes", Ids = Classes + @"\AppUserModelId", Choices = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", Group = "jsy";
    private readonly string name, id, link;

    /// <param name="name">The name of the application. It stands above every message.</param>
    public WindowsMessages(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.name = name;
        string letters = string.Concat(name.Where(char.IsAsciiLetterOrDigit));
        (id, link) = ("JSY." + letters, "jsy-" + letters.ToLowerInvariant());
    }

    /// <summary>The program that a press starts. At first the one that runs.</summary>
    public string Program { get; init; } = Environment.ProcessPath ?? "";

    /// <summary>Where the picture for the messages is kept. At first the folder Data beside the program.</summary>
    public string Folder { get; init; } = Path.Combine(AppData.ProgramFolder, "Data");

    private string Picture => Path.Combine(Folder, "message.png");

    /// <summary>Where the entry leads now, or empty without one.</summary>
    public string Leads
    {
        get
        {
            using var command = Registry.CurrentUser.OpenSubKey($@"{Classes}\{link}\shell\open\command");
            return command?.GetValue(null) is string words && words.Split('"') is [_, var path, ..] ? path : "";
        }
    }

    public WindowsMessagesState State
    {
        get
        {
            string leads = Leads;
            if (leads.Length == 0) return WindowsMessagesState.Off;
            using (var known = Registry.CurrentUser.OpenSubKey($@"{Ids}\{id}"))
                if (known is null || !leads.Equals(Program, StringComparison.OrdinalIgnoreCase)) return WindowsMessagesState.Elsewhere;
            return IsRefused() ? WindowsMessagesState.Refused : WindowsMessagesState.On;
        }
    }

    /// <summary>Let Windows know the application. Entries that lead elsewhere lead here afterwards.</summary>
    public void TurnOn()
    {
        if (!File.Exists(Program)) throw new FileNotFoundException(Lang.Say("openWith.noProgram", Program));
        using (var known = Registry.CurrentUser.CreateSubKey($@"{Ids}\{id}"))
        {
            known.SetValue("DisplayName", name);
            if (Draw()) known.SetValue("IconUri", Picture);
            else known.DeleteValue("IconUri", false);
            // Windows keeps messages in its notification centre only for an application with such an identifier. Nothing has to stand behind it, because a press opens the link below.
            known.SetValue("CustomActivator", new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(id)).AsSpan(0, 16)).ToString("B"));
        }
        using var ours = Registry.CurrentUser.CreateSubKey($@"{Classes}\{link}");
        ours.SetValue(null, "URL:" + name);
        ours.SetValue("URL Protocol", "");
        using var command = ours.CreateSubKey(@"shell\open\command");
        command.SetValue(null, $"\"{Program}\" \"{AppStart.LeadsTo}%1\"");
    }

    /// <summary>The folder of the application was moved. The picture moved with it, and what the person chose for these messages in Windows stays.</summary>
    internal void Follow()
    {
        if (MovedFolder.Left(Leads)) TurnOn();
    }

    /// <summary>Take the entries out, together with the messages that are still there. What the person chose for the application in Windows stays.</summary>
    public void TurnOff()
    {
        Ask(() => History().Clear(id));
        using (var classes = Registry.CurrentUser.OpenSubKey(Classes, true))
        {
            classes?.DeleteSubKeyTree(link, false);
            classes?.DeleteSubKeyTree($@"AppUserModelId\{id}", false);
        }
        bool isUsual;
        using (var choice = Registry.CurrentUser.OpenSubKey($@"{Choices}\{id}")) isUsual = choice is not null && choice.GetValue("Enabled") is not 0;
        if (isUsual) Registry.CurrentUser.DeleteSubKeyTree($@"{Choices}\{id}", false);
        try { File.Delete(Picture); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Show it, when messages are on.</summary>
    /// <returns>False when Windows didn't take it, or when messages are off. Then the open window has to say it, and it should do that in any case.</returns>
    public bool Show(WindowsMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.About);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.WhileLocked);
        if (State != WindowsMessagesState.On) return false;
        string words = Write(message, IsLocked()).ToString(SaveOptions.DisableFormatting);
        return Ask(() =>
        {
            var page = (IXmlDocumentIO)Make("Windows.Data.Xml.Dom.XmlDocument");
            With(words, page.LoadXml);
            var made = Factory<IToastNotificationFactory>("Windows.UI.Notifications.ToastNotification").CreateToastNotification((IXmlDocument)page);
            var named = (IToastNotification2)made;
            With(Short(message.About), named.PutTag);
            With(Group, named.PutGroup);
            Notifier().Show(made);
        }, error => AppStart.Current?.Data.Log(error, "Windows did not take a message"));
    }

    /// <summary>The trouble is over, or the person has seen it in the window. The message about it goes away.</summary>
    public void TakeBack(string about)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(about);
        if (Leads.Length == 0) return;
        Ask(() => With(Short(about), tag => With(Group, group => With(id, whose => History().Remove(tag, group, whose)))));
    }

    /// <summary>The message as Windows reads it.</summary>
    private XElement Write(WindowsMessage message, bool isLocked) =>
        new("toast", new XAttribute("activationType", "protocol"), new XAttribute("launch", $"{link}:{Uri.EscapeDataString(message.Destination)}"),
            new XElement("visual", new XElement("binding", new XAttribute("template", "ToastGeneric"),
                new XElement("text", Clean(isLocked ? name : message.Title)), new XElement("text", Clean(isLocked ? message.WhileLocked : message.Text)))));

    /// <summary>The words can come from the output of a program, with colours for a terminal or half a sign in them. XML refuses such signs, and the message would be lost with them.</summary>
    private static string Clean(string words)
    {
        var clean = new StringBuilder(words.Length);
        for (int i = 0; i < words.Length; i++)
        {
            if (XmlConvert.IsXmlChar(words[i])) clean.Append(words[i]);
            else if (i + 1 < words.Length && XmlConvert.IsXmlSurrogatePair(words[i + 1], words[i])) clean.Append(words[i]).Append(words[++i]);
        }
        return clean.ToString();
    }

    /// <summary>Windows takes at most 64 letters for the name of a message.</summary>
    private static string Short(string about) => about.Length <= 64 ? about : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(about)));

    private bool IsRefused()
    {
        // Before the first message Windows may not know the application yet. It answers with an error then, and that is no refusal.
        int setting = 0;
        Ask(() => setting = Notifier().Setting());
        return setting != 0;
    }

    /// <summary>Anything but a session that is surely open counts as locked.</summary>
    private static bool IsLocked()
    {
        const int extended = 25, flags = 16, open = 1;
        if (!WTSQuerySessionInformationW(0, -1, extended, out nint found, out int length)) return true;
        try { return length < flags + 4 || Marshal.ReadInt32(found, flags) != open; }
        finally { WTSFreeMemory(found); }
    }

    /// <summary>Windows wants a picture as a file, and a portable program has its icon only inside.</summary>
    private bool Draw()
    {
        if (ProgramIcon.Read(Program, 64) is not { } icon) return false;
        try
        {
            var writer = new PngBitmapEncoder { Frames = { BitmapFrame.Create(icon) } };
            Directory.CreateDirectory(Folder);
            using var file = File.Create(Picture);
            writer.Save(file);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- Windows

    /// <summary>
    /// Do something that Windows can refuse. .NET turns its numbers into many kinds of exceptions, for example "not found" into one about a file, so every kind counts here.
    /// A message only tells of trouble. It must not become the reason why the work behind it stops. Nothing but calls to Windows belongs in here.
    /// </summary>
    private static bool Ask(Action windows, Action<Exception>? refused = null)
    {
        try
        {
            windows();
            return true;
        }
        catch (Exception error)
        {
            refused?.Invoke(error);
            return false;
        }
    }

    private IToastNotifier Notifier()
    {
        IToastNotifier made = null!;
        With(id, whose => made = Factory<IToastNotificationManagerStatics>("Windows.UI.Notifications.ToastNotificationManager").CreateToastNotifier(whose));
        return made;
    }

    private static HistoryOf History() => new(Factory<IToastNotificationManagerStatics2>("Windows.UI.Notifications.ToastNotificationManager").GetHistory());

    private readonly record struct HistoryOf(IToastNotificationHistory Of)
    {
        public void Clear(string id) => With(id, Of.Clear);
        public void Remove(nint tag, nint group, nint id) => Of.Remove(tag, group, id);
    }

    private static T Factory<T>(string kind) where T : class
    {
        nint found = 0;
        With(kind, words => Marshal.ThrowExceptionForHR(RoGetActivationFactory(words, typeof(T).GUID, out found)));
        return (T)Take(found);
    }

    private static object Make(string kind)
    {
        nint found = 0;
        With(kind, words => Marshal.ThrowExceptionForHR(RoActivateInstance(words, out found)));
        return Take(found);
    }

    private static object Take(nint found)
    {
        try { return Marshal.GetObjectForIUnknown(found); }
        finally { Marshal.Release(found); }
    }

    /// <summary>Windows has a kind of text of its own here.</summary>
    private static void With(string words, Action<nint> use)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(words, words.Length, out nint made));
        try { use(made); }
        finally { _ = WindowsDeleteString(made); }
    }

    // Every interface of this kind begins with three functions that nobody needs here. The order and the identifiers are those of Windows.UI.winmd and Windows.Data.winmd.
    [ComImport, Guid("50ac103f-d235-4598-bbef-98fe4d1a3ad4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationManagerStatics
    {
        void A(); void B(); void C();
        void CreateUsual();
        IToastNotifier CreateToastNotifier(nint id);
    }

    [ComImport, Guid("7ab93c52-0e48-4750-ba9d-1a4113981847"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationManagerStatics2
    {
        void A(); void B(); void C();
        IToastNotificationHistory GetHistory();
    }

    [ComImport, Guid("5caddc63-01d3-4c97-986f-0533483fee14"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationHistory
    {
        void A(); void B(); void C();
        void RemoveOwnGroup();
        void RemoveGroup();
        void Remove(nint tag, nint group, nint id);
        void RemoveOwn();
        void RemoveOwnTag();
        void ClearOwn();
        void Clear(nint id);
    }

    [ComImport, Guid("75927b93-03f3-41ec-91d3-6e5bac1b38e7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotifier
    {
        void A(); void B(); void C();
        void Show(IToastNotification message);
        void Hide();
        int Setting();
    }

    [ComImport, Guid("04124b20-82c6-4229-b109-fd9ed4662b53"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationFactory
    {
        void A(); void B(); void C();
        IToastNotification CreateToastNotification(IXmlDocument content);
    }

    [ComImport, Guid("997e2675-059e-4e60-8b06-1760917c8b80"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotification;

    [ComImport, Guid("9dfb9fd1-143a-490e-90bf-b9fba7132de7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotification2
    {
        void A(); void B(); void C();
        void PutTag(nint words);
        void GetTag();
        void PutGroup(nint words);
    }

    [ComImport, Guid("f7f3a506-1e87-42d6-bcfb-b8c809fa5494"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IXmlDocument;

    [ComImport, Guid("6cd0e74e-ee65-4489-9ebf-ca43e87ba637"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IXmlDocumentIO
    {
        void A(); void B(); void C();
        void LoadXml(nint words);
    }

    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint kind, in Guid wanted, out nint factory);
    [DllImport("combase.dll")] private static extern int RoActivateInstance(nint kind, out nint made);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string words, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint words);
    [DllImport("wtsapi32.dll")] private static extern bool WTSQuerySessionInformationW(nint server, int session, int what, out nint found, out int length);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(nint memory);
}
