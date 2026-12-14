using System.Diagnostics;

namespace StardewModManager.Core.Services;

public sealed class GameLaunchTarget
{
    public string ExecutablePath { get; }
    public string GameFolderPath { get; }
    public bool IsSmapi { get; }

    public GameLaunchTarget(string executablePath, string gameFolderPath, bool isSmapi)
    {
        ExecutablePath = executablePath;
        GameFolderPath = gameFolderPath;
        IsSmapi = isSmapi;
    }
}

public sealed class GameLauncherService
{
    public GameLaunchTarget? ResolveLaunchTarget(
        string? modsFolderPath,
        IEnumerable<string>? fallbackGameFolders = null)
    {
        var candidates = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return;

            var normalized = Path.GetFullPath(dir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (seen.Add(normalized))
                candidates.Add(normalized);
        }

        if (!string.IsNullOrWhiteSpace(modsFolderPath))
        {
            var parent = Path.GetDirectoryName(
                modsFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            AddCandidate(parent);
            AddCandidate(modsFolderPath);
        }

        if (fallbackGameFolders is not null)
        {
            foreach (var dir in fallbackGameFolders)
                AddCandidate(dir);
        }

        var smapiNames = OperatingSystem.IsWindows()
            ? new[] { "StardewModdingAPI.exe", "StardewModdingAPI" }
            : new[] { "StardewModdingAPI", "StardewModdingAPI.exe" };

        var vanillaNames = OperatingSystem.IsWindows()
            ? new[] { "Stardew Valley.exe", "StardewValley" }
            : new[] { "StardewValley", "Stardew Valley.exe" };

        // Ưu tiên tìm SMAPI trước để nạp đầy đủ mod
        foreach (var dir in candidates)
        {
            foreach (var exeName in smapiNames)
            {
                var path = Path.Combine(dir, exeName);
                if (File.Exists(path))
                    return new GameLaunchTarget(path, dir, isSmapi: true);
            }
        }

        // Dự phòng bản gốc nếu chưa cài SMAPI
        foreach (var dir in candidates)
        {
            foreach (var exeName in vanillaNames)
            {
                var path = Path.Combine(dir, exeName);
                if (File.Exists(path))
                    return new GameLaunchTarget(path, dir, isSmapi: false);
            }
        }

        return null;
    }

    public void Launch(GameLaunchTarget target)
    {
        if (target is null)
            throw new ArgumentNullException(nameof(target));

        if (!File.Exists(target.ExecutablePath))
            throw new FileNotFoundException("Không tìm thấy tệp khởi chạy game.", target.ExecutablePath);

        if (OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { "-a", "Terminal", target.ExecutablePath },
                WorkingDirectory = target.GameFolderPath,
                UseShellExecute = false
            });
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = target.ExecutablePath,
            WorkingDirectory = target.GameFolderPath,
            UseShellExecute = OperatingSystem.IsWindows()
        });
    }
}
