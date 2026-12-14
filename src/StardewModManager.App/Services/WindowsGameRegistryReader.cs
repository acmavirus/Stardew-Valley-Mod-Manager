using System.Runtime.Versioning;
using Microsoft.Win32;

namespace StardewModManager.App.Services;

public sealed class WindowsGameRegistryReader
{
    public (List<string> SteamRoots, List<string> GameFolders) ReadInstalledPaths()
    {
        if (!OperatingSystem.IsWindows())
            return (new List<string>(), new List<string>());

        return ReadWindowsRegistryPaths();
    }

    [SupportedOSPlatform("windows")]
    private static (List<string> SteamRoots, List<string> GameFolders) ReadWindowsRegistryPaths()
    {
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var gameFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddSteam(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path))
                steamRoots.Add(path.Replace('/', '\\').Trim());
        }

        void AddGame(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path))
                gameFolders.Add(path.Replace('/', '\\').Trim());
        }

        AddSteam(ReadRegistryValue(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"));
        AddSteam(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
        AddSteam(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"));

        AddGame(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 413150", "InstallLocation"));
        AddGame(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 413150", "InstallLocation"));

        AddGame(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\GOG.com\Games\1453375253", "path"));
        AddGame(ReadRegistryValue(Registry.LocalMachine, @"SOFTWARE\GOG.com\Games\1453375253", "path"));

        ScanUninstallRoot(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", AddGame);
        ScanUninstallRoot(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", AddGame);
        ScanUninstallRoot(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", AddGame);

        return (steamRoots.ToList(), gameFolders.ToList());
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadRegistryValue(RegistryKey root, string subKeyPath, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKeyPath);
            return key?.GetValue(valueName) as string;
        }
        catch
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static void ScanUninstallRoot(RegistryKey root, string uninstallPath, Action<string?> onFound)
    {
        try
        {
            using var uninstallKey = root.OpenSubKey(uninstallPath);
            if (uninstallKey is null)
                return;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                try
                {
                    using var appKey = uninstallKey.OpenSubKey(subKeyName);
                    var displayName = appKey?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(displayName) ||
                        !displayName.Contains("Stardew Valley", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var installLocation = appKey?.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrWhiteSpace(installLocation))
                        onFound(installLocation);
                }
                catch
                {
                    // Bỏ qua subkey không có quyền đọc
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc registry
        }
    }
}
