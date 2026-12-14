using System.Text.RegularExpressions;
using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed partial class ModsPathDetector
{
    private static readonly HashSet<string> SkippedScanFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows",
        "$Recycle.Bin",
        "$WinREAgent",
        "System Volume Information",
        "Recovery",
        "PerfLogs",
        "ProgramData",
        "AppData",
        "MSOCache",
        "Config.Msi",
        "Intel",
        "AMD",
        "NVIDIA",
        "node_modules",
        ".git",
        ".vs",
        "obj",
        "bin"
    };

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamLibraryPathRegex();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamInstallDirRegex();

    [GeneratedRegex(@"Mods go here:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SmapiLogModsPathRegex();

    public string? DetectDefaultModsFolder(
        IEnumerable<string>? extraSteamRoots = null,
        IEnumerable<string>? extraGameFolders = null,
        string? customSmapiLogPath = null)
    {
        var results = DetectQuick(extraSteamRoots, extraGameFolders, customSmapiLogPath);
        return results.FirstOrDefault(r => r.ModsFolderExists)?.ModsFolderPath;
    }

    public List<GameDetectionResult> DetectQuick(
        IEnumerable<string>? extraSteamRoots = null,
        IEnumerable<string>? extraGameFolders = null,
        string? customSmapiLogPath = null)
    {
        var found = new List<GameDetectionResult>();
        var seenGamePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddGameFolder(string? gameFolder, string source)
        {
            if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
                return;

            var normalizedGameDir = Path.GetFullPath(gameFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (!IsValidStardewGameFolder(normalizedGameDir))
                return;

            if (!seenGamePaths.Add(normalizedGameDir))
                return;

            var modsDir = Path.Combine(normalizedGameDir, "Mods");
            found.Add(new GameDetectionResult
            {
                GameFolderPath = normalizedGameDir,
                ModsFolderPath = modsDir,
                ModsFolderExists = Directory.Exists(modsDir),
                HasSmapi = HasSmapiExecutable(normalizedGameDir),
                Source = source
            });
        }

        void TryAddModsFolder(string? modsFolder, string source)
        {
            if (string.IsNullOrWhiteSpace(modsFolder) || !Directory.Exists(modsFolder))
                return;

            var normalizedMods = Path.GetFullPath(modsFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parentGameDir = Path.GetDirectoryName(normalizedMods);
            if (string.IsNullOrWhiteSpace(parentGameDir))
                return;

            if (!seenGamePaths.Add(parentGameDir))
                return;

            found.Add(new GameDetectionResult
            {
                GameFolderPath = parentGameDir,
                ModsFolderPath = normalizedMods,
                ModsFolderExists = true,
                HasSmapi = HasSmapiExecutable(parentGameDir),
                Source = source
            });
        }

        // 1. Đọc từ SMAPI-latest.txt (chính xác kể cả bản game cài ở thư mục tùy chỉnh)
        var smapiLogPath = customSmapiLogPath ?? GetDefaultSmapiLogPath();
        var modsFromLog = TryReadModsPathFromSmapiLog(smapiLogPath);
        TryAddModsFolder(modsFromLog, "SMAPI Log");

        // 2. Đường dẫn từ Windows Registry (Steam App 413150, GOG, Uninstall...)
        if (extraGameFolders is not null)
        {
            foreach (var dir in extraGameFolders)
            {
                TryAddGameFolder(dir, "Windows Registry");
            }
        }

        // 3. Quét Steam roots + libraryfolders.vdf + appmanifest_413150.acf (Windows / macOS / Linux)
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var homeDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (OperatingSystem.IsWindows())
        {
            steamRoots.Add(@"C:\Program Files (x86)\Steam");
            steamRoots.Add(@"C:\Program Files\Steam");
        }
        else if (OperatingSystem.IsMacOS() && !string.IsNullOrWhiteSpace(homeDir))
        {
            steamRoots.Add(Path.Combine(homeDir, "Library", "Application Support", "Steam"));
        }
        else if (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(homeDir))
        {
            steamRoots.Add(Path.Combine(homeDir, ".local", "share", "Steam"));
            steamRoots.Add(Path.Combine(homeDir, ".steam", "steam"));
            steamRoots.Add(Path.Combine(homeDir, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));
        }

        if (extraSteamRoots is not null)
        {
            foreach (var root in extraSteamRoots)
            {
                if (!string.IsNullOrWhiteSpace(root))
                    steamRoots.Add(root);
            }
        }

        foreach (var steamRoot in steamRoots)
        {
            foreach (var libraryPath in GetSteamLibraries(steamRoot))
            {
                var installDirName = TryReadSteamStardewInstallDir(libraryPath) ?? "Stardew Valley";
                var commonInstall = Path.Combine(libraryPath, "steamapps", "common", installDirName);
                var commonDefault = Path.Combine(libraryPath, "steamapps", "common", "Stardew Valley");

                if (OperatingSystem.IsMacOS())
                {
                    TryAddGameFolder(Path.Combine(commonInstall, "Contents", "MacOS"), "Steam (macOS)");
                    TryAddGameFolder(Path.Combine(commonDefault, "Contents", "MacOS"), "Steam (macOS)");
                }

                TryAddGameFolder(commonInstall, "Steam");
                TryAddGameFolder(commonDefault, "Steam");
            }
        }

        // 4. Các đường dẫn phổ biến theo từng hệ điều hành
        if (OperatingSystem.IsWindows())
        {
            foreach (var driveRoot in GetFixedDriveRoots())
            {
                TryAddGameFolder(Path.Combine(driveRoot, "Program Files (x86)", "Steam", "steamapps", "common", "Stardew Valley"), "Steam");
                TryAddGameFolder(Path.Combine(driveRoot, "Program Files", "Steam", "steamapps", "common", "Stardew Valley"), "Steam");
                TryAddGameFolder(Path.Combine(driveRoot, "SteamLibrary", "steamapps", "common", "Stardew Valley"), "Steam");
                TryAddGameFolder(Path.Combine(driveRoot, "Steam", "steamapps", "common", "Stardew Valley"), "Steam");
                TryAddGameFolder(Path.Combine(driveRoot, "Program Files (x86)", "GOG Galaxy", "Games", "Stardew Valley"), "GOG");
                TryAddGameFolder(Path.Combine(driveRoot, "GOG Games", "Stardew Valley"), "GOG");
                TryAddGameFolder(Path.Combine(driveRoot, "XboxGames", "Stardew Valley", "Content"), "Xbox / Game Pass");
                TryAddGameFolder(Path.Combine(driveRoot, "Games", "Stardew Valley"), "Thư mục Games");
                TryAddGameFolder(Path.Combine(driveRoot, "Game", "Stardew Valley"), "Thư mục Game");
                TryAddGameFolder(Path.Combine(driveRoot, "Stardew Valley"), "Thư mục gốc ổ đĩa");
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            TryAddGameFolder("/Applications/Stardew Valley.app/Contents/MacOS", "GOG / Applications (macOS)");
            if (!string.IsNullOrWhiteSpace(homeDir))
            {
                TryAddGameFolder(Path.Combine(homeDir, "Applications", "Stardew Valley.app", "Contents", "MacOS"), "Applications (macOS)");
                TryAddGameFolder(Path.Combine(homeDir, "GOG Games", "Stardew Valley", "Contents", "MacOS"), "GOG (macOS)");
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            if (!string.IsNullOrWhiteSpace(homeDir))
            {
                TryAddGameFolder(Path.Combine(homeDir, "GOG Games", "Stardew Valley", "game"), "GOG (Linux)");
                TryAddGameFolder(Path.Combine(homeDir, "Games", "Stardew Valley"), "Thư mục Games");
            }
            // Hỗ trợ thẻ nhớ microSD trên Steam Deck
            TryAddGameFolder("/run/media/mmcblk0p1/steamapps/common/Stardew Valley", "Steam Deck SD Card");
        }

        return found
            .OrderByDescending(r => r.ModsFolderExists)
            .ThenByDescending(r => r.HasSmapi)
            .ToList();
    }

    public Task<List<GameDetectionResult>> DeepScanDrivesAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default,
        IEnumerable<string>? customRoots = null,
        int maxDepth = 4)
    {
        return Task.Run(() =>
        {
            var results = new List<GameDetectionResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var scanRoots = customRoots is not null
                ? customRoots.Where(Directory.Exists).ToList()
                : BuildDefaultDeepScanRoots();

            foreach (var root in scanRoots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ScanDirectoryForGame(root, currentDepth: 0, maxDepth, results, seen, progress, cancellationToken);
            }

            return results
                .OrderByDescending(r => r.ModsFolderExists)
                .ThenByDescending(r => r.HasSmapi)
                .ToList();
        }, cancellationToken);
    }

    public static bool IsValidStardewGameFolder(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return false;

        return File.Exists(Path.Combine(directoryPath, "Stardew Valley.exe")) ||
               File.Exists(Path.Combine(directoryPath, "StardewModdingAPI.exe")) ||
               File.Exists(Path.Combine(directoryPath, "Stardew Valley.dll")) ||
               File.Exists(Path.Combine(directoryPath, "StardewModdingAPI")) ||
               File.Exists(Path.Combine(directoryPath, "StardewValley"));
    }

    public static bool HasSmapiExecutable(string directoryPath)
    {
        return File.Exists(Path.Combine(directoryPath, "StardewModdingAPI.exe")) ||
               File.Exists(Path.Combine(directoryPath, "StardewModdingAPI"));
    }

    public static string? TryReadModsPathFromSmapiLog(string? smapiLogFilePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(smapiLogFilePath) || !File.Exists(smapiLogFilePath))
                return null;

            // Chỉ đọc phần đầu tệp log (dòng "Mods go here:" luôn nằm trong 40 dòng đầu)
            using var reader = new StreamReader(smapiLogFilePath);
            for (int i = 0; i < 60 && !reader.EndOfStream; i++)
            {
                var line = reader.ReadLine();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var match = SmapiLogModsPathRegex().Match(line);
                if (match.Success && match.Groups.Count > 1)
                {
                    var path = match.Groups[1].Value.Trim().TrimEnd('.');
                    if (Directory.Exists(path))
                        return path;
                }
            }
        }
        catch
        {
            // Bỏ qua nếu log đang bị khóa hoặc không đọc được
        }

        return null;
    }

    private static string GetDefaultSmapiLogPath()
    {
        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "StardewValley", "ErrorLogs", "SMAPI-latest.txt");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".config", "StardewValley", "ErrorLogs", "SMAPI-latest.txt");
    }

    private static List<string> BuildDefaultDeepScanRoots()
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRoot(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && seen.Add(path))
                roots.Add(path);
        }

        // Ưu tiên thư mục cá nhân phổ biến trước (nhanh cho bản portable)
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        if (OperatingSystem.IsWindows())
        {
            foreach (var driveRoot in GetFixedDriveRoots())
                AddRoot(driveRoot);
        }
        else if (OperatingSystem.IsMacOS())
        {
            AddRoot("/Applications");
            AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Steam"));
        }
        else if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            AddRoot(Path.Combine(home, ".local", "share", "Steam"));
            AddRoot(Path.Combine(home, "Games"));
            AddRoot("/run/media");
        }

        return roots;
    }

    private static void ScanDirectoryForGame(
        string currentDir,
        int currentDepth,
        int maxDepth,
        List<GameDetectionResult> results,
        HashSet<string> seen,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (IsValidStardewGameFolder(currentDir))
        {
            var normalized = Path.GetFullPath(currentDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (seen.Add(normalized))
            {
                var modsDir = Path.Combine(normalized, "Mods");
                results.Add(new GameDetectionResult
                {
                    GameFolderPath = normalized,
                    ModsFolderPath = modsDir,
                    ModsFolderExists = Directory.Exists(modsDir),
                    HasSmapi = HasSmapiExecutable(normalized),
                    Source = "Quét ổ đĩa"
                });
            }
            return;
        }

        if (currentDepth >= maxDepth)
            return;

        if (currentDepth <= 2)
            progress?.Report(currentDir);

        IEnumerable<string> subDirs;
        try
        {
            subDirs = Directory.EnumerateDirectories(currentDir);
        }
        catch
        {
            return;
        }

        foreach (var subDir in subDirs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(subDir);
            if (string.IsNullOrWhiteSpace(name) || SkippedScanFolders.Contains(name))
                continue;

            // Bỏ qua thư mục ẩn hệ thống
            try
            {
                var attrs = File.GetAttributes(subDir);
                if ((attrs & FileAttributes.ReparsePoint) != 0 || (attrs & FileAttributes.System) != 0)
                    continue;
            }
            catch
            {
                continue;
            }

            ScanDirectoryForGame(subDir, currentDepth + 1, maxDepth, results, seen, progress, cancellationToken);
        }
    }

    private static IEnumerable<string> GetSteamLibraries(string steamRoot)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(steamRoot))
            libraries.Add(steamRoot);

        var vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdfPath))
        {
            try
            {
                var content = File.ReadAllText(vdfPath);
                foreach (Match match in SteamLibraryPathRegex().Matches(content))
                {
                    if (match.Groups.Count > 1)
                    {
                        var rawPath = match.Groups[1].Value.Replace(@"\\", @"\").Trim();
                        if (!string.IsNullOrWhiteSpace(rawPath) && Directory.Exists(rawPath))
                            libraries.Add(rawPath);
                    }
                }
            }
            catch
            {
                // Bỏ qua nếu không đọc được libraryfolders.vdf
            }
        }

        return libraries;
    }

    private static string? TryReadSteamStardewInstallDir(string steamLibraryPath)
    {
        var manifestPath = Path.Combine(steamLibraryPath, "steamapps", "appmanifest_413150.acf");
        if (!File.Exists(manifestPath))
            return null;

        try
        {
            var content = File.ReadAllText(manifestPath);
            var match = SteamInstallDirRegex().Match(content);
            if (match.Success && match.Groups.Count > 1)
                return match.Groups[1].Value.Trim();
        }
        catch
        {
            // Bỏ qua lỗi đọc manifest Steam
        }

        return null;
    }

    private static IEnumerable<string> GetFixedDriveRoots()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => d.RootDirectory.FullName)
                .ToList();
        }
        catch
        {
            return new[] { @"C:\", @"D:\", @"E:\", @"F:\" };
        }
    }
}
