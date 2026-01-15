using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command to install/uninstall context menu integration
/// </summary>
public class InstallCommand : Command<InstallCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandOption("-u|--uninstall")]
        [Description("Uninstall context menu integration")]
        public bool Uninstall { get; set; }

        [CommandOption("--check")]
        [Description("Check installation status")]
        public bool CheckOnly { get; set; }
    }

    private const string RegistryKeyBase = @"Software\Classes\SystemFileAssociations";
    private const string SubMenuName = "SubsTransformer";

    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            LoggingService.Initialize();

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                ConsoleUI.Error("Context menu integration is only available on Windows.");
                return 1;
            }

            if (settings.CheckOnly)
            {
                return CheckInstallation();
            }

            if (settings.Uninstall)
            {
                return UninstallContextMenu();
            }

            return InstallContextMenu();
        }
        catch (UnauthorizedAccessException)
        {
            ConsoleUI.Error("Access denied. This operation may require administrator privileges.");
            ConsoleUI.Info("Try running the terminal as Administrator.");
            return 1;
        }
        catch (Exception ex)
        {
            LoggingService.Error("Installation failed", ex);
            ConsoleUI.Error($"Installation failed: {ex.Message}");
            return 1;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int CheckInstallation()
    {
        ConsoleUI.Rule("Installation Status");

        var exePath = GetExecutablePath();
        ConsoleUI.Info($"Executable: {exePath}");

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Component")
            .AddColumn("Status");

        // Check .mkv registration
        var mkvInstalled = IsRegistered(".mkv");
        table.AddRow(".mkv Context Menu", mkvInstalled ? "[green]Installed[/]" : "[red]Not Installed[/]");

        // Check .srt registration
        var srtInstalled = IsRegistered(".srt");
        table.AddRow(".srt Context Menu", srtInstalled ? "[green]Installed[/]" : "[red]Not Installed[/]");

        // Check .ass registration
        var assInstalled = IsRegistered(".ass");
        table.AddRow(".ass Context Menu", assInstalled ? "[green]Installed[/]" : "[red]Not Installed[/]");

        // Check PATH
        var inPath = IsInPath();
        table.AddRow("In PATH", inPath ? "[green]Yes[/]" : "[yellow]No[/]");

        // Check configuration
        var config = new ConfigurationService();
        var hasApiKey = !string.IsNullOrEmpty(config.Settings.DeepLApiKey);
        table.AddRow("DeepL API Key", hasApiKey ? "[green]Configured[/]" : "[yellow]Not Set[/]");

        // Check MKVToolNix
        var mkvToolNix = new MkvToolNixService(config);
        table.AddRow("MKVToolNix", mkvToolNix.IsAvailable ? "[green]Available[/]" : "[yellow]Not Found[/]");

        AnsiConsole.Write(table);

        return 0;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int InstallContextMenu()
    {
        ConsoleUI.ShowHeader();
        ConsoleUI.Rule("Installing Context Menu");

        var exePath = GetExecutablePath();
        ConsoleUI.Info($"Executable path: {exePath}");

        if (!File.Exists(exePath))
        {
            ConsoleUI.Error($"Executable not found at: {exePath}");
            return 1;
        }

        // Install for each file type
        var extensions = new[] { ".mkv", ".srt", ".ass" };
        foreach (var ext in extensions)
        {
            RegisterContextMenu(ext, exePath);
            ConsoleUI.Success($"Registered context menu for {ext}");
        }

        // Prompt for configuration
        ConsoleUI.Rule("Configuration");

        var config = new ConfigurationService();

        if (string.IsNullOrEmpty(config.Settings.DeepLApiKey))
        {
            if (ConsoleUI.Confirm("Would you like to configure DeepL API key now?"))
            {
                var apiKey = ConsoleUI.PromptSecret("Enter your DeepL API key:");
                if (!string.IsNullOrEmpty(apiKey))
                {
                    config.Update(s => s.DeepLApiKey = apiKey);
                    ConsoleUI.Success("API key saved.");
                }
            }
        }

        // Check MKVToolNix
        var mkvPath = ConfigurationService.FindMkvToolNix();
        if (mkvPath != null)
        {
            ConsoleUI.Success($"Found MKVToolNix at: {mkvPath}");
            if (string.IsNullOrEmpty(config.Settings.MkvToolNixPath))
            {
                config.Update(s => s.MkvToolNixPath = mkvPath);
            }
        }
        else
        {
            ConsoleUI.Warning("MKVToolNix not found. Please install it from https://mkvtoolnix.download/");
        }

        ConsoleUI.Rule();
        ConsoleUI.Success("Installation complete!");
        ConsoleUI.Info("Right-click on .mkv, .srt, or .ass files to access SubsTransformer.");

        return 0;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int UninstallContextMenu()
    {
        ConsoleUI.Rule("Uninstalling Context Menu");

        var extensions = new[] { ".mkv", ".srt", ".ass" };
        foreach (var ext in extensions)
        {
            if (UnregisterContextMenu(ext))
            {
                ConsoleUI.Success($"Removed context menu for {ext}");
            }
            else
            {
                ConsoleUI.Info($"Context menu for {ext} was not registered");
            }
        }

        ConsoleUI.Success("Uninstallation complete.");
        return 0;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RegisterContextMenu(string extension, string exePath)
    {
        var keyPath = $@"{RegistryKeyBase}\{extension}\shell\{SubMenuName}";

        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        key?.SetValue("", "SubsTransformer");
        key?.SetValue("Icon", $"\"{exePath}\",0");

        using var commandKey = Registry.CurrentUser.CreateSubKey($@"{keyPath}\command");
        commandKey?.SetValue("", $"\"{exePath}\" context \"%1\"");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool UnregisterContextMenu(string extension)
    {
        var keyPath = $@"{RegistryKeyBase}\{extension}\shell\{SubMenuName}";

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool IsRegistered(string extension)
    {
        var keyPath = $@"{RegistryKeyBase}\{extension}\shell\{SubMenuName}";

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsInPath()
    {
        var exePath = GetExecutablePath();
        var exeDir = Path.GetDirectoryName(exePath);

        if (string.IsNullOrEmpty(exeDir))
            return false;

        var path = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
        return path.Split(Path.PathSeparator)
            .Any(p => string.Equals(p.TrimEnd(Path.DirectorySeparatorChar),
                                    exeDir.TrimEnd(Path.DirectorySeparatorChar),
                                    StringComparison.OrdinalIgnoreCase));
    }

    private static string GetExecutablePath()
    {
        if (Environment.ProcessPath != null)
            return Environment.ProcessPath;

        var exeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "sbtransformer.exe" : "sbtransformer";
        return Path.Combine(AppContext.BaseDirectory, exeName);
    }
}
