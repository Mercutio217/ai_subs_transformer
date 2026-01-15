using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command to extract and translate subtitles from MKV files
/// </summary>
public class ExtractTranslateCommand : AsyncCommand<ExtractTranslateCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandArgument(0, "<FILE>")]
        [Description("Path to the MKV file")]
        public string FilePath { get; set; } = string.Empty;

        [CommandOption("-l|--lang <LANG>")]
        [Description("Language code to extract (e.g., 'en', 'eng', 'pl')")]
        public string? Language { get; set; }

        [CommandOption("-t|--track <ID>")]
        [Description("Specific track ID to extract")]
        public int? TrackId { get; set; }

        [CommandOption("--target <LANG>")]
        [Description("Target language code for translation (default: pl)")]
        public string? TargetLanguage { get; set; }

        [CommandOption("--source <LANG>")]
        [Description("Source language code for translation (auto-detect if not specified)")]
        public string? SourceLanguage { get; set; }

        [CommandOption("--mode <MODE>")]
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
            if (extension != ".mkv")
            {
                ConsoleUI.Error($"Expected .mkv file, got: {extension}");
                return 1;
            }

            var config = new ConfigurationService();
            var mkvService = new MkvToolNixService(config);

            if (!mkvService.IsAvailable)
            {
                ConsoleUI.Error("MKVToolNix is not installed or not found. Please install it from https://mkvtoolnix.download/");
                ConsoleUI.Info("Or configure the path using: sbtransformer config");
                return 1;
            }

            // Get media info
            ConsoleUI.Info($"Analyzing: {Markup.Escape(Path.GetFileName(settings.FilePath))}");

            var mediaInfo = await ConsoleUI.WithStatusAsync("Scanning media file...", async ctx =>
            {
                return await mkvService.GetMediaInfoAsync(settings.FilePath);
            });

            if (!mediaInfo.HasSubtitles)
            {
                ConsoleUI.Warning("No subtitle tracks found in the file.");
                return 1;
            }

            // Select track
            var selectedTrack = await SelectTrackAsync(settings, mkvService, mediaInfo, config);

            if (selectedTrack == null)
            {
                ConsoleUI.Error("No track selected or found.");
                return 1;
            }

            // Extract track
            ConsoleUI.Info($"Extracting track {selectedTrack.TrackId}: {Markup.Escape(selectedTrack.DisplayName)}");

            var extractedSubPath = await ConsoleUI.WithStatusAsync("Extracting subtitles...", async ctx =>
            {
                return await mkvService.ExtractTrackAsync(settings.FilePath, selectedTrack, null);
            });

            ConsoleUI.Success($"Subtitles extracted to: {extractedSubPath}");

            // Translate extracted subtitles
            var targetLanguage = settings.TargetLanguage ?? config.Settings.TargetLanguage;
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

            ConsoleUI.Info($"Translating: {Path.GetFileName(extractedSubPath)}");
            ConsoleUI.Info($"Target language: {targetLanguage}");
            ConsoleUI.Info($"Translation mode: {mode}");

            // Parse subtitle file
            var parser = new SubtitleParser();
            var subtitleFile = await ConsoleUI.WithStatusAsync("Parsing subtitle file...", async ctx =>
            {
                await Task.Yield();
                return parser.Parse(extractedSubPath);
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

            // Determine output path (same as original mkv, but with target language code)
            var dir = Path.GetDirectoryName(settings.FilePath) ?? ".";
            var name = Path.GetFileNameWithoutExtension(settings.FilePath);
            var translatedSubPath = Path.Combine(dir, $"{name}.{targetLanguage}{Path.GetExtension(extractedSubPath)}");

            // Write translated file
            await ConsoleUI.WithStatusAsync<bool>("Saving translated file...", async ctx =>
            {
                await Task.Yield();
                parser.Write(subtitleFile, translatedSubPath, useTranslatedText: true);
                return true;
            });

            // Cleanup: remove extracted subs and rename translated to original name
            File.Delete(extractedSubPath);
            var finalSubPath = Path.Combine(dir, $"{name}{Path.GetExtension(extractedSubPath)}");
            File.Move(translatedSubPath, finalSubPath);

            ConsoleUI.Success($"Translation complete: {finalSubPath}");
            return 0;
        }
        catch (Exception ex)
        {
            LoggingService.Error("Extract/Translate failed", ex);
            ConsoleUI.Error($"Extract/Translate failed: {ex.Message}");
            return 1;
        }
    }

    private static async Task<Models.SubtitleTrack?> SelectTrackAsync(
        Settings settings,
        MkvToolNixService mkvService,
        Models.MediaFileInfo mediaInfo,
        ConfigurationService config)
    {
        // If specific track ID is provided
        if (settings.TrackId.HasValue)
        {
            var track = mediaInfo.SubtitleTracks.FirstOrDefault(t => t.TrackId == settings.TrackId.Value);
            if (track == null)
            {
                ConsoleUI.Error($"Track ID {settings.TrackId} not found.");
                ConsoleUI.ShowSubtitleTracks(mediaInfo);
            }
            return track;
        }

        // If language is specified
        var language = settings.Language ?? config.Settings.DefaultLanguage;
        var matchingTracks = mkvService.FindTracksByLanguage(mediaInfo, language);

        if (matchingTracks.Count == 1)
        {
            return matchingTracks[0];
        }

        if (matchingTracks.Count > 1)
        {
            ConsoleUI.Info($"Multiple {language} tracks found:");
            return ConsoleUI.SelectSubtitleTrack(matchingTracks, "Select the track to extract");
        }

        // No matching tracks found
        ConsoleUI.Warning($"No '{language}' subtitle tracks found.");
        ConsoleUI.Rule("Available Tracks");
        ConsoleUI.ShowSubtitleTracks(mediaInfo);

        return ConsoleUI.SelectSubtitleTrack(mediaInfo.SubtitleTracks, "Select a track to extract");
    }
}
