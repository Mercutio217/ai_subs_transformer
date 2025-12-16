namespace SubsTransformer.Models;

/// <summary>
/// Represents a single subtitle entry
/// </summary>
public class SubtitleEntry
{
    public int Index { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? TranslatedText { get; set; }

    /// <summary>
    /// Style information for ASS format
    /// </summary>
    public string? Style { get; set; }

    /// <summary>
    /// Actor/character name for ASS format
    /// </summary>
    public string? Actor { get; set; }

    public override string ToString()
    {
        return $"[{StartTime:hh\\:mm\\:ss\\,fff} --> {EndTime:hh\\:mm\\:ss\\,fff}] {Text}";
    }
}

/// <summary>
/// Represents a complete subtitle file
/// </summary>
public class SubtitleFile
{
    public string FilePath { get; set; } = string.Empty;
    public SubtitleFormat Format { get; set; }
    public List<SubtitleEntry> Entries { get; set; } = new();

    /// <summary>
    /// ASS-specific header information
    /// </summary>
    public string? AssHeader { get; set; }

    /// <summary>
    /// ASS-specific styles section
    /// </summary>
    public string? AssStyles { get; set; }
}

public enum SubtitleFormat
{
    Srt,
    Ass,
    Unknown
}
