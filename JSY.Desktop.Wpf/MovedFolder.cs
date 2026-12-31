using System.IO;

namespace Jsy.Desktop;

/// <summary>
/// A portable application can move to another folder, and what Windows keeps of it names its program with the whole path: the messages, the place in "Open with" and the start with Windows.
/// After a move such an entry leads to nothing, so it leads here again from the next start on. What the person turned on stays on, and what they turned off, here or in Windows, stays off.
/// </summary>
internal static class MovedFolder
{
    /// <summary>Correct the entries under the name of the application. One under another name belongs to whoever made it.</summary>
    public static void Follow(AppStarted app)
    {
        new WindowsMessages(app.Options.Name) { Folder = app.Data.Folder }.Follow();
        Jsy.Desktop.OpenWith.Follow(app.Options.Name, Environment.ProcessPath ?? "");
        new StartWithWindows(app.Options.Name).Follow();
    }

    /// <summary>
    /// The program was there and is not any more. While it is still there, this is a copy, and the entry belongs to the other one. Without its drive nobody knows, so then it stays too.
    /// The settings say where such an entry leads.
    /// </summary>
    public static bool Left(string program) =>
        program.Length > 0 && Path.IsPathFullyQualified(program) && !File.Exists(program) && Directory.Exists(Path.GetPathRoot(program));
}
