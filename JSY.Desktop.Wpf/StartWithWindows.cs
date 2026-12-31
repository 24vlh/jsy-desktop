using System.IO;
using Microsoft.Win32;

namespace Jsy.Desktop;

/// <summary>Whether Windows starts the application when the person signs in.</summary>
public enum StartWithWindowsState
{
    Off,
    On,
    /// <summary>The entry leads to another copy of the application, or to a drive that is missing. Turn it on again. After its folder was moved the application corrects the entry by itself.</summary>
    Elsewhere,
    /// <summary>The person turned it off in Windows itself, in the Task Manager or the settings.</summary>
    Refused
}

/// <summary>
/// Starts a portable application together with Windows, for the person who uses this computer and without administrator rights, and takes the entry out again.
/// What counts is what stands in Windows. So do not keep a copy of it in your settings, and never put the entry back by yourself: who took it out in Windows meant it.
/// An entry that is there follows the application when its folder was moved.
/// For the settings use <see cref="SettingsPage.StartsWithWindows(AppStarted, string)"/>.
/// </summary>
public sealed class StartWithWindows
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private readonly string name;

    /// <param name="name">The name that Windows shows in its list of such programs.</param>
    public StartWithWindows(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.name = name;
    }

    /// <summary>The program that starts. At first the one that runs.</summary>
    public string Program { get; init; } = Environment.ProcessPath ?? "";

    /// <summary>What it is started with. At first <see cref="AppStart.Quietly"/>, so an application with a sign beside the clock opens no window.</summary>
    public string Arguments { get; init; } = AppStart.Quietly;

    /// <summary>Where the entry leads now, or empty without one.</summary>
    public string Leads
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Run);
            // The entry is "program" --quietly.
            return key?.GetValue(name) is string words ? words.Split('"') is [_, var path, ..] ? path : words : "";
        }
    }

    public StartWithWindowsState State
    {
        get
        {
            string leads = Leads;
            if (leads.Length == 0) return StartWithWindowsState.Off;
            if (!leads.Equals(Program, StringComparison.OrdinalIgnoreCase)) return StartWithWindowsState.Elsewhere;
            using var key = Registry.CurrentUser.OpenSubKey(Approved);
            // Windows writes an odd number in front when the person turns an entry off, and the time behind it.
            return key?.GetValue(name) is byte[] { Length: > 0 } mark && (mark[0] & 1) == 1 ? StartWithWindowsState.Refused : StartWithWindowsState.On;
        }
    }

    /// <summary>Start it from the next sign-in on. An entry that leads elsewhere leads here afterwards. Call it only when the person asked for it, because it also takes back that they turned it off in Windows.</summary>
    public void TurnOn()
    {
        if (!File.Exists(Program)) throw new FileNotFoundException(Lang.Say("openWith.noProgram", Program));
        using (var key = Registry.CurrentUser.CreateSubKey(Run)) key.SetValue(name, $"\"{Program}\" {Arguments}".TrimEnd());
        Forget(Approved);
    }

    /// <summary>The folder of the application was moved. Only the path changes: what the program is started with stays, and so does a No of the person in Windows, which stands elsewhere.</summary>
    internal void Follow()
    {
        string leads = Leads;
        if (!MovedFolder.Left(leads)) return;
        using var key = Registry.CurrentUser.OpenSubKey(Run, true);
        if (key?.GetValue(name) is string words) key.SetValue(name, words.StartsWith('"') ? $"\"{Program}\"{words[(leads.Length + 2)..]}" : $"\"{Program}\" {Arguments}".TrimEnd());
    }

    /// <summary>Take the entry out. Nothing of it stays behind.</summary>
    public void TurnOff()
    {
        Forget(Run);
        Forget(Approved);
    }

    private void Forget(string place)
    {
        using var key = Registry.CurrentUser.OpenSubKey(place, true);
        key?.DeleteValue(name, false);
    }
}
