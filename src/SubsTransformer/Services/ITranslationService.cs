using SubsTransformer.Models;

namespace SubsTransformer.Services;

/// <summary>
/// Interface for translation services
/// </summary>
public interface ITranslationService
{
    /// <summary>
    /// Name of the translation service
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Checks if the service is configured and available
    /// </summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Translates a single text string
    /// </summary>
    Task<string> TranslateAsync(string text, string targetLanguage, string? sourceLanguage = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Translates multiple texts in batch (more efficient for large files)
    /// </summary>
    Task<List<string>> TranslateBatchAsync(List<string> texts, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Translates all entries in a subtitle file
    /// </summary>
    Task TranslateSubtitleFileAsync(SubtitleFile subtitleFile, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default);
}
