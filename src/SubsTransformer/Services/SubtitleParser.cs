using System.Text;
using System.Text.RegularExpressions;
using SubsTransformer.Models;

namespace SubsTransformer.Services;

/// <summary>
/// Service for parsing and writing subtitle files (SRT and ASS formats)
/// </summary>
public partial class SubtitleParser
{
    // SRT timestamp regex: 00:00:00,000 --> 00:00:00,000
    [GeneratedRegex(@"(\d{2}):(\d{2}):(\d{2}),(\d{3})\s*-->\s*(\d{2}):(\d{2}):(\d{2}),(\d{3})")]
    private static partial Regex SrtTimestampRegex();

    // ASS dialogue regex: Dialogue: 0,0:00:00.00,0:00:00.00,Style,Actor,0,0,0,,Text
    [GeneratedRegex(@"^Dialogue:\s*\d+,(\d+):(\d{2}):(\d{2})\.(\d{2}),(\d+):(\d{2}):(\d{2})\.(\d{2}),([^,]*),([^,]*),\d+,\d+,\d+,([^,]*),(.*)$")]
    private static partial Regex AssDialogueRegex();

    /// <summary>
    /// Parses a subtitle file and returns a SubtitleFile object
    /// </summary>
    public SubtitleFile Parse(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Subtitle file not found: {filePath}");

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        var format = extension switch
        {
            ".srt" => SubtitleFormat.Srt,
            ".ass" or ".ssa" => SubtitleFormat.Ass,
            _ => SubtitleFormat.Unknown
        };

        // If format is unknown, try to detect it from content
        if (format == SubtitleFormat.Unknown)
        {
            format = DetectFormatFromContent(filePath);
        }
        // For SRT files, also check content to see if it's actually ASS format
        else if (format == SubtitleFormat.Srt)
        {
            var detectedFormat = DetectFormatFromContent(filePath);
            if (detectedFormat == SubtitleFormat.Ass)
            {
                format = SubtitleFormat.Ass;
            }
        }

        return format switch
        {
            SubtitleFormat.Srt => ParseSrt(filePath),
            SubtitleFormat.Ass => ParseAss(filePath),
            _ => throw new NotSupportedException($"Unsupported subtitle format: {extension}")
        };
    }

    /// <summary>
    /// Detects the subtitle format by examining file content
    /// </summary>
    private SubtitleFormat DetectFormatFromContent(string filePath)
    {
        try
        {
            var content = File.ReadAllText(filePath, DetectEncoding(filePath));
            
            // Check for ASS/SSA markers
            if (content.Contains("[Script Info]", StringComparison.OrdinalIgnoreCase) ||
                content.Contains("[V4+ Styles]", StringComparison.OrdinalIgnoreCase) ||
                content.Contains("[V4 Styles]", StringComparison.OrdinalIgnoreCase) ||
                content.Contains("[Events]", StringComparison.OrdinalIgnoreCase))
            {
                return SubtitleFormat.Ass;
            }

            // Check for SRT markers
            if (content.Contains("-->"))
            {
                return SubtitleFormat.Srt;
            }

            return SubtitleFormat.Unknown;
        }
        catch
        {
            return SubtitleFormat.Unknown;
        }
    }

    /// <summary>
    /// Parses an SRT subtitle file
    /// </summary>
    private SubtitleFile ParseSrt(string filePath)
    {
        var subtitleFile = new SubtitleFile
        {
            FilePath = filePath,
            Format = SubtitleFormat.Srt
        };

        var content = File.ReadAllText(filePath, DetectEncoding(filePath));
        var blocks = content.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var block in blocks)
        {
            var lines = block.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            if (lines.Length < 2) continue;

            // Find the timestamp line
            var timestampLineIndex = -1;
            for (int i = 0; i < Math.Min(lines.Length, 3); i++)
            {
                if (SrtTimestampRegex().IsMatch(lines[i]))
                {
                    timestampLineIndex = i;
                    break;
                }
            }

            if (timestampLineIndex < 0) continue;

            var match = SrtTimestampRegex().Match(lines[timestampLineIndex]);
            if (!match.Success) continue;

            var entry = new SubtitleEntry
            {
                Index = timestampLineIndex > 0 && int.TryParse(lines[0].Trim(), out var idx) ? idx : subtitleFile.Entries.Count + 1,
                StartTime = new TimeSpan(0,
                    int.Parse(match.Groups[1].Value),
                    int.Parse(match.Groups[2].Value),
                    int.Parse(match.Groups[3].Value),
                    int.Parse(match.Groups[4].Value)),
                EndTime = new TimeSpan(0,
                    int.Parse(match.Groups[5].Value),
                    int.Parse(match.Groups[6].Value),
                    int.Parse(match.Groups[7].Value),
                    int.Parse(match.Groups[8].Value)),
                Text = string.Join("\n", lines.Skip(timestampLineIndex + 1).Where(l => !string.IsNullOrWhiteSpace(l)))
            };

            subtitleFile.Entries.Add(entry);
        }

