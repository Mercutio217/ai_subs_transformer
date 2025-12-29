using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command to configure application settings
/// </summary>
public class ConfigCommand : Command<ConfigCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandOption("--show")]
        [Description("Show current configuration")]
        public bool ShowConfig { get; set; }

        [CommandOption("--set-deepl-key <KEY>")]
        [Description("Set DeepL API key")]
        public string? DeepLKey { get; set; }

        [CommandOption("--set-mode <MODE>")]
        [Description("Set translation mode (deepl or local)")]
        public string? Mode { get; set; }

        [CommandOption("--set-lang <LANG>")]
        [Description("Set default source language")]
        public string? DefaultLang { get; set; }

        [CommandOption("--set-target <LANG>")]
        [Description("Set default target language")]
        public string? TargetLang { get; set; }
    }

    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            LoggingService.Initialize();
            var config = new ConfigurationService();

            // If specific options are provided, apply them
            if (HasSpecificOptions(settings))
            {
                ApplySettings(config, settings);
                ConsoleUI.Success("Configuration updated.");
                ShowCurrentConfig(config);
                return 0;
            }

            // Show config only
            if (settings.ShowConfig)
            {
                ShowCurrentConfig(config);
                return 0;
            }

            // Interactive configuration menu
            return RunInteractiveConfig(config);
        }
        catch (Exception ex)
        {
            LoggingService.Error("Configuration failed", ex);
            ConsoleUI.Error($"Configuration failed: {ex.Message}");
            return 1;
        }
    }

    private static bool HasSpecificOptions(Settings settings)
    {
        return !string.IsNullOrEmpty(settings.DeepLKey) ||
               !string.IsNullOrEmpty(settings.Mode) ||
               !string.IsNullOrEmpty(settings.DefaultLang) ||
               !string.IsNullOrEmpty(settings.TargetLang);
    }

    private static void ApplySettings(ConfigurationService config, Settings settings)
    {
        config.Update(s =>
        {
            if (!string.IsNullOrEmpty(settings.DeepLKey))
                s.DeepLApiKey = settings.DeepLKey;

            if (!string.IsNullOrEmpty(settings.Mode))
            {
                s.TranslationMode = settings.Mode.ToLowerInvariant() switch
                {
                    "local" or "llm" or "localllm" => TranslationMode.LocalLlm,
                    _ => TranslationMode.DeepL
                };
            }

            if (!string.IsNullOrEmpty(settings.DefaultLang))
                s.DefaultLanguage = settings.DefaultLang.ToLowerInvariant();

            if (!string.IsNullOrEmpty(settings.TargetLang))
                s.TargetLanguage = settings.TargetLang.ToLowerInvariant();
        });
    }

    private static int RunInteractiveConfig(ConfigurationService config)
    {
        ConsoleUI.ShowHeader();
        ConsoleUI.Rule("Configuration");

        while (true)
        {
            var choice = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Select an option to configure:")
                    .PageSize(10)
                    .AddChoices(
                        $"1. Default Source Language: {Markup.Escape($"[{config.Settings.DefaultLanguage}]")}",
                        $"2. Target Language: {Markup.Escape($"[{config.Settings.TargetLanguage}]")}",
                        $"3. Translation Mode: {Markup.Escape($"[{config.Settings.TranslationMode}]")}",
                        $"4. DeepL API Key: {Markup.Escape($"[{(string.IsNullOrEmpty(config.Settings.DeepLApiKey) ? "Not Set" : "********")}]")}",
                        $"5. Local LLM Endpoint: {Markup.Escape($"[{config.Settings.LocalLlmEndpoint}]")}",
                        $"6. Local LLM Model: {Markup.Escape($"[{config.Settings.LocalLlmModel}]")}",
                        $"7. MKVToolNix Path: {Markup.Escape($"[{config.Settings.MkvToolNixPath ?? "Auto-detect"}]")}",
                        "8. Test Configuration",
                        "9. Save & Exit",
                        "0. Exit without saving"));

            var option = choice[0];

            switch (option)
            {
                case '1':
                    config.Settings.DefaultLanguage = ConsoleUI.Prompt(
                        "Enter default source language code (e.g., en, pl, de):",
                        config.Settings.DefaultLanguage);
                    break;

                case '2':
                    config.Settings.TargetLanguage = ConsoleUI.Prompt(
                        "Enter target language code (e.g., pl, en, de):",
                        config.Settings.TargetLanguage);
                    break;

                case '3':
                    config.Settings.TranslationMode = AnsiConsole.Prompt(
                        new SelectionPrompt<TranslationMode>()
                            .Title("Select translation mode:")
                            .AddChoices(TranslationMode.DeepL, TranslationMode.LocalLlm));
                    break;

                case '4':
                    var key = ConsoleUI.PromptSecret("Enter DeepL API key:");
                    if (!string.IsNullOrEmpty(key))
                    {
                        config.Settings.DeepLApiKey = key;
                    }
                    break;

                case '5':
                    config.Settings.LocalLlmEndpoint = ConsoleUI.Prompt(
                        "Enter Local LLM endpoint URL:",
                        config.Settings.LocalLlmEndpoint);
                    break;

                case '6':
                    config.Settings.LocalLlmModel = ConsoleUI.Prompt(
                        "Enter Local LLM model name:",
                        config.Settings.LocalLlmModel);
                    break;

                case '7':
                    ConfigureMkvToolNix(config);
                    break;

                case '8':
                    TestConfiguration(config);
                    break;

                case '9':
                    config.Save();
                    ConsoleUI.Success($"Configuration saved to: {config.ConfigPath}");
                    return 0;

                case '0':
                    ConsoleUI.Warning("Exiting without saving changes.");
                    return 0;
            }

            AnsiConsole.WriteLine();
        }
    }

    private static void ConfigureMkvToolNix(ConfigurationService config)
    {
        var detected = ConfigurationService.FindMkvToolNix();

        if (detected != null)
        {
            ConsoleUI.Info($"Detected MKVToolNix at: {detected}");
            if (ConsoleUI.Confirm("Use detected path?"))
            {
                config.Settings.MkvToolNixPath = detected;
                return;
            }
        }

        var path = ConsoleUI.Prompt(
            "Enter MKVToolNix installation path (or leave empty for auto-detect):",
            config.Settings.MkvToolNixPath ?? "");

        config.Settings.MkvToolNixPath = string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static void TestConfiguration(ConfigurationService config)
    {
        ConsoleUI.Rule("Testing Configuration");

        // Test MKVToolNix
        var mkvService = new MkvToolNixService(config);
        if (mkvService.IsAvailable)
        {
            ConsoleUI.Success("MKVToolNix: Available");
        }
        else
        {
            ConsoleUI.Warning("MKVToolNix: Not found");
        }

        // Test Translation Service
        var factory = new TranslationServiceFactory(config);
        var translator = factory.Create();

        AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .Start($"Testing {translator.Name}...", ctx =>
            {
                var isAvailable = translator.IsAvailableAsync().GetAwaiter().GetResult();
                if (isAvailable)
                {
                    ConsoleUI.Success($"{translator.Name}: Available");
                }
                else
                {
                    ConsoleUI.Warning($"{translator.Name}: Not available");
                }
            });

        // Validate config
        var (isValid, errors) = config.Validate();
        if (!isValid)
        {
            ConsoleUI.Warning("Configuration issues:");
            foreach (var error in errors)
            {
                ConsoleUI.Error($"  - {error}");
            }
        }
        else
        {
            ConsoleUI.Success("Configuration is valid");
        }
    }

    private static void ShowCurrentConfig(ConfigurationService config)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Setting")
            .AddColumn("Value");

        table.AddRow("Config File", config.ConfigPath);
        table.AddRow("Default Language", config.Settings.DefaultLanguage);
        table.AddRow("Target Language", config.Settings.TargetLanguage);
        table.AddRow("Translation Mode", config.Settings.TranslationMode.ToString());
        table.AddRow("DeepL API Key", string.IsNullOrEmpty(config.Settings.DeepLApiKey) ? "[red]Not Set[/]" : "[green]Configured[/]");
        table.AddRow("Local LLM Endpoint", config.Settings.LocalLlmEndpoint);
        table.AddRow("Local LLM Model", config.Settings.LocalLlmModel);
        table.AddRow("MKVToolNix Path", config.Settings.MkvToolNixPath ?? "[dim]Auto-detect[/]");
        table.AddRow("Max Parallel Translations", config.Settings.MaxParallelTranslations.ToString());
        table.AddRow("Translation Cache", config.Settings.EnableTranslationCache ? "Enabled" : "Disabled");

        AnsiConsole.Write(table);
    }
}
