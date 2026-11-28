using Microsoft.Win32;

namespace EdgeNotes.Services;

/// <summary>
/// "Start with Windows": adds or removes EdgeNotes in your user's startup list
/// (HKEY_CURRENT_USER\...\Run - the same list Task Manager's "Startup apps" shows).
/// No admin rights needed. Off by default.
/// </summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "EdgeNotes";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>If the app was moved, point the startup entry at its new location.</summary>
    public static void RefreshPathIfEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(ValueName) is string current && current != Command) SetEnabled(true);
    }
}
