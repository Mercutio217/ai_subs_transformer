namespace SubsTransformer.API;

/// <summary>
/// Future home for SubsTransformer's cloud API.
/// This is a stub project for future REST/gRPC API integration.
/// </summary>
/// <remarks>
/// Planned features:
/// - Cloud-based subtitle translation endpoints
/// - Batch processing API
/// - Webhook callbacks for long-running translations
/// - User authentication and quota management
/// </remarks>
public static class SubsTransformerApi
{
    /// <summary>
    /// API version
    /// </summary>
    public const string Version = "0.0.1-stub";

    /// <summary>
    /// Indicates this is a stub implementation
    /// </summary>
    public static bool IsStub => true;
}

/// <summary>
/// Placeholder for future translation request model
/// </summary>
public class TranslationRequest
{
    /// <summary>
    /// Source subtitle content
    /// </summary>
    public string? Content { get; set; }

    /// <summary>
    /// Source language code
    /// </summary>
    public string? SourceLanguage { get; set; }

    /// <summary>
    /// Target language code
    /// </summary>
    public string TargetLanguage { get; set; } = "pl";

    /// <summary>
    /// Subtitle format (srt, ass)
    /// </summary>
    public string Format { get; set; } = "srt";
}

/// <summary>
/// Placeholder for future translation response model
/// </summary>
public class TranslationResponse
{
    /// <summary>
    /// Whether the translation was successful
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// Translated content
    /// </summary>
    public string? Content { get; set; }

    /// <summary>
    /// Error message if translation failed
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Number of translated entries
    /// </summary>
    public int EntryCount { get; set; }
}
