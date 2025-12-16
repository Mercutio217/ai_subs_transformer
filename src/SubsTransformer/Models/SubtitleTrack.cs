namespace SubsTransformer.Models;

/// <summary>
/// Represents a subtitle track within a media file
/// </summary>
public class SubtitleTrack
{
    public int TrackId { get; set; }
    public string? Language { get; set; }
    public string? LanguageCode { get; set; }
    public string? TrackName { get; set; }
    public string Codec { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsForced { get; set; }

    public string DisplayName
    {
        get
        {
            var parts = new List<string>();

            if (!string.IsNullOrEmpty(Language))
                parts.Add(Language);
            else if (!string.IsNullOrEmpty(LanguageCode))
                parts.Add(LanguageCode.ToUpperInvariant());

            if (!string.IsNullOrEmpty(TrackName))
                parts.Add($"({TrackName})");

            if (IsDefault)
                parts.Add("[Default]");

            if (IsForced)
                parts.Add("[Forced]");

            parts.Add($"[{Codec}]");

            return parts.Count > 0 ? string.Join(" ", parts) : $"Track {TrackId}";
        }
    }

    public override string ToString() => DisplayName;
}

/// <summary>
/// Result of media file analysis
/// </summary>
public class MediaFileInfo
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public List<SubtitleTrack> SubtitleTracks { get; set; } = new();
    public bool HasSubtitles => SubtitleTracks.Count > 0;
}
