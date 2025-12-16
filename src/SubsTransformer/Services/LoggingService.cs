using Serilog;
using Serilog.Events;

namespace SubsTransformer.Services;

/// <summary>
/// Centralized logging service using Serilog
/// </summary>
public static class LoggingService
{
    private static bool _initialized;
    private static string _logPath = string.Empty;

    public static string LogPath => _logPath;

    /// <summary>
    /// Initializes the logging infrastructure
    /// </summary>
    public static void Initialize(bool verbose = false)
    {
        if (_initialized) return;

        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SubsTransformer",
            "logs");

        if (!Directory.Exists(logDirectory))
        {
            Directory.CreateDirectory(logDirectory);
        }

        _logPath = Path.Combine(logDirectory, "error.log");

        var config = new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? LogEventLevel.Debug : LogEventLevel.Information)
            .WriteTo.File(
                _logPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Message:lj}{NewLine}{Exception}");

        Log.Logger = config.CreateLogger();
        _initialized = true;
    }

    /// <summary>
    /// Logs an information message
    /// </summary>
    public static void Info(string message)
    {
        EnsureInitialized();
        Log.Information(message);
    }

    /// <summary>
    /// Logs a warning message
    /// </summary>
    public static void Warning(string message)
    {
        EnsureInitialized();
        Log.Warning(message);
    }

    /// <summary>
    /// Logs an error message
    /// </summary>
    public static void Error(string message, Exception? ex = null)
    {
        EnsureInitialized();
        if (ex != null)
            Log.Error(ex, message);
        else
            Log.Error(message);
    }

    /// <summary>
    /// Logs a debug message
    /// </summary>
    public static void Debug(string message)
    {
        EnsureInitialized();
        Log.Debug(message);
    }

    /// <summary>
    /// Closes and flushes the logger
    /// </summary>
    public static void Close()
    {
        Log.CloseAndFlush();
    }

    private static void EnsureInitialized()
    {
        if (!_initialized)
        {
            Initialize();
        }
    }
}
