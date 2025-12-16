using SubsTransformer.Configuration;

namespace SubsTransformer.Services;

/// <summary>
/// Factory for creating translation services based on configuration
/// </summary>
public class TranslationServiceFactory
{
    private readonly ConfigurationService _config;

    public TranslationServiceFactory(ConfigurationService config)
    {
        _config = config;
    }

    /// <summary>
    /// Creates a translation service based on current configuration
    /// </summary>
    public ITranslationService Create()
    {
        return _config.Settings.TranslationMode switch
        {
            TranslationMode.LocalLlm => new LocalLlmTranslationService(_config),
            _ => new DeepLTranslationService(_config)
        };
    }

    /// <summary>
    /// Creates a specific translation service
    /// </summary>
    public ITranslationService Create(TranslationMode mode)
    {
        return mode switch
        {
            TranslationMode.LocalLlm => new LocalLlmTranslationService(_config),
            _ => new DeepLTranslationService(_config)
        };
    }

    /// <summary>
    /// Gets the best available translation service (falls back if primary is unavailable)
    /// </summary>
    public async Task<ITranslationService> GetAvailableServiceAsync(CancellationToken cancellationToken = default)
    {
        var primary = Create();

        if (await primary.IsAvailableAsync(cancellationToken))
        {
            return primary;
        }

        LoggingService.Warning($"{primary.Name} is not available, checking fallback...");

        // Try fallback
        ITranslationService fallback = _config.Settings.TranslationMode == TranslationMode.DeepL
            ? new LocalLlmTranslationService(_config)
            : new DeepLTranslationService(_config);

        if (await fallback.IsAvailableAsync(cancellationToken))
        {
            LoggingService.Info($"Using {fallback.Name} as fallback translation service");
            return fallback;
        }

        // Return primary anyway, it will throw a better error message
        return primary;
    }
}
