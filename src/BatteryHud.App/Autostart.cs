using Microsoft.Win32;

namespace BatteryHud.App;

public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ZaryadPrystroyiv";

    public static void Apply(bool enabled)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        if (k is null) return;
        if (enabled && Environment.ProcessPath is { } exe) k.SetValue(ValueName, $"\"{exe}\"");
        else k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
