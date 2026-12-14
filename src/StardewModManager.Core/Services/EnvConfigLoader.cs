namespace StardewModManager.Core.Services;

public sealed class EnvConfigLoader
{
    private readonly Dictionary<string, string> _fileValues;

    public EnvConfigLoader(string? explicitEnvFilePath = null)
    {
        _fileValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var envPath = !string.IsNullOrWhiteSpace(explicitEnvFilePath)
            ? explicitEnvFilePath
            : FindEnvFile();

        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            LoadFromFile(envPath);
        }
    }

    public string? GetValue(string key, string? defaultValue = null)
    {
        var fromProcess = Environment.GetEnvironmentVariable(key);
        if (!string.IsNullOrWhiteSpace(fromProcess))
            return fromProcess.Trim();

        if (_fileValues.TryGetValue(key, out var fromFile) && !string.IsNullOrWhiteSpace(fromFile))
            return fromFile;

        return defaultValue;
    }

    private void LoadFromFile(string filePath)
    {
        try
        {
            foreach (var rawLine in File.ReadAllLines(filePath))
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                    continue;

                var eqIndex = line.IndexOf('=');
                if (eqIndex <= 0)
                    continue;

                var key = line[..eqIndex].Trim();
                var value = line[(eqIndex + 1)..].Trim();

                if ((value.StartsWith('"') && value.EndsWith('"') && value.Length >= 2) ||
                    (value.StartsWith('\'') && value.EndsWith('\'') && value.Length >= 2))
                {
                    value = value[1..^1];
                }

                if (!string.IsNullOrEmpty(key))
                    _fileValues[key] = value;
            }
        }
        catch
        {
            // Bỏ qua nếu không đọc được tệp .env
        }
    }

    private static string? FindEnvFile()
    {
        var startDirs = new[]
        {
            Directory.GetCurrentDirectory(),
            AppContext.BaseDirectory
        };

        foreach (var startDir in startDirs)
        {
            if (string.IsNullOrWhiteSpace(startDir) || !Directory.Exists(startDir))
                continue;

            var dir = new DirectoryInfo(startDir);
            for (int depth = 0; depth < 7 && dir is not null; depth++)
            {
                var candidate = Path.Combine(dir.FullName, ".env");
                if (File.Exists(candidate))
                    return candidate;

                dir = dir.Parent;
            }
        }

        return null;
    }
}
