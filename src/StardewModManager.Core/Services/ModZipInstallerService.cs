using System.IO.Compression;
using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed class ModZipInstallerService
{
    private readonly ManifestParser _manifestParser;
    private readonly XnbToContentPackConverter _xnbConverter;

    public ModZipInstallerService(
        ManifestParser? manifestParser = null,
        XnbToContentPackConverter? xnbConverter = null)
    {
        _manifestParser = manifestParser ?? new ManifestParser();
        _xnbConverter = xnbConverter ?? new XnbToContentPackConverter();
    }

    public ModInstallResult InstallFromZip(
        string zipFilePath,
        string modsRootPath,
        Func<string, bool>? confirmOverwrite = null,
        Func<int, bool>? confirmConvertXnb = null)
    {
        if (string.IsNullOrWhiteSpace(zipFilePath) || !File.Exists(zipFilePath))
        {
            return new ModInstallResult
            {
                Status = ModInstallStatus.Failed,
                Message = "Tệp .zip không tồn tại."
            };
        }

        if (!string.Equals(Path.GetExtension(zipFilePath), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            return new ModInstallResult
            {
                Status = ModInstallStatus.Failed,
                Message = "Hiện tại chỉ hỗ trợ cài đặt mod từ định dạng tệp .zip."
            };
        }

        if (string.IsNullOrWhiteSpace(modsRootPath) || !Directory.Exists(modsRootPath))
        {
            return new ModInstallResult
            {
                Status = ModInstallStatus.Failed,
                Message = "Thư mục Mods không tồn tại. Vui lòng chọn thư mục Mods hợp lệ trước."
            };
        }

        var stagingDir = Path.Combine(Path.GetTempPath(), "SVModManager_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(stagingDir);
            ExtractZipSafely(zipFilePath, stagingDir);

            // Kiểm tra xem có tệp manifest.json nào bên trong gói nén không
            var allManifests = FindAllManifestFiles(stagingDir);
            if (allManifests.Count == 0)
            {
                // Kiểm tra xem đây có phải bộ cài đặt SMAPI (Mod Loader) thay vì mod thường không
                var smapiBat = FindSmapiWindowsInstallerBat(stagingDir);
                if (smapiBat is not null)
                {
                    var persistentInstallerDir = Path.Combine(Path.GetTempPath(), "SVModManager_SMAPI_Installer");
                    TryDeleteDirectory(persistentInstallerDir);
                    CopyDirectory(stagingDir, persistentInstallerDir);

                    var relativeBat = Path.GetRelativePath(stagingDir, smapiBat);
                    var targetBat = Path.Combine(persistentInstallerDir, relativeBat);

                    return new ModInstallResult
                    {
                        Status = ModInstallStatus.SmapiInstallerDetected,
                        SmapiInstallerBatPath = targetBat,
                        Message = "Đây là bộ cài đặt SMAPI (Mod Loader), không phải mod thường chép vào thư mục Mods."
                    };
                }

                var xnbFiles = FindAllXnbFiles(stagingDir);
                if (xnbFiles.Count > 0)
                {
                    if (confirmConvertXnb is null)
                    {
                        return new ModInstallResult
                        {
                            Status = ModInstallStatus.Failed,
                            Message = $"Phát hiện mod dạng XNB cũ ({xnbFiles.Count} tệp .xnb, không có manifest.json). SMAPI không tải mod XNB trong thư mục Mods. Hãy tải phiên bản Content Patcher (CP) của mod này trên Nexus Mods để cài và bật/tắt an toàn."
                        };
                    }

                    if (!confirmConvertXnb(xnbFiles.Count))
                    {
                        return new ModInstallResult
                        {
                            Status = ModInstallStatus.Skipped,
                            Message = $"Đã bỏ qua chuyển đổi tệp XNB \"{Path.GetFileName(zipFilePath)}\"."
                        };
                    }

                    var convertedStagingDir = Path.Combine(
                        Path.GetTempPath(),
                        "SVModManager_XnbCP_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        var conversion = _xnbConverter.ConvertStagingToContentPack(
                            stagingDir,
                            Path.GetFileName(zipFilePath),
                            convertedStagingDir);

                        var installRes = InstallFolderIntoMods(
                            convertedStagingDir,
                            conversion.PackFolderName,
                            modsRootPath,
                            modCount: 1,
                            confirmOverwrite);

                        if (installRes.Status is ModInstallStatus.Installed or ModInstallStatus.Overwritten)
                        {
                            var dupNote = conversion.SkippedDuplicateCount > 0
                                ? $" (bỏ qua {conversion.SkippedDuplicateCount} bản trùng)"
                                : string.Empty;
                            installRes.Message =
                                $"Đã tự động chuyển đổi XNB → Content Patcher \"{conversion.ModDisplayName}\" ({conversion.ConvertedAssetCount} tài nguyên{dupNote}).";
                        }

                        return installRes;
                    }
                    finally
                    {
                        TryDeleteDirectory(convertedStagingDir);
                    }
                }

                return new ModInstallResult
                {
                    Status = ModInstallStatus.Failed,
                    Message = "Không tìm thấy manifest.json trong tệp .zip. Đây có thể không phải mod SMAPI hợp lệ."
                };
            }

            // Trường hợp 1: manifest.json nằm trực tiếp ở thư mục gốc của file .zip
            var rootManifest = FindDirectManifestFile(stagingDir);
            if (rootManifest is not null)
            {
                var (manifest, _) = _manifestParser.ParseFile(rootManifest);
                var rawFolderName = !string.IsNullOrWhiteSpace(manifest?.Name)
                    ? manifest.Name
                    : Path.GetFileNameWithoutExtension(zipFilePath);
                var safeFolderName = SanitizeFolderName(rawFolderName);

                return InstallFolderIntoMods(
                    stagingDir,
                    safeFolderName,
                    modsRootPath,
                    allManifests.Count,
                    confirmOverwrite);
            }

            // Trường hợp 2: Có 1 thư mục bao ngoài tên là "Mods" (thói quen đóng gói phổ biến trên Nexus)
            var inspectRoot = stagingDir;
            var topDirs = GetMeaningfulSubdirectories(stagingDir);
            if (topDirs.Count == 1 &&
                string.Equals(Path.GetFileName(topDirs[0]), "Mods", StringComparison.OrdinalIgnoreCase) &&
                FindDirectManifestFile(topDirs[0]) is null)
            {
                inspectRoot = topDirs[0];
                topDirs = GetMeaningfulSubdirectories(inspectRoot);
            }

            var candidateDirs = topDirs
                .Where(dir => FindAllManifestFiles(dir).Count > 0)
                .ToList();

            if (candidateDirs.Count == 0)
            {
                return new ModInstallResult
                {
                    Status = ModInstallStatus.Failed,
                    Message = "Cấu trúc thư mục bên trong tệp .zip không hợp lệ."
                };
            }

            var installedFolders = new List<string>();
            var overwrittenAny = false;
            var skippedCount = 0;
            var totalModsInstalled = 0;

            foreach (var candidateDir in candidateDirs)
            {
                var folderName = SanitizeFolderName(Path.GetFileName(candidateDir));
                var modCountInDir = FindAllManifestFiles(candidateDir).Count;

                var singleResult = InstallFolderIntoMods(
                    candidateDir,
                    folderName,
                    modsRootPath,
                    modCountInDir,
                    confirmOverwrite);

                if (singleResult.Status == ModInstallStatus.Failed)
                    return singleResult;

                if (singleResult.Status == ModInstallStatus.Skipped)
                {
                    skippedCount++;
                    continue;
                }

                if (singleResult.Status == ModInstallStatus.Overwritten)
                    overwrittenAny = true;

                installedFolders.AddRange(singleResult.InstalledFolders);
                totalModsInstalled += singleResult.InstalledModCount;
            }

            if (installedFolders.Count == 0 && skippedCount > 0)
            {
                return new ModInstallResult
                {
                    Status = ModInstallStatus.Skipped,
                    Message = "Đã bỏ qua cài đặt do thư mục mod đã tồn tại."
                };
            }

            return new ModInstallResult
            {
                Status = overwrittenAny ? ModInstallStatus.Overwritten : ModInstallStatus.Installed,
                InstalledFolders = installedFolders,
                InstalledModCount = totalModsInstalled,
                Message = overwrittenAny
                    ? $"Đã cập nhật/ghi đè {totalModsInstalled} mod từ \"{Path.GetFileName(zipFilePath)}\"."
                    : $"Đã cài đặt {totalModsInstalled} mod từ \"{Path.GetFileName(zipFilePath)}\"."
            };
        }
        catch (InvalidDataException)
        {
            return new ModInstallResult
            {
                Status = ModInstallStatus.Failed,
                Message = "Tệp .zip bị hỏng hoặc không đúng định dạng nén chuẩn."
            };
        }
        catch (Exception ex)
        {
            return new ModInstallResult
            {
                Status = ModInstallStatus.Failed,
                Message = $"Không thể cài đặt từ tệp .zip: {ex.Message}"
            };
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }
    }

    private static ModInstallResult InstallFolderIntoMods(
        string sourceDir,
        string targetFolderName,
        string modsRootPath,
        int modCount,
        Func<string, bool>? confirmOverwrite)
    {
        var enabledDest = Path.Combine(modsRootPath, targetFolderName);
        var disabledDest = Path.Combine(modsRootPath, "." + targetFolderName);

        var enabledExists = Directory.Exists(enabledDest);
        var disabledExists = Directory.Exists(disabledDest);
        var wasOverwritten = false;

        if (enabledExists || disabledExists)
        {
            var shouldOverwrite = confirmOverwrite?.Invoke(targetFolderName) ?? false;
            if (!shouldOverwrite)
            {
                return new ModInstallResult
                {
                    Status = ModInstallStatus.Skipped,
                    Message = $"Đã bỏ qua \"{targetFolderName}\" vì đã tồn tại."
                };
            }

            if (enabledExists)
                Directory.Delete(enabledDest, recursive: true);
            if (disabledExists)
                Directory.Delete(disabledDest, recursive: true);

            wasOverwritten = true;
        }

        CopyDirectory(sourceDir, enabledDest);

        return new ModInstallResult
        {
            Status = wasOverwritten ? ModInstallStatus.Overwritten : ModInstallStatus.Installed,
            InstalledFolders = new List<string> { enabledDest },
            InstalledModCount = modCount,
            Message = wasOverwritten
                ? $"Đã ghi đè mod \"{targetFolderName}\"."
                : $"Đã cài đặt mod \"{targetFolderName}\"."
        };
    }

    private static void ExtractZipSafely(string zipFilePath, string destinationDir)
    {
        var normalizedDestRoot = Path.GetFullPath(destinationDir);
        if (!normalizedDestRoot.EndsWith(Path.DirectorySeparatorChar))
            normalizedDestRoot += Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipFilePath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName))
                continue;

            var normalizedEntryName = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            if (normalizedEntryName.StartsWith("__MACOSX" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalizedEntryName, "__MACOSX", StringComparison.OrdinalIgnoreCase))
                continue;

            var targetPath = Path.GetFullPath(Path.Combine(destinationDir, normalizedEntryName));

            // Bảo vệ chống Zip Slip (Path Traversal)
            if (!targetPath.StartsWith(normalizedDestRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Tệp nén chứa đường dẫn không an toàn: {entry.FullName}");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDir))
                Directory.CreateDirectory(targetDir);

            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    private static List<string> GetMeaningfulSubdirectories(string rootDir)
    {
        return Directory.EnumerateDirectories(rootDir)
            .Where(d => !string.Equals(Path.GetFileName(d), "__MACOSX", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static string? FindDirectManifestFile(string directory)
    {
        return Directory.EnumerateFiles(directory)
            .FirstOrDefault(f => string.Equals(Path.GetFileName(f), "manifest.json", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> FindAllManifestFiles(string directory)
    {
        return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => string.Equals(Path.GetFileName(f), "manifest.json", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static string? FindSmapiWindowsInstallerBat(string directory)
    {
        var preferredName = OperatingSystem.IsMacOS()
            ? "install on macOS.command"
            : OperatingSystem.IsLinux()
                ? "install on Linux.sh"
                : "install on Windows.bat";

        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).ToList();
        return files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), preferredName, StringComparison.OrdinalIgnoreCase))
            ?? files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "install on Windows.bat", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> FindAllXnbFiles(string directory)
    {
        return Directory.EnumerateFiles(directory, "*.xnb", SearchOption.AllDirectories).ToList();
    }

    private static string SanitizeFolderName(string rawName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var cleaned = new string(rawName.Trim().TrimStart('.')
            .Select(ch => invalidChars.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? "StardewMod" : cleaned;
    }

    private static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);

        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var destFile = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: true);
        }

        foreach (var subDir in Directory.EnumerateDirectories(sourceDir))
        {
            var name = Path.GetFileName(subDir);
            if (string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase))
                continue;

            CopyDirectory(subDir, Path.Combine(destinationDir, name));
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Bỏ qua lỗi dọn thư mục tạm
        }
    }
}