        return subtitleFile;
    }

    /// <summary>
    /// Parses an ASS/SSA subtitle file
    /// </summary>
    private SubtitleFile ParseAss(string filePath)
    {
        var subtitleFile = new SubtitleFile
        {
            FilePath = filePath,
            Format = SubtitleFormat.Ass
        };

        var lines = File.ReadAllLines(filePath, DetectEncoding(filePath));
        var headerBuilder = new StringBuilder();
        var stylesBuilder = new StringBuilder();
        var inEvents = false;
        var inStyles = false;
        var index = 1;

        foreach (var line in lines)
        {
            if (line.StartsWith("[Events]", StringComparison.OrdinalIgnoreCase))
            {
                inEvents = true;
                inStyles = false;
                continue;
            }

            if (line.StartsWith("[V4+ Styles]", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("[V4 Styles]", StringComparison.OrdinalIgnoreCase))
            {
                inStyles = true;
                inEvents = false;
                stylesBuilder.AppendLine(line);
                continue;
            }

            if (line.StartsWith("[", StringComparison.OrdinalIgnoreCase))
            {
                inEvents = false;
                inStyles = false;

                if (!line.StartsWith("[Script Info]", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            if (inStyles)
            {
                stylesBuilder.AppendLine(line);
                continue;
            }

            if (!inEvents)
            {
                headerBuilder.AppendLine(line);
                continue;
            }

            var match = AssDialogueRegex().Match(line);
            if (!match.Success) continue;

            var entry = new SubtitleEntry
            {
                Index = index++,
                StartTime = new TimeSpan(0,
                    int.Parse(match.Groups[1].Value),
                    int.Parse(match.Groups[2].Value),
                    int.Parse(match.Groups[3].Value),
                    int.Parse(match.Groups[4].Value) * 10),
                EndTime = new TimeSpan(0,
                    int.Parse(match.Groups[5].Value),
                    int.Parse(match.Groups[6].Value),
                    int.Parse(match.Groups[7].Value),
                    int.Parse(match.Groups[8].Value) * 10),
                Style = match.Groups[9].Value,
                Actor = match.Groups[10].Value,
                Text = match.Groups[12].Value.Replace("\\N", "\n").Replace("\\n", "\n")
            };

            subtitleFile.Entries.Add(entry);
        }

        subtitleFile.AssHeader = headerBuilder.ToString();
        subtitleFile.AssStyles = stylesBuilder.ToString();

        return subtitleFile;
    }

    /// <summary>
    /// Writes a SubtitleFile to disk
    /// </summary>
    public void Write(SubtitleFile subtitleFile, string outputPath, bool useTranslatedText = true)
    {
        var format = Path.GetExtension(outputPath).ToLowerInvariant() switch
        {
            ".srt" => SubtitleFormat.Srt,
            ".ass" or ".ssa" => SubtitleFormat.Ass,
            _ => subtitleFile.Format
        };

        switch (format)
        {
            case SubtitleFormat.Srt:
                WriteSrt(subtitleFile, outputPath, useTranslatedText);
                break;
            case SubtitleFormat.Ass:
                WriteAss(subtitleFile, outputPath, useTranslatedText);
                break;
            default:
                throw new NotSupportedException($"Cannot write to format: {format}");
        }
    }

    /// <summary>
    /// Writes an SRT subtitle file
    /// </summary>
    private void WriteSrt(SubtitleFile subtitleFile, string outputPath, bool useTranslatedText)
    {
        var sb = new StringBuilder();
        var index = 1;

        foreach (var entry in subtitleFile.Entries)
        {
            var text = useTranslatedText && !string.IsNullOrEmpty(entry.TranslatedText)
                ? entry.TranslatedText
                : entry.Text;

            sb.AppendLine(index.ToString());
            sb.AppendLine($"{FormatSrtTimestamp(entry.StartTime)} --> {FormatSrtTimestamp(entry.EndTime)}");
            sb.AppendLine(text);
            sb.AppendLine();

            index++;
        }

        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(true));
    }

    /// <summary>
    /// Writes an ASS subtitle file
    /// </summary>
    private void WriteAss(SubtitleFile subtitleFile, string outputPath, bool useTranslatedText)
    {
        var sb = new StringBuilder();

        // Write header
        if (!string.IsNullOrEmpty(subtitleFile.AssHeader))
        {
            sb.Append(subtitleFile.AssHeader);
        }
        else
        {
            sb.AppendLine("[Script Info]");
            sb.AppendLine("ScriptType: v4.00+");
            sb.AppendLine("PlayResX: 1920");
            sb.AppendLine("PlayResY: 1080");
            sb.AppendLine();
        }

        // Write styles
        if (!string.IsNullOrEmpty(subtitleFile.AssStyles))
        {
            sb.Append(subtitleFile.AssStyles);
        }
        else
        {
            sb.AppendLine("[V4+ Styles]");
            sb.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
            sb.AppendLine("Style: Default,Arial,48,&H00FFFFFF,&H000000FF,&H00000000,&H80000000,-1,0,0,0,100,100,0,0,1,2,1,2,10,10,10,1");
        }

        sb.AppendLine();
        sb.AppendLine("[Events]");
        sb.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");

        foreach (var entry in subtitleFile.Entries)
        {
            var text = useTranslatedText && !string.IsNullOrEmpty(entry.TranslatedText)
                ? entry.TranslatedText
                : entry.Text;

            // Convert newlines to ASS format
            text = text.Replace("\n", "\\N").Replace("\r", "");

            var style = entry.Style ?? "Default";
            var actor = entry.Actor ?? "";

            sb.AppendLine($"Dialogue: 0,{FormatAssTimestamp(entry.StartTime)},{FormatAssTimestamp(entry.EndTime)},{style},{actor},0,0,0,,{text}");
        }

        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(true));
    }

    private static string FormatSrtTimestamp(TimeSpan ts)
    {
        return $"{ts.Hours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2},{ts.Milliseconds:D3}";
    }

    private static string FormatAssTimestamp(TimeSpan ts)
    {
        return $"{ts.Hours}:{ts.Minutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds / 10:D2}";
    }

    /// <summary>
    /// Detects the encoding of a file
    /// </summary>
    private static Encoding DetectEncoding(string filePath)
    {
        using var reader = new StreamReader(filePath, detectEncodingFromByteOrderMarks: true);
        reader.Peek();
        return reader.CurrentEncoding;
    }
}
