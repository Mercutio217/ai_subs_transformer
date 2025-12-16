using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command to translate subtitle files
/// </summary>
public class TranslateCommand : AsyncCommand<TranslateCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandArgument(0, "<FILE>")]
        [Description("Path to the subtitle file (.srt or .ass)")]
        public string FilePath { get; set; } = string.Empty;

        [CommandOption("-o|--output <PATH>")]
        [Description("Output file path (default: adds language code to filename)")]
        public string? OutputPath { get; set; }

        [CommandOption("-t|--target <LANG>")]
        [Description("Target language code (default: pl)")]
        public string? TargetLanguage { get; set; }

        [CommandOption("-s|--source <LANG>")]
        [Description("Source language code (auto-detect if not specified)")]
        public string? SourceLanguage { get; set; }

        [CommandOption("-m|--mode <MODE>")]
        [Description("Translation mode: deepl or local")]
        public string? Mode { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            LoggingService.Initialize();

            // Validate input file
            if (!File.Exists(settings.FilePath))
            {
                ConsoleUI.Error($"File not found: {settings.FilePath}");
                return 1;
            }

            var extension = Path.GetExtension(settings.FilePath).ToLowerInvariant();
            if (extension != ".srt" && extension != ".ass" && extension != ".ssa")
            {
                ConsoleUI.Error($"Unsupported format: {extension}. Supported: .srt, .ass, .ssa");
                return 1;
            }

            var config = new ConfigurationService();
            var targetLanguage = settings.TargetLanguage ?? config.Settings.TargetLanguage;

            // Determine translation mode
            var mode = settings.Mode?.ToLowerInvariant() switch
            {
                "local" or "llm" or "localllm" => TranslationMode.LocalLlm,
                "deepl" => TranslationMode.DeepL,
                _ => config.Settings.TranslationMode
            };

            // Validate configuration
            if (mode == TranslationMode.DeepL && string.IsNullOrEmpty(config.Settings.DeepLApiKey))
            {
                ConsoleUI.Error("DeepL API key is not configured.");
                ConsoleUI.Info("Run 'sbtransformer config' to set up your API key, or use --mode local for local LLM.");
                return 1;
            }

            ConsoleUI.Info($"Translating: {Path.GetFileName(settings.FilePath)}");
            ConsoleUI.Info($"Target language: {targetLanguage}");
            ConsoleUI.Info($"Translation mode: {mode}");

            // Parse subtitle file
            var parser = new SubtitleParser();
            var subtitleFile = await ConsoleUI.WithStatusAsync("Parsing subtitle file...", async ctx =>
            {
                await Task.Yield();
                return parser.Parse(settings.FilePath);
            });

            ConsoleUI.Info($"Found {subtitleFile.Entries.Count} subtitle entries");

            // Get translation service
            var factory = new TranslationServiceFactory(config);
            var translator = factory.Create(mode);

            // Check availability
            var isAvailable = await translator.IsAvailableAsync();
            if (!isAvailable)
            {
                ConsoleUI.Warning($"{translator.Name} is not available. Checking fallback...");
                translator = await factory.GetAvailableServiceAsync();
            }

            // Translate with progress
            await AnsiConsole.Progress()
                .AutoRefresh(true)
                .AutoClear(false)
                .HideCompleted(false)
                .Columns(
                    new TaskDescriptionColumn(),
                    new ProgressBarColumn(),
                    new PercentageColumn(),
                    new RemainingTimeColumn(),
                    new SpinnerColumn())
                .StartAsync(async ctx =>
                {
                    var task = ctx.AddTask($"[blue]Translating with {translator.Name}[/]", maxValue: subtitleFile.Entries.Count);

                    var progress = new Progress<int>(count =>
                    {
                        task.Value = count;
                    });

                    await translator.TranslateSubtitleFileAsync(
                        subtitleFile,
                        targetLanguage,
                        settings.SourceLanguage,
                        progress);

                    task.Value = task.MaxValue;
                });

            // Determine output path
            var outputPath = settings.OutputPath;
            if (string.IsNullOrEmpty(outputPath))
            {
                var dir = Path.GetDirectoryName(settings.FilePath) ?? ".";
                var name = Path.GetFileNameWithoutExtension(settings.FilePath);
                outputPath = Path.Combine(dir, $"{name}.{targetLanguage}{extension}");
            }

            // Write translated file
            await ConsoleUI.WithStatusAsync<bool>("Saving translated file...", async ctx =>
            {
                await Task.Yield();
                parser.Write(subtitleFile, outputPath, useTranslatedText: true);
                return true;
            });

            ConsoleUI.Success($"Translation complete: {outputPath}");
            return 0;
        }
        catch (Exception ex)
        {
            LoggingService.Error("Translation failed", ex);
            ConsoleUI.Error($"Translation failed: {ex.Message}");
            return 1;
        }
    }
}
