using System.Diagnostics;

namespace StardewModManager.Core.Services;

public sealed record GameLaunchTarget(
    string ExecutablePath,
    string GameFolderPath,
    bool IsSmapi);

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
            // Thông thường Mods nằm trực tiếp bên trong thư mục game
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

        // Ưu tiên tìm SMAPI (StardewModdingAPI.exe) trước để tải đầy đủ mod
        foreach (var dir in candidates)
        {
            var smapiExe = Path.Combine(dir, "StardewModdingAPI.exe");
            if (File.Exists(smapiExe))
                return new GameLaunchTarget(smapiExe, dir, IsSmapi: true);
        }

        // Dự phòng bản gốc Stardew Valley.exe nếu chưa cài SMAPI
        foreach (var dir in candidates)
        {
            var vanillaExe = Path.Combine(dir, "Stardew Valley.exe");
            if (File.Exists(vanillaExe))
                return new GameLaunchTarget(vanillaExe, dir, IsSmapi: false);
        }

        return null;
    }

    public void Launch(GameLaunchTarget target)
    {
        if (target is null)
            throw new ArgumentNullException(nameof(target));

        if (!File.Exists(target.ExecutablePath))
            throw new FileNotFoundException("Không tìm thấy tệp khởi chạy game.", target.ExecutablePath);

        Process.Start(new ProcessStartInfo
        {
            FileName = target.ExecutablePath,
            WorkingDirectory = target.GameFolderPath,
            UseShellExecute = true
        });
    }
}
