using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using SubsTransformer.Configuration;
using SubsTransformer.Services;
using SubsTransformer.UI;

namespace SubsTransformer.Commands;

/// <summary>
/// Command to extract subtitles from MKV files
/// </summary>
public class ExtractCommand : AsyncCommand<ExtractCommand.Settings>
{
    public class Settings : CommandSettings
    {
        [CommandArgument(0, "<FILE>")]
        [Description("Path to the MKV file")]
        public string FilePath { get; set; } = string.Empty;

        [CommandOption("-l|--lang <LANG>")]
        [Description("Language code to extract (e.g., 'en', 'eng', 'pl')")]
        public string? Language { get; set; }

        [CommandOption("-o|--output <PATH>")]
        [Description("Output file path")]
        public string? OutputPath { get; set; }

        [CommandOption("-t|--track <ID>")]
        [Description("Specific track ID to extract")]
        public int? TrackId { get; set; }

        [CommandOption("--list")]
        [Description("List available subtitle tracks without extracting")]
        public bool ListOnly { get; set; }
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
                ConsoleUI.Warning($"Expected .mkv file, got: {extension}");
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

            // List only mode
            if (settings.ListOnly)
            {
                ConsoleUI.Rule("Available Subtitle Tracks");
                ConsoleUI.ShowSubtitleTracks(mediaInfo);
                return 0;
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

            var outputPath = await ConsoleUI.WithStatusAsync("Extracting subtitles...", async ctx =>
            {
                return await mkvService.ExtractTrackAsync(settings.FilePath, selectedTrack, settings.OutputPath);
            });

            ConsoleUI.Success($"Subtitles extracted to: {outputPath}");
            return 0;
        }
        catch (Exception ex)
        {
            LoggingService.Error("Extraction failed", ex);
            ConsoleUI.Error($"Extraction failed: {ex.Message}");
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
