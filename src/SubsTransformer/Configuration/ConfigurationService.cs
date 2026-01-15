using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SubsTransformer.Configuration;

/// <summary>
/// Service for loading and saving application configuration
/// </summary>
public class ConfigurationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _configPath;
    private AppSettings _settings;

    public AppSettings Settings => _settings;

    public ConfigurationService()
    {
        // Determine config directory based on OS
        string configDir;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            configDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SubsTransformer");
        }
        else
        {
            // Linux/macOS: use ~/.config/SubsTransformer
            var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            configDir = Path.Combine(configHome, "SubsTransformer");
        }

        var appDataPath = Path.Combine(configDir, "appsettings.json");
        var exeDirectory = AppContext.BaseDirectory;
        var localPath = Path.Combine(exeDirectory, "appsettings.json");

        // Prefer config directory if it exists, otherwise use local
        if (File.Exists(appDataPath))
        {
            _configPath = appDataPath;
        }
        else if (File.Exists(localPath))
        {
            _configPath = localPath;
        }
        else
        {
            // Default to config directory for new installations
            _configPath = appDataPath;
        }

        _settings = Load();
    }

    public ConfigurationService(string configPath)
    {
        _configPath = configPath;
        _settings = Load();
    }

    /// <summary>
    /// Gets the path to the configuration file
    /// </summary>
    public string ConfigPath => _configPath;

    /// <summary>
    /// Loads settings from the configuration file
    /// </summary>
    public AppSettings Load()
    {
        if (!File.Exists(_configPath))
        {
            _settings = new AppSettings();
            return _settings;
        }

        try
        {
            var json = File.ReadAllText(_configPath);
            _settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            return _settings;
        }
        catch
        {
            _settings = new AppSettings();
            return _settings;
        }
    }

    /// <summary>
    /// Saves the current settings to the configuration file
    /// </summary>
    public void Save()
    {
        var directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(_settings, JsonOptions);
        File.WriteAllText(_configPath, json);
    }

    /// <summary>
    /// Updates settings and saves to file
    /// </summary>
    public void Update(Action<AppSettings> updateAction)
    {
        updateAction(_settings);
        Save();
    }

    /// <summary>
    /// Validates the current configuration
    /// </summary>
    public (bool IsValid, List<string> Errors) Validate()
    {
        var errors = new List<string>();

        if (_settings.TranslationMode == TranslationMode.DeepL && string.IsNullOrWhiteSpace(_settings.DeepLApiKey))
        {
            errors.Add("DeepL API key is required when using DeepL translation mode.");
        }

        if (_settings.TranslationMode == TranslationMode.LocalLlm && string.IsNullOrWhiteSpace(_settings.LocalLlmEndpoint))
        {
            errors.Add("Local LLM endpoint is required when using Local LLM translation mode.");
        }

        return (errors.Count == 0, errors);
    }

    /// <summary>
    /// Tries to locate MKVToolNix on the system
    /// </summary>
    public static string? FindMkvToolNix()
    {
        var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var exeName = isWindows ? "mkvextract.exe" : "mkvextract";

        // Platform-specific common paths
        var commonPaths = isWindows
            ? new[]
            {
                @"C:\Program Files\MKVToolNix",
                @"C:\Program Files (x86)\MKVToolNix",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MKVToolNix")
            }
            : new[]
            {
                "/usr/bin",
                "/usr/local/bin",
                "/opt/mkvtoolnix",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin")
            };

        foreach (var dir in commonPaths)
        {
            var path = Path.Combine(dir, exeName);
            if (File.Exists(path))
            {
                return dir;
            }
        }

        // Check PATH environment variable
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var mkvextractPath = Path.Combine(dir, exeName);
            if (File.Exists(mkvextractPath))
            {
                return dir;
            }
        }

        return null;
    }

    /// <summary>
    /// Tries to locate FFmpeg on the system
    /// </summary>
    public static string? FindFfmpeg()
    {
        var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var exeName = isWindows ? "ffmpeg.exe" : "ffmpeg";

        // Platform-specific common paths
        var commonPaths = isWindows
            ? new[]
            {
                @"C:\ffmpeg\bin",
                @"C:\Program Files\ffmpeg\bin",
                @"C:\Program Files (x86)\ffmpeg\bin"
            }
            : new[]
            {
                "/usr/bin",
                "/usr/local/bin",
                "/opt/ffmpeg/bin",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin")
            };

        foreach (var dir in commonPaths)
        {
            var path = Path.Combine(dir, exeName);
            if (File.Exists(path))
            {
                return dir;
            }
        }

        // Check PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var ffmpegPath = Path.Combine(dir, exeName);
            if (File.Exists(ffmpegPath))
            {
                return dir;
            }
        }

        return null;
    }
}
