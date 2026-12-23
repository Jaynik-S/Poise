using System.Security;
using Microsoft.Win32;

namespace Poise;

internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Poise";

    internal static string BuildCommand(string executablePath) => $"\"{executablePath}\" --tray";

    internal static bool HasTrayArg(string[]? args) =>
        args is { Length: > 0 } && args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));

    internal static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return !string.IsNullOrWhiteSpace(key?.GetValue(ValueName) as string);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or ObjectDisposedException)
        {
            return false;
        }
    }

    internal static bool SetEnabled(bool enabled, string? executablePath = null)
    {
        try
        {
            if (enabled)
            {
                executablePath ??= Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(executablePath)) return false;
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                if (key == null) return false;
                key.SetValue(ValueName, BuildCommand(executablePath), RegistryValueKind.String);
                return true;
            }

            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true))
            {
                key?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or ObjectDisposedException)
        {
            return false;
        }
    }
}
