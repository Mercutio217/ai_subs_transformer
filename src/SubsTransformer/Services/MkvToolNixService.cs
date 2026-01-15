using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using SubsTransformer.Configuration;
using SubsTransformer.Models;

namespace SubsTransformer.Services;

/// <summary>
/// Service for extracting subtitles from MKV files using MKVToolNix
/// </summary>
public partial class MkvToolNixService
{
    private readonly ConfigurationService _config;
    private string? _mkvmergePath;
    private string? _mkvextractPath;

    [GeneratedRegex(@"Track ID (\d+): subtitles.*?language:(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex TrackInfoRegex();

    public MkvToolNixService(ConfigurationService config)
    {
        _config = config;
        InitializePaths();
    }

    private void InitializePaths()
    {
        var basePath = _config.Settings.MkvToolNixPath;

        if (string.IsNullOrEmpty(basePath))
        {
            basePath = ConfigurationService.FindMkvToolNix();
        }

        if (!string.IsNullOrEmpty(basePath))
        {
            var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var ext = isWindows ? ".exe" : "";

            _mkvmergePath = Path.Combine(basePath, $"mkvmerge{ext}");
            _mkvextractPath = Path.Combine(basePath, $"mkvextract{ext}");

            if (!File.Exists(_mkvmergePath))
                _mkvmergePath = null;
            if (!File.Exists(_mkvextractPath))
                _mkvextractPath = null;
        }
    }

    /// <summary>
    /// Checks if MKVToolNix is available
    /// </summary>
    public bool IsAvailable => _mkvmergePath != null && _mkvextractPath != null;

    /// <summary>
    /// Gets information about subtitle tracks in an MKV file
    /// </summary>
    public async Task<MediaFileInfo> GetMediaInfoAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
            throw new InvalidOperationException("MKVToolNix is not available. Please install it or configure the path.");

        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Media file not found: {filePath}");

        var result = new MediaFileInfo { FilePath = filePath };

        // Use mkvmerge -J for JSON output (faster parsing)
        var startInfo = new ProcessStartInfo
        {
            FileName = _mkvmergePath!,
            Arguments = $"-J \"{filePath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync(cancellationToken);
            LoggingService.Error($"mkvmerge failed: {error}");
            throw new InvalidOperationException($"Failed to analyze file: {error}");
        }

        // Parse JSON output
        try
        {
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;

            if (root.TryGetProperty("tracks", out var tracks))
            {
                foreach (var track in tracks.EnumerateArray())
                {
                    var type = track.GetProperty("type").GetString();
                    if (type != "subtitles") continue;

                    var subtitleTrack = new SubtitleTrack
                    {
                        TrackId = track.GetProperty("id").GetInt32()
                    };

                    if (track.TryGetProperty("codec", out var codec))
                        subtitleTrack.Codec = codec.GetString() ?? "unknown";

                    if (track.TryGetProperty("properties", out var props))
                    {
                        if (props.TryGetProperty("language", out var lang))
                            subtitleTrack.LanguageCode = lang.GetString();

                        if (props.TryGetProperty("language_ietf", out var langIetf))
                            subtitleTrack.Language = langIetf.GetString();

                        if (props.TryGetProperty("track_name", out var trackName))
                            subtitleTrack.TrackName = trackName.GetString();

                        if (props.TryGetProperty("default_track", out var defaultTrack))
                            subtitleTrack.IsDefault = defaultTrack.GetBoolean();

                        if (props.TryGetProperty("forced_track", out var forcedTrack))
                            subtitleTrack.IsForced = forcedTrack.GetBoolean();
                    }

                    // Convert language code to full name if not available
                    if (string.IsNullOrEmpty(subtitleTrack.Language) && !string.IsNullOrEmpty(subtitleTrack.LanguageCode))
                    {
                        subtitleTrack.Language = GetLanguageName(subtitleTrack.LanguageCode);
                    }

                    result.SubtitleTracks.Add(subtitleTrack);
                }
            }
        }
        catch (JsonException ex)
        {
            LoggingService.Error("Failed to parse mkvmerge JSON output", ex);
            throw new InvalidOperationException("Failed to parse media file information", ex);
        }

        return result;
    }

    /// <summary>
    /// Extracts a subtitle track from an MKV file
    /// </summary>
    public async Task<string> ExtractTrackAsync(string filePath, SubtitleTrack track, string? outputPath = null, CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
            throw new InvalidOperationException("MKVToolNix is not available. Please install it or configure the path.");

        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Media file not found: {filePath}");

        // Determine output path and extension based on codec
        var extension = GetExtensionForCodec(track.Codec);
        outputPath ??= Path.Combine(
            Path.GetDirectoryName(filePath) ?? ".",
            $"{Path.GetFileNameWithoutExtension(filePath)}.{track.LanguageCode ?? "und"}{extension}");

        var startInfo = new ProcessStartInfo
        {
            FileName = _mkvextractPath!,
            Arguments = $"tracks \"{filePath}\" {track.TrackId}:\"{outputPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync(cancellationToken);
            LoggingService.Error($"mkvextract failed: {error}");
            throw new InvalidOperationException($"Failed to extract subtitle track: {error}");
        }

        if (!File.Exists(outputPath))
        {
            throw new InvalidOperationException("Extraction completed but output file was not created");
        }

        LoggingService.Info($"Extracted track {track.TrackId} to {outputPath}");
        return outputPath;
    }

    /// <summary>
    /// Finds tracks matching a specific language
    /// </summary>
    public List<SubtitleTrack> FindTracksByLanguage(MediaFileInfo mediaInfo, string languageCode)
    {
        var normalizedCode = languageCode.ToLowerInvariant();

        return mediaInfo.SubtitleTracks
            .Where(t =>
                (t.LanguageCode?.ToLowerInvariant() == normalizedCode) ||
                (t.Language?.ToLowerInvariant().StartsWith(normalizedCode) ?? false) ||
                (t.LanguageCode?.ToLowerInvariant().StartsWith(normalizedCode) ?? false))
            .ToList();
    }

    private static string GetExtensionForCodec(string codec)
    {
        return codec.ToLowerInvariant() switch
        {
            "subrip" or "srt" or "s_text/utf8" => ".srt",
            "ass" or "ssa" or "s_text/ass" or "s_text/ssa" => ".ass",
            "pgs" or "hdmv_pgs_subtitle" or "s_hdmv/pgs" => ".sup",
            "vobsub" or "s_vobsub" or "dvd_subtitle" => ".sub",
            _ => ".srt"
        };
    }

    private static string GetLanguageName(string code)
    {
        return code.ToLowerInvariant() switch
        {
            "en" or "eng" => "English",
            "pl" or "pol" => "Polish",
            "de" or "ger" or "deu" => "German",
            "fr" or "fre" or "fra" => "French",
            "es" or "spa" => "Spanish",
            "it" or "ita" => "Italian",
            "pt" or "por" => "Portuguese",
            "ru" or "rus" => "Russian",
            "ja" or "jpn" => "Japanese",
            "ko" or "kor" => "Korean",
            "zh" or "chi" or "zho" => "Chinese",
            "ar" or "ara" => "Arabic",
            "nl" or "dut" or "nld" => "Dutch",
            "sv" or "swe" => "Swedish",
            "no" or "nor" => "Norwegian",
            "da" or "dan" => "Danish",
            "fi" or "fin" => "Finnish",
            "cs" or "cze" or "ces" => "Czech",
            "sk" or "slo" or "slk" => "Slovak",
            "hu" or "hun" => "Hungarian",
            "ro" or "rum" or "ron" => "Romanian",
            "bg" or "bul" => "Bulgarian",
            "hr" or "hrv" => "Croatian",
            "sr" or "srp" => "Serbian",
            "uk" or "ukr" => "Ukrainian",
            "el" or "gre" or "ell" => "Greek",
            "tr" or "tur" => "Turkish",
            "he" or "heb" => "Hebrew",
            "th" or "tha" => "Thai",
            "vi" or "vie" => "Vietnamese",
            "id" or "ind" => "Indonesian",
            "ms" or "may" or "msa" => "Malay",
            "und" => "Undetermined",
            _ => code.ToUpperInvariant()
        };
    }
}
