using Microsoft.Win32;
using System.Windows.Forms;

namespace OpenCool;

internal static class StartupHelper
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "OpenCool";

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) is not null;
    }

    public static void Set(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, true)
            ?? throw new InvalidOperationException("Cannot open the Run registry key.");
        if (enabled)
            key.SetValue(ValueName, $"\"{Application.ExecutablePath}\"");
        else
            key.DeleteValue(ValueName, false);
    }
}
