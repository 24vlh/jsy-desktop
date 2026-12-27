using System.Runtime.InteropServices;
using Microsoft.Win32;

/// <summary>Change the light, dark and contrast settings of the current user, then put them back.</summary>
internal sealed class WindowsTheme : IDisposable
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int GetContrast = 0x42, SetContrast = 0x43, On = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrast
    {
        public int Size, Flags;
        public IntPtr Scheme;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfo(int action, int size, ref HighContrast value, int notify);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr key, string area, int flags, int wait, out IntPtr result);

    private readonly object? light;
    private readonly bool contrast;

    public WindowsTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        light = key?.GetValue("AppsUseLightTheme");
        contrast = (Read().Flags & On) != 0;
    }

    private static HighContrast Read()
    {
        var value = new HighContrast { Size = Marshal.SizeOf<HighContrast>() };
        if (!SystemParametersInfo(GetContrast, value.Size, ref value, 0)) throw new System.ComponentModel.Win32Exception();
        return value;
    }

    public void Dark(bool on) => Store(on ? 0 : 1);

    public static bool IsDark => Registry.GetValue(@"HKEY_CURRENT_USER\" + Personalize, "AppsUseLightTheme", 1) is 0;

    private static void Store(object? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Personalize);
        if (value is null) key.DeleteValue("AppsUseLightTheme", false);
        else key.SetValue("AppsUseLightTheme", value, RegistryValueKind.DWord);
        SendMessageTimeout(0xffff, 0x1a, 0, "ImmersiveColorSet", 2, 1000, out _);
    }

    public void Contrast(bool on)
    {
        var value = Read();
        value.Flags = on ? value.Flags | On : value.Flags & ~On;
        // The messages wait for this thread too, so another one has to send them.
        Task.Run(() => SystemParametersInfo(SetContrast, value.Size, ref value, 3));
    }

    public void Dispose()
    {
        if (((Read().Flags & On) != 0) != contrast)
        {
            var value = Read();
            value.Flags = contrast ? value.Flags | On : value.Flags & ~On;
            SystemParametersInfo(SetContrast, value.Size, ref value, 3);
        }
        Store(light);
    }
}
