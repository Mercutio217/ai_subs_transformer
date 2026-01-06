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
        [CommandArgument(0, "[FILES...]")]
        [Description("Paths to the files")]
        public string[] FilePaths { get; set; } = Array.Empty<string>();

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

            // Handle multiple files
            if (settings.FilePaths.Length == 0)
            {
                ConsoleUI.Error("No files provided");
                ConsoleUI.WaitForKey();
                return 1;
            }

            if (settings.FilePaths.Length > 1)
            {
                return await ProcessMultipleFilesAsync(settings.FilePaths, settings.Action, cancellationToken);
            }

            // Single file - original logic
            return await ProcessSingleFileAsync(settings.FilePaths[0], settings.Action, cancellationToken);
        }
        catch (Exception ex)
        {
            LoggingService.Error("Context menu action failed", ex);
            ConsoleUI.Error($"Operation failed: {ex.Message}");
            ConsoleUI.WaitForKey();
            return 1;
        }
    }

    private static async Task<int> ProcessSingleFileAsync(string filePath, string? action, CancellationToken cancellationToken)
    {
        // Validate file
        if (!File.Exists(filePath))
        {
            ConsoleUI.Error($"File not found: {filePath}");
            ConsoleUI.WaitForKey();
            return 1;
        }

        ConsoleUI.ShowFileInfo(filePath, "Selected File");
        AnsiConsole.WriteLine();

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        var isMkv = extension == ".mkv";
        var isSubtitle = extension is ".srt" or ".ass" or ".ssa";

        // Determine action
        action = action?.ToLowerInvariant();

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

        var result = action switch
        {
            "extract subtitles" or "extract" => await ExtractAsync(filePath),
            "extract & translate" or "both" => await ExtractAndTranslateAsync(filePath),
            "translate" => await TranslateAsync(filePath),
            _ => 0
        };

        ConsoleUI.Rule();
        ConsoleUI.WaitForKey();
        return result;
    }

    private static async Task<int> ProcessMultipleFilesAsync(string[] filePaths, string? action, CancellationToken cancellationToken)
    {
        // Validate all files
        var validFiles = new List<string>();
        foreach (var filePath in filePaths)
        {
            if (!File.Exists(filePath))
            {
                ConsoleUI.Warning($"File not found, skipping: {filePath}");
            }
            else
            {
                validFiles.Add(filePath);
            }
        }

        if (validFiles.Count == 0)
        {
            ConsoleUI.Error("No valid files found");
            ConsoleUI.WaitForKey();
            return 1;
        }

        ConsoleUI.Info($"Processing {validFiles.Count} files");
        AnsiConsole.WriteLine();

        // If action not specified, ask user
        action = action?.ToLowerInvariant();
        if (string.IsNullOrEmpty(action))
        {
            // Determine which actions are available based on file types
            var hasMkvFiles = validFiles.Any(f => Path.GetExtension(f).Equals(".mkv", StringComparison.OrdinalIgnoreCase));
            var hasSubtitleFiles = validFiles.Any(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".srt" or ".ass" or ".ssa";
            });

            var choices = new List<string>();

            if (hasMkvFiles)
            {
                choices.Add("Extract Subtitles");
                choices.Add("Extract & Translate");
            }

            if (hasSubtitleFiles || hasMkvFiles)
            {
                choices.Add("Translate");
            }

            choices.Add("Cancel");

            action = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("What would you like to do?")
                    .AddChoices(choices));
        }

        if (action == "cancel")
        {
            ConsoleUI.Rule();
            ConsoleUI.WaitForKey();
            return 0;
        }

        var successCount = 0;
        var failureCount = 0;

        // Process each file
        foreach (var filePath in validFiles)
        {
            try
            {
                ConsoleUI.Rule();
                ConsoleUI.Info($"Processing: {Path.GetFileName(filePath)}");

                var result = action switch
                {
                    "translate" => await TranslateAsync(filePath),
                    "extract subtitles" or "extract" => await ExtractAsync(filePath),
                    "extract & translate" or "both" => await ExtractAndTranslateAsync(filePath),
                    _ => 1
                };

                if (result == 0)
                    successCount++;
                else
                    failureCount++;
            }
            catch (Exception ex)
            {
                LoggingService.Error($"Failed to process {filePath}", ex);
                ConsoleUI.Error($"Failed to process {Path.GetFileName(filePath)}: {ex.Message}");
                failureCount++;
            }
        }

        ConsoleUI.Rule();
        AnsiConsole.WriteLine();
        ConsoleUI.Info($"Batch processing complete: {successCount} succeeded, {failureCount} failed");
        ConsoleUI.WaitForKey();

        return failureCount == 0 ? 0 : 1;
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

        var extractedSubtitleFile = subtitleFiles[0];
        ConsoleUI.Rule();
        ConsoleUI.Info($"Now translating: {Path.GetFileName(extractedSubtitleFile)}");

        var translateResult = await TranslateAsync(extractedSubtitleFile);
        
        if (translateResult == 0)
        {
            // Translation succeeded, now rename and cleanup
            try
            {
                var extension = Path.GetExtension(extractedSubtitleFile).ToLowerInvariant();
                var targetLanguage = config.Settings.TargetLanguage;
                
                // The translated file will be named: originalname.languagecode.ext
                // (e.g., movie.en.srt or movie.eng.srt depending on config)
                var translatedFile = Path.Combine(dir, $"{baseName}.{targetLanguage}{extension}");
                
                if (File.Exists(translatedFile))
                {
                    // Rename translated file to match movie name
                    var finalPath = Path.Combine(dir, $"{baseName}{extension}");
                    
                    // If a file with the final name already exists, overwrite it after confirmation
                    if (File.Exists(finalPath))
                    {
                        ConsoleUI.Warning($"File already exists: {Path.GetFileName(finalPath)}");
                        if (ConsoleUI.Confirm("Overwrite?", defaultValue: false))
                        {
                            File.Delete(finalPath);
                        }
                        else
                        {
                            ConsoleUI.Info($"Keeping translated file as: {Path.GetFileName(translatedFile)}");
                            return 0;
                        }
                    }
                    
                    File.Move(translatedFile, finalPath, overwrite: true);
                    ConsoleUI.Success($"Subtitle renamed to: {Path.GetFileName(finalPath)}");
                    
                    // Delete the original extracted file
                    if (File.Exists(extractedSubtitleFile))
                    {
                        File.Delete(extractedSubtitleFile);
                        ConsoleUI.Info($"Removed original extracted file");
                    }
                }
            }
            catch (Exception ex)
            {
                ConsoleUI.Warning($"Could not rename/cleanup files: {ex.Message}");
                LoggingService.Warning("File rename/cleanup failed", ex);
            }
        }
        
        return translateResult;
    }
}
