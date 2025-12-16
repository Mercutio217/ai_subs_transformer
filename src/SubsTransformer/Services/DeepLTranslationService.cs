using DeepL;
using SubsTransformer.Configuration;
using SubsTransformer.Models;

namespace SubsTransformer.Services;

/// <summary>
/// Translation service using DeepL API
/// </summary>
public class DeepLTranslationService : ITranslationService
{
    private readonly ConfigurationService _config;
    private Translator? _translator;

    public string Name => "DeepL";

    public DeepLTranslationService(ConfigurationService config)
    {
        _config = config;
    }

    private Translator GetTranslator()
    {
        if (_translator == null)
        {
            var apiKey = _config.Settings.DeepLApiKey;
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException("DeepL API key is not configured. Please run 'sbtransformer config' to set up your API key.");
            }

            _translator = new Translator(apiKey);
        }

        return _translator;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var translator = GetTranslator();
            var usage = await translator.GetUsageAsync(cancellationToken);
            return usage.Character?.LimitReached != true;
        }
        catch (Exception ex)
        {
            LoggingService.Error("DeepL availability check failed", ex);
            return false;
        }
    }

    public async Task<string> TranslateAsync(string text, string targetLanguage, string? sourceLanguage = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        var translator = GetTranslator();
        var targetLang = MapLanguageCode(targetLanguage);

        var result = await translator.TranslateTextAsync(
            text,
            sourceLanguage != null ? MapLanguageCode(sourceLanguage) : null,
            targetLang,
            cancellationToken: cancellationToken);

        return result.Text;
    }

    public async Task<List<string>> TranslateBatchAsync(List<string> texts, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (texts.Count == 0)
            return new List<string>();

        var translator = GetTranslator();
        var targetLang = MapLanguageCode(targetLanguage);
        var sourceLang = sourceLanguage != null ? MapLanguageCode(sourceLanguage) : null;

        var results = new List<string>(texts.Count);
        var maxParallel = _config.Settings.MaxParallelTranslations;

        // Process in batches to respect API limits and enable parallelization
        // DeepL recommends chunks of up to 50 texts
        const int batchSize = 50;
        var batches = texts
            .Select((text, index) => new { Text = text, Index = index })
            .GroupBy(x => x.Index / batchSize)
            .ToList();

        var completed = 0;
        var semaphore = new SemaphoreSlim(maxParallel);
        var allResults = new string[texts.Count];

        var tasks = batches.Select(async batch =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var batchTexts = batch.Select(x => x.Text).ToList();
                var nonEmptyIndices = new List<int>();
                var nonEmptyTexts = new List<string>();

                // Filter out empty strings but track their positions
                for (int i = 0; i < batchTexts.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(batchTexts[i]))
                    {
                        nonEmptyIndices.Add(i);
                        nonEmptyTexts.Add(batchTexts[i]);
                    }
                }

                // Translate non-empty texts
                var translations = nonEmptyTexts.Count > 0
                    ? await translator.TranslateTextAsync(nonEmptyTexts, sourceLang, targetLang, cancellationToken: cancellationToken)
                    : Array.Empty<DeepL.Model.TextResult>();

                // Map results back
                var translationIndex = 0;
                foreach (var item in batch)
                {
                    if (!string.IsNullOrWhiteSpace(item.Text))
                    {
                        allResults[item.Index] = translations[translationIndex++].Text;
                    }
                    else
                    {
                        allResults[item.Index] = item.Text;
                    }
                }

                Interlocked.Add(ref completed, batch.Count());
                progress?.Report(completed);
            }
            finally
            {
                semaphore.Release();
            }
        }).ToList();

        await Task.WhenAll(tasks);

        return allResults.ToList();
    }

    public async Task TranslateSubtitleFileAsync(SubtitleFile subtitleFile, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var texts = subtitleFile.Entries.Select(e => e.Text).ToList();
        var translations = await TranslateBatchAsync(texts, targetLanguage, sourceLanguage, progress, cancellationToken);

        for (int i = 0; i < subtitleFile.Entries.Count && i < translations.Count; i++)
        {
            subtitleFile.Entries[i].TranslatedText = translations[i];
        }

        LoggingService.Info($"Translated {subtitleFile.Entries.Count} subtitle entries using DeepL");
    }

    /// <summary>
    /// Maps common language codes to DeepL language codes
    /// </summary>
    private static string MapLanguageCode(string code)
    {
        return code.ToUpperInvariant() switch
        {
            "EN" or "ENG" => "EN-US", // DeepL uses EN-US or EN-GB
            "PL" or "POL" => "PL",
            "DE" or "GER" or "DEU" => "DE",
            "FR" or "FRE" or "FRA" => "FR",
            "ES" or "SPA" => "ES",
            "IT" or "ITA" => "IT",
            "PT" or "POR" => "PT-PT",
            "PT-BR" => "PT-BR",
            "RU" or "RUS" => "RU",
            "JA" or "JPN" => "JA",
            "ZH" or "CHI" or "ZHO" => "ZH",
            "NL" or "DUT" or "NLD" => "NL",
            "SV" or "SWE" => "SV",
            "DA" or "DAN" => "DA",
            "FI" or "FIN" => "FI",
            "CS" or "CZE" or "CES" => "CS",
            "SK" or "SLO" or "SLK" => "SK",
            "HU" or "HUN" => "HU",
            "RO" or "RUM" or "RON" => "RO",
            "BG" or "BUL" => "BG",
            "EL" or "GRE" or "ELL" => "EL",
            "TR" or "TUR" => "TR",
            "UK" or "UKR" => "UK",
            "ID" or "IND" => "ID",
            "KO" or "KOR" => "KO",
            "NB" or "NO" or "NOR" => "NB", // Norwegian Bokmal
            "ET" or "EST" => "ET",
            "LV" or "LAV" => "LV",
            "LT" or "LIT" => "LT",
            "SL" or "SLV" => "SL",
            _ => code.ToUpperInvariant()
        };
    }
}
