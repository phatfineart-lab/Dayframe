using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Dayframe;

public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Dayframe";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string command &&
               string.Equals(command, CommandForCurrentExecutable(), StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
            ?? throw new InvalidOperationException("The Windows startup settings could not be opened.");
        if (enabled) key.SetValue(ValueName, CommandForCurrentExecutable(), RegistryValueKind.String);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string CommandForCurrentExecutable() => $"\"{Environment.ProcessPath ?? throw new InvalidOperationException("Dayframe's executable path is unavailable.")}\"";

    /// <summary>True only for the real Dayframe.exe, so test hosts never register themselves at sign-in.</summary>
    public static bool IsDayframeExecutable =>
        string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "Dayframe.exe", StringComparison.OrdinalIgnoreCase);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyDarkTitleBar(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                var useDark = 1;
                _ = DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int));
            }
            catch { }
        };
    }
}
