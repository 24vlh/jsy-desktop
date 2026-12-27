using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Jsy.Desktop;

/// <summary>
/// Opens what is outside of the application: a folder, a document, a website, a mail, a page of the Windows settings, another program or a terminal.
/// When that does not work, the exception says why in words for the person, so a <see cref="Command"/> shows it: <c>new Command("Open folder", () =&gt; Outside.Folder(path))</c>.
/// The window goes on meanwhile, because a folder on the network or in a sleeping Linux takes its time.
/// </summary>
public static class Outside
{
    private const int NoProgram = 1155, SaidNo = 1223;
    /// <summary>Windows takes no longer address from a program.</summary>
    private const int LongestAddress = 2000;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssocIsDangerous(string ending);

    /// <summary>In a test nothing really opens. It hears what would.</summary>
    internal static Action<ProcessStartInfo>? Heard { get; set; }

    /// <summary>A folder in the file manager, also one inside a Linux distribution, such as <c>\\wsl.localhost\Debian\home</c>.</summary>
    public static Task Folder(string path) => Begin(() =>
    {
        string whole = Whole(path);
        if (!Directory.Exists(whole)) throw new DirectoryNotFoundException(Lang.Say("outside.noFolder", path));
        // Without the end sign Windows would start a program of the same name beside it.
        return new ProcessStartInfo(Path.EndsInDirectorySeparator(whole) ? whole : whole + Path.DirectorySeparatorChar) { UseShellExecute = true };
    }, path);

    /// <summary>The folder of a file or folder, with that one marked.</summary>
    public static Task Mark(string path) => Begin(() =>
    {
        string whole = Whole(path);
        if (!Path.Exists(whole)) throw new FileNotFoundException(Lang.Say("outside.noFile", path));
        // The file manager reads its own line. A comma in the name needs these quotes, and no name can have a quote in it.
        return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{whole}\"");
    }, path);

    /// <summary>A document in the program that the person has for its kind. What Windows would run as a program is refused, because a file from elsewhere can pretend to be a document.</summary>
    public static Task Document(string path) => Begin(() =>
    {
        string whole = Whole(path);
        if (!File.Exists(whole)) throw new FileNotFoundException(Lang.Say("outside.noFile", path));
        string ending = Path.GetExtension(whole);
        if (ending.Length < 2 || AssocIsDangerous(ending)) throw new NotSupportedException(Lang.Say("outside.noDocument", Path.GetFileName(whole)));
        return new ProcessStartInfo(whole) { UseShellExecute = true };
    }, Path.GetFileName(path));

    /// <summary>A website in the browser of the person.</summary>
    /// <param name="address">It has to begin with https. Anything else could start a program.</param>
    public static Task Web(string address) => Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme == Uri.UriSchemeHttps
        ? Link(address)
        : Task.FromException(new ArgumentException(Lang.Say("outside.noWeb", address)));

    /// <summary>What a text of the application may lead to: a website or a mail that is prepared already.</summary>
    internal static bool IsLink(string address) => Uri.TryCreate(address, UriKind.Absolute, out var there) && there.Scheme is "https" or "mailto";
    internal static Task Link(string address) => Begin(() => new ProcessStartInfo(new Uri(address).AbsoluteUri) { UseShellExecute = true }, address.StartsWith("mailto", StringComparison.OrdinalIgnoreCase) ? "" : address);

    /// <summary>A new mail in the mail program of the person, who reads and sends it there.</summary>
    /// <param name="to">The address, or empty when the person chooses it.</param>
    public static Task Mail(string to = "", string subject = "", string text = "") => Begin(() =>
    {
        ArgumentNullException.ThrowIfNull(to);
        if (to.Length > 0 && (to.Count(sign => sign == '@') != 1 || to.Any(sign => char.IsWhiteSpace(sign) || char.IsControl(sign) || ",;<>\"".Contains(sign)))) throw new ArgumentException(Lang.Say("outside.noAddress", to));
        string more = string.Join('&', new[] { ("subject", subject), ("body", text) }.Where(part => part.Item2.Length > 0).Select(part => $"{part.Item1}={Uri.EscapeDataString(part.Item2)}"));
        string whole = $"mailto:{Uri.EscapeDataString(to).Replace("%40", "@")}{(more.Length > 0 ? "?" + more : "")}";
        if (whole.Length > LongestAddress) throw new ArgumentException(Lang.Say("outside.longMail"));
        return new ProcessStartInfo(whole) { UseShellExecute = true };
    }, "");

    /// <summary>A page of the Windows settings or of Windows Security.</summary>
    /// <param name="page">For example "ms-settings:powersleep" or "windowsdefender://ransomwareprotection".</param>
    public static Task WindowsPage(string page) => Begin(() => Uri.TryCreate(page, UriKind.Absolute, out var there) && there.Scheme is "ms-settings" or "windowsdefender"
        ? new ProcessStartInfo(page) { UseShellExecute = true }
        : throw new ArgumentException($"\"{page}\" is no page of the Windows settings.", nameof(page)), page);

    /// <summary>Another program, which goes on by itself.</summary>
    /// <param name="path">The whole path. A name alone could find another file.</param>
    public static Task Program(string path, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Begin(() =>
        {
            var how = new ProcessStartInfo(Program(path)) { UseShellExecute = true, WorkingDirectory = Person };
            foreach (string argument in arguments) how.ArgumentList.Add(argument);
            return how;
        }, Path.GetFileName(path));
    }

    /// <summary>
    /// A program of the command line in a terminal that stays open when the program has ended, so its last words can be read.
    /// </summary>
    /// <param name="path">The whole path, for example that of ssh.exe.</param>
    /// <param name="arguments">Each may contain spaces. A quote, a percent sign or a new line is refused, because the terminal would read another line than this one.</param>
    public static Task Terminal(string path, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Begin(() =>
        {
            string program = Program(path);
            if (arguments.Append(program).FirstOrDefault(word => word.AsSpan().ContainsAny("\"%\r\n\0")) is { } wrong) throw new ArgumentException(Lang.Say("outside.noWord", wrong));
            // cmd takes the outer quotes away and leaves the rest as it is. A backslash at the end of a word would take the quote after it along, so it is doubled.
            string words = string.Concat(arguments.Select(word => $" \"{word}{(word.EndsWith('\\') ? "\\" : "")}\""));
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /k \"\"{program}\"{words}\"") { UseShellExecute = true, WorkingDirectory = Person };
        }, Path.GetFileName(path));
    }

    /// <summary>Not the folder of the application: the other program would keep it in use, and a portable application could not be moved.</summary>
    private static string Person => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string Program(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException($"\"{path}\" is not a whole path.", nameof(path));
        return File.Exists(path) ? path : throw new FileNotFoundException(Lang.Say("outside.noFile", path));
    }

    private static string Whole(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path);
    }

    /// <param name="what">What the person wanted to open, for the words when Windows refuses.</param>
    private static Task Begin(Func<ProcessStartInfo> how, string what) => Task.Run(() =>
    {
        var start = how();
        if (Heard is { } heard)
        {
            heard(start);
            return;
        }
        try { Process.Start(start)?.Dispose(); }
        catch (Win32Exception problem) when (problem.NativeErrorCode == SaidNo) { throw new OperationCanceledException(null, problem); }
        catch (Win32Exception problem) when (problem.NativeErrorCode == NoProgram)
        {
            throw new NotSupportedException(what.Length > 0 ? Lang.Say("outside.noProgram", what) : Lang.Say("outside.noMail"), problem);
        }
    });
}
