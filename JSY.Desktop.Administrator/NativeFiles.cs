using System.Runtime.InteropServices;
using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("windows")]
// Every library that this assembly calls belongs to Windows, so none is ever looked for beside the program.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Jsy.Desktop;

/// <summary>
/// Keeps libraries out that somebody put beside the program. Windows looks there first, so a file with the right name in the folder of downloads would run with everything that the program may do.
/// An application with <c>AppStart.Run</c> and a helper with <see cref="AdministratorProgram.Serve(string[], Func{byte[], AdministratorWork, CancellationToken, Task{byte[]}}, TimeSpan?)"/> have this already.
/// </summary>
public static partial class NativeFiles
{
    private const uint OnlyWindows = 0x800;
    private static int done;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDefaultDllDirectories(uint folders);

    /// <summary>
    /// From here on this process finds libraries by name only in the folder of Windows. What it asks for by a whole path, as .NET does, it still gets.
    /// Call it first of all in a program that uses neither of the two.
    /// </summary>
    public static void OnlyFromWindows()
    {
        if (Interlocked.Exchange(ref done, 1) == 0) SetDefaultDllDirectories(OnlyWindows);
    }
}
