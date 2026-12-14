using System.Diagnostics;
using System.Runtime.InteropServices;

namespace StardewModManager.App.Services;

public static class PlatformShellService
{
    public static void OpenFolder(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            throw new DirectoryNotFoundException($"Thư mục không còn tồn tại: {folderPath}");

        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{folderPath}\"",
                UseShellExecute = true
            });
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { folderPath },
                UseShellExecute = false
            });
        }
        else
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "xdg-open",
                ArgumentList = { folderPath },
                UseShellExecute = false
            });
        }
    }

    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { url },
                UseShellExecute = false
            });
        }
        else
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "xdg-open",
                ArgumentList = { url },
                UseShellExecute = false
            });
        }
    }

    public static async Task RunSmapiInstallerAsync(string installerScriptPath)
    {
        var workingDir = Path.GetDirectoryName(installerScriptPath) ?? Path.GetTempPath();

        Process? process;
        if (OperatingSystem.IsWindows())
        {
            process = Process.Start(new ProcessStartInfo
            {
                FileName = installerScriptPath,
                WorkingDirectory = workingDir,
                UseShellExecute = true
            });
        }
        else if (OperatingSystem.IsMacOS())
        {
            EnsureUnixExecutable(installerScriptPath);
            process = Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { "-a", "Terminal", installerScriptPath },
                WorkingDirectory = workingDir,
                UseShellExecute = false
            });
        }
        else
        {
            EnsureUnixExecutable(installerScriptPath);
            process = Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/bash",
                ArgumentList = { installerScriptPath },
                WorkingDirectory = workingDir,
                UseShellExecute = false
            });
        }

        if (process is not null)
        {
            using (process)
            {
                await process.WaitForExitAsync();
            }
        }
    }

    public static bool LaunchDownloadedInstaller(string installerPath)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("Không tìm thấy tệp cài đặt đã tải về.", installerPath);

        var ext = Path.GetExtension(installerPath).ToLowerInvariant();

        if (OperatingSystem.IsWindows())
        {
            if (ext == ".exe")
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = installerPath,
                    UseShellExecute = true
                });
                return true; // Đóng app hiện tại để trình cài đặt nâng cấp đè sạch sẽ
            }

            if (ext == ".msi")
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "msiexec.exe",
                    Arguments = $"/i \"{installerPath}\"",
                    UseShellExecute = true
                });
                return true;
            }

            OpenFolder(Path.GetDirectoryName(installerPath)!);
            return false;
        }

        if (OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { installerPath },
                UseShellExecute = false
            });
            return false;
        }

        if (OperatingSystem.IsLinux())
        {
            if (ext == ".appimage")
            {
                EnsureUnixExecutable(installerPath);
                OpenFolder(Path.GetDirectoryName(installerPath)!);
                return false;
            }

            OpenFolder(Path.GetDirectoryName(installerPath)!);
            return false;
        }

        OpenFolder(Path.GetDirectoryName(installerPath)!);
        return false;
    }

    public static void DeleteDirectorySafely(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            return;

        if (OperatingSystem.IsWindows())
        {
            if (TrySendToWindowsRecycleBin(folderPath))
                return;
        }
        else if (OperatingSystem.IsMacOS())
        {
            var trashDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".Trash");
            if (TryMoveToTrashFolder(folderPath, trashDir))
                return;
        }
        else if (OperatingSystem.IsLinux())
        {
            var trashFiles = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local", "share", "Trash", "files");
            if (TryMoveToTrashFolder(folderPath, trashFiles))
                return;
        }

        Directory.Delete(folderPath, recursive: true);
    }

    private static void EnsureUnixExecutable(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var mode = File.GetUnixFileMode(path);
                File.SetUnixFileMode(path, mode | UnixFileMode.UserExecute);
            }
        }
        catch
        {
            // Bỏ qua nếu hệ thống tệp không hỗ trợ chmod
        }
    }

    private static bool TryMoveToTrashFolder(string folderPath, string trashDir)
    {
        try
        {
            if (!Directory.Exists(trashDir))
                return false;

            var name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var dest = Path.Combine(trashDir, $"{name}_{DateTime.Now:yyyyMMddHHmmss}");
            Directory.Move(folderPath, dest);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT fileOp);

    private static bool TrySendToWindowsRecycleBin(string folderPath)
    {
        const uint FO_DELETE = 0x0003;
        const ushort FOF_ALLOWUNDO = 0x0040;
        const ushort FOF_NOCONFIRMATION = 0x0010;
        const ushort FOF_SILENT = 0x0004;

        try
        {
            var op = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = folderPath + "\0\0",
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT
            };
            return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }
        catch
        {
            return false;
        }
    }
}
