using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>Whether Windows offers the application under "Open with".</summary>
public enum OpenWithState
{
    Off,
    On,
    /// <summary>The entry leads to another copy of the application, or to a drive that is missing. Turn it on again. After its folder was moved the application corrects the entry by itself.</summary>
    Elsewhere
}

/// <summary>
/// Puts a portable application into the menu "Open with" of Windows, for the person who uses this computer and without administrator rights, and takes it out again.
/// It never becomes the usual program for a kind of file, because that is for the person to choose in Windows. The files arrive in <see cref="AppStarted.Files"/> and <see cref="AppStarted.Opened"/>.
/// For the settings use <see cref="SettingsPage.OpenWith(AppStarted, string[])"/>.
/// </summary>
public sealed class OpenWith
{
    private const string Classes = @"Software\Classes", Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts", Ids = "OpenWithProgids";
    private readonly string name, id;
    private readonly string[] endings;

    [DllImport("shell32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void SHChangeNotify(int what, uint how, nint first, nint second);

    /// <param name="name">The name in the menu.</param>
    /// <param name="endings">For which files, for example "pdf" and "p7s".</param>
    public OpenWith(string name, params string[] endings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(endings);
        this.name = name;
        this.endings = [.. endings.Select(ending => ending.TrimStart('.').ToLowerInvariant())];
        if (this.endings.Length == 0 || this.endings.Any(ending => ending.Length == 0 || !ending.All(char.IsLetterOrDigit))) throw new ArgumentException("Name the endings, for example \"pdf\".", nameof(endings));
        id = "JSY." + string.Concat(name.Where(char.IsAsciiLetterOrDigit));
    }

    /// <summary>The program that opens the files. At first the one that runs.</summary>
    public string Program { get; init; } = Environment.ProcessPath ?? "";

    /// <summary>Where the entry leads now, or empty without one.</summary>
    public string Leads
    {
        get
        {
            using var command = Registry.CurrentUser.OpenSubKey($@"{Classes}\{id}\shell\open\command");
            // The command is "program" "%1".
            return command?.GetValue(null) is string words && words.Split('"') is [_, var path, ..] ? path : "";
        }
    }

    public OpenWithState State
    {
        get
        {
            string leads = Leads;
            if (leads.Length == 0) return OpenWithState.Off;
            return leads.Equals(Program, StringComparison.OrdinalIgnoreCase) && endings.All(IsIn) ? OpenWithState.On : OpenWithState.Elsewhere;
        }
    }

    private bool IsIn(string ending)
    {
        using var ids = Registry.CurrentUser.OpenSubKey($@"{Classes}\.{ending}\{Ids}");
        return ids?.GetValue(id) is not null;
    }

    /// <summary>Offer the application. An entry that leads elsewhere leads here afterwards.</summary>
    public void TurnOn()
    {
        if (!File.Exists(Program)) throw new FileNotFoundException(Lang.Say("openWith.noProgram", Program));
        TurnOff();
        Write();
        foreach (string ending in endings)
        {
            using var ids = Registry.CurrentUser.CreateSubKey($@"{Classes}\.{ending}\{Ids}");
            ids.SetValue(id, "");
        }
        Tell();
    }

    private void Write()
    {
        using var ours = Registry.CurrentUser.CreateSubKey($@"{Classes}\{id}");
        ours.SetValue(null, name);
        using (var icon = ours.CreateSubKey("DefaultIcon")) icon.SetValue(null, $"\"{Program}\",0");
        using (var app = ours.CreateSubKey("Application"))
        {
            app.SetValue("ApplicationName", name);
            app.SetValue("ApplicationIcon", $"\"{Program}\",0");
        }
        using var open = ours.CreateSubKey(@"shell\open");
        open.SetValue("FriendlyAppName", name);
        using var command = open.CreateSubKey("command");
        command.SetValue(null, $"\"{Program}\" \"%1\"");
    }

    /// <summary>The folder of the application was moved. The kinds of files stay as they are, because the entries at them name the application and no path.</summary>
    internal static void Follow(string name, string program)
    {
        // Which endings it has is of no account here.
        var entry = new OpenWith(name, "any") { Program = program };
        if (!MovedFolder.Left(entry.Leads)) return;
        entry.Write();
        Tell();
    }

    /// <summary>Take the application out. Nothing of it stays behind, also not for endings that an earlier version had.</summary>
    public void TurnOff()
    {
        using (var classes = Registry.CurrentUser.OpenSubKey(Classes, true))
        {
            if (classes is null) return;
            classes.DeleteSubKeyTree(id, false);
            foreach (string kind in classes.GetSubKeyNames().Where(kind => kind.StartsWith('.'))) Forget(classes, kind);
        }
        // Windows keeps a copy of the same entry for its own menu, and notes which programs it has announced.
        using (var seen = Registry.CurrentUser.OpenSubKey(Explorer, true))
            if (seen is not null)
                foreach (string kind in seen.GetSubKeyNames()) Forget(seen, kind);
        using (var told = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts", true))
            foreach (string note in told?.GetValueNames().Where(note => note.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase)) ?? []) told!.DeleteValue(note, false);
        Tell();
    }

    /// <summary>Take the entry out of one kind of file. What is empty then goes too, everything else stays.</summary>
    private void Forget(RegistryKey parent, string kind)
    {
        using (var ids = parent.OpenSubKey($@"{kind}\{Ids}"))
            if (ids?.GetValue(id) is null) return;
        bool empty;
        using (var ids = parent.OpenSubKey($@"{kind}\{Ids}", true)!)
        {
            ids.DeleteValue(id, false);
            empty = ids is { ValueCount: 0, SubKeyCount: 0 };
        }
        if (!empty) return;
        parent.DeleteSubKey($@"{kind}\{Ids}", false);
        using (var left = parent.OpenSubKey(kind))
            empty = left is { ValueCount: 0, SubKeyCount: 0 };
        if (empty) parent.DeleteSubKey(kind, false);
    }

    private static void Tell() => SHChangeNotify(0x08000000, 0, 0, 0);
}
