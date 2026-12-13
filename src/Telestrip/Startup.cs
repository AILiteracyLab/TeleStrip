using System.IO;
using Microsoft.Win32;

namespace Telestrip;

/// <summary>The "start when I sign in" entry Setup writes (same key and /startup flag as Popper's installer).</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Telestrip";

    /// <summary>True when running from the folder Setup installed to.</summary>
    public static bool Installed
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return key?.GetValue("InstallLocation") is string dir &&
                   string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Telestrip") is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Telestrip", $"\"{Environment.ProcessPath}\" /startup");
            else key.DeleteValue("Telestrip", throwOnMissingValue: false);
        }
    }
}
