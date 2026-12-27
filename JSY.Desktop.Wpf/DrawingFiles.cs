using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;

// Every library that this assembly calls belongs to Windows, so none is ever looked for beside the program.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Jsy.Desktop;

/// <summary>Lets WPF work after <see cref="NativeFiles.OnlyFromWindows"/>.</summary>
internal static class DrawingFiles
{
    /// <summary>
    /// The part of WPF that draws needs another file from beside itself, and Windows does not look there any more. Loaded from its own folder it gets that, and WPF finds it ready.
    /// When it is nowhere, WPF looks in its own way.
    /// </summary>
    public static void Load()
    {
        const string name = "wpfgfx_cor3.dll";
        // In a program that is one file, WPF itself has no place. The others say where its files are.
        string folders = $"{Path.GetDirectoryName(typeof(Visual).Module.FullyQualifiedName)};{AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES")};{AppContext.BaseDirectory}";
        foreach (string folder in folders.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Path.Combine(folder, name) is var file && File.Exists(file)
                && NativeLibrary.TryLoad(file, typeof(DrawingFiles).Assembly, DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32, out _)) return;
    }
}
