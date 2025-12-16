using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command for context menu integration (called when right-clicking a file)
/// </summary>
public class ContextCommand : AsyncCommand<ContextCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandArgument(0, "<FILE>")]
        [Description("Path to the file")]
        public string FilePath { get; set; } = string.Empty;

        [CommandOption("-a|--action <ACTION>")]
        [Description("Action to perform: extract, translate, or both")]
        public string? Action { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            LoggingService.Initialize();
            Console.Title = "SubsTransformer";

            ConsoleUI.ShowHeader();

            // Validate file
            if (!File.Exists(settings.FilePath))
            {
                ConsoleUI.Error($"File not found: {settings.FilePath}");
                ConsoleUI.WaitForKey();
                return 1;
            }

            ConsoleUI.ShowFileInfo(settings.FilePath, "Selected File");
            AnsiConsole.WriteLine();

            var extension = Path.GetExtension(settings.FilePath).ToLowerInvariant();
            var isMkv = extension == ".mkv";
            var isSubtitle = extension is ".srt" or ".ass" or ".ssa";

            // Determine action
            var action = settings.Action?.ToLowerInvariant();

            if (string.IsNullOrEmpty(action))
            {
                // Show action menu
                var choices = new List<string>();

                if (isMkv)
                {
                    choices.Add("Extract Subtitles");
                    choices.Add("Extract & Translate");
                }

                if (isSubtitle || isMkv)
                {
                    choices.Add("Translate");
                }

                choices.Add("Cancel");

                action = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("What would you like to do?")
                        .AddChoices(choices));
            }

            var result = action.ToLowerInvariant() switch
            {
                "extract subtitles" or "extract" => await ExtractAsync(settings.FilePath),
                "extract & translate" or "both" => await ExtractAndTranslateAsync(settings.FilePath),
                "translate" => await TranslateAsync(settings.FilePath),
                _ => 0
            };

            ConsoleUI.Rule();
            ConsoleUI.WaitForKey();
            return result;
        }
        catch (Exception ex)
        {
            LoggingService.Error("Context menu action failed", ex);
            ConsoleUI.Error($"Operation failed: {ex.Message}");
            ConsoleUI.WaitForKey();
            return 1;
        }
    }

    private static async Task<int> ExtractAsync(string filePath)
    {
        var config = new ConfigurationService();
        var mkvService = new MkvToolNixService(config);

        if (!mkvService.IsAvailable)
        {
            ConsoleUI.Error("MKVToolNix is not installed. Please install it from https://mkvtoolnix.download/");
            return 1;
        }

        ConsoleUI.Info("Analyzing media file...");

        var mediaInfo = await mkvService.GetMediaInfoAsync(filePath);

        if (!mediaInfo.HasSubtitles)
        {
            ConsoleUI.Warning("No subtitle tracks found in the file.");
            return 1;
        }

        ConsoleUI.ShowSubtitleTracks(mediaInfo);
        AnsiConsole.WriteLine();

        // Try to find preferred language track
        var defaultLang = config.Settings.DefaultLanguage;
        var matchingTracks = mkvService.FindTracksByLanguage(mediaInfo, defaultLang);

        var selectedTrack = matchingTracks.Count switch
        {
            1 => matchingTracks[0],
            > 1 => ConsoleUI.SelectSubtitleTrack(matchingTracks, $"Multiple {defaultLang} tracks found. Select one:"),
            _ => ConsoleUI.SelectSubtitleTrack(mediaInfo.SubtitleTracks, $"No {defaultLang} tracks found. Select a track:")
        };

        if (selectedTrack == null)
        {
            ConsoleUI.Error("No track selected.");
            return 1;
        }

        var outputPath = await ConsoleUI.WithStatusAsync("Extracting subtitles...", async ctx =>
        {
            return await mkvService.ExtractTrackAsync(filePath, selectedTrack);
        });

        ConsoleUI.Success($"Extracted to: {outputPath}");
        return 0;
    }

    private static async Task<int> TranslateAsync(string filePath)
    {
        var extension = Path.GetExtension(filePath).ToLowerInvariant();

        if (extension is not (".srt" or ".ass" or ".ssa"))
        {
            ConsoleUI.Error($"Cannot translate file type: {extension}");
            return 1;
        }

        var config = new ConfigurationService();
        var targetLanguage = config.Settings.TargetLanguage;

        // Validate translation setup
        var (isValid, errors) = config.Validate();
        if (!isValid)
        {
            foreach (var error in errors)
            {
                ConsoleUI.Error(error);
            }
            ConsoleUI.Info("Run 'sbtransformer config' to fix configuration issues.");
            return 1;
        }

        ConsoleUI.Info($"Target language: {targetLanguage}");
        ConsoleUI.Info($"Translation mode: {config.Settings.TranslationMode}");

        // Parse subtitle file
        var parser = new SubtitleParser();
        var subtitleFile = parser.Parse(filePath);

        ConsoleUI.Info($"Found {subtitleFile.Entries.Count} subtitle entries");

        // Get translation service
        var factory = new TranslationServiceFactory(config);
        var translator = await factory.GetAvailableServiceAsync();

        ConsoleUI.Info($"Using: {translator.Name}");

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
                var task = ctx.AddTask($"[blue]Translating[/]", maxValue: subtitleFile.Entries.Count);

                var progress = new Progress<int>(count => task.Value = count);

                await translator.TranslateSubtitleFileAsync(
                    subtitleFile,
                    targetLanguage,
                    progress: progress);

                task.Value = task.MaxValue;
            });

        // Save translated file
        var dir = Path.GetDirectoryName(filePath) ?? ".";
        var name = Path.GetFileNameWithoutExtension(filePath);
        var outputPath = Path.Combine(dir, $"{name}.{targetLanguage}{extension}");

        parser.Write(subtitleFile, outputPath, useTranslatedText: true);

        ConsoleUI.Success($"Translated to: {outputPath}");
        return 0;
    }

    private static async Task<int> ExtractAndTranslateAsync(string filePath)
    {
        // First extract
        var extractResult = await ExtractAsync(filePath);
        if (extractResult != 0)
            return extractResult;

        // Find the extracted subtitle file
        var config = new ConfigurationService();
        var dir = Path.GetDirectoryName(filePath) ?? ".";
        var baseName = Path.GetFileNameWithoutExtension(filePath);

        // Look for recently created subtitle files
        var subtitleFiles = Directory.GetFiles(dir, $"{baseName}*.srt")
            .Concat(Directory.GetFiles(dir, $"{baseName}*.ass"))
            .OrderByDescending(f => File.GetCreationTime(f))
            .ToList();

        if (subtitleFiles.Count == 0)
        {
            ConsoleUI.Error("Could not find extracted subtitle file.");
            return 1;
        }

        var subtitleFile = subtitleFiles[0];
        ConsoleUI.Rule();
        ConsoleUI.Info($"Now translating: {Path.GetFileName(subtitleFile)}");

        return await TranslateAsync(subtitleFile);
    }
}
