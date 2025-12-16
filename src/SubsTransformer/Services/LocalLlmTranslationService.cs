using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SubsTransformer.Configuration;
using SubsTransformer.Models;

namespace SubsTransformer.Services;

/// <summary>
/// Translation service using local LLM (Ollama, llama.cpp, etc.)
/// </summary>
public class LocalLlmTranslationService : ITranslationService
{
    private readonly ConfigurationService _config;
    private readonly HttpClient _httpClient;

    public string Name => "Local LLM";

    public LocalLlmTranslationService(ConfigurationService config)
    {
        _config = config;
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5) // LLM can be slow
        };
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var endpoint = _config.Settings.LocalLlmEndpoint;
            if (string.IsNullOrWhiteSpace(endpoint))
                return false;

            // Try to check if Ollama is running by hitting the base URL
            var baseUri = new Uri(endpoint);
            var healthUrl = $"{baseUri.Scheme}://{baseUri.Host}:{baseUri.Port}/api/tags";

            var response = await _httpClient.GetAsync(healthUrl, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            LoggingService.Debug($"Local LLM availability check failed: {ex.Message}");
            return false;
        }
    }

    public async Task<string> TranslateAsync(string text, string targetLanguage, string? sourceLanguage = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        var endpoint = _config.Settings.LocalLlmEndpoint;
        var model = _config.Settings.LocalLlmModel;

        if (string.IsNullOrWhiteSpace(endpoint))
            throw new InvalidOperationException("Local LLM endpoint is not configured.");

        var languageName = GetLanguageName(targetLanguage);
        var sourceLanguageName = sourceLanguage != null ? GetLanguageName(sourceLanguage) : "the source language";

        var prompt = $"""
            Translate the following subtitle text from {sourceLanguageName} to {languageName}.
            Keep the translation natural and preserve the meaning.
            Only output the translated text, nothing else.
            Preserve any formatting tags like <i>, </i>, etc.

            Text to translate:
            {text}
            """;

        var request = new OllamaGenerateRequest
        {
            Model = model,
            Prompt = prompt,
            Stream = false
        };

        var response = await _httpClient.PostAsJsonAsync(endpoint, request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"LLM request failed: {response.StatusCode} - {error}");
        }

        var result = await response.Content.ReadFromJsonAsync<OllamaGenerateResponse>(cancellationToken: cancellationToken);
        return result?.Response?.Trim() ?? text;
    }

    public async Task<List<string>> TranslateBatchAsync(List<string> texts, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var results = new string[texts.Count];
        var maxParallel = Math.Min(_config.Settings.MaxParallelTranslations, 2); // Limit parallelism for LLM
        var semaphore = new SemaphoreSlim(maxParallel);
        var completed = 0;

        // For LLM, we can batch multiple subtitles into one request for efficiency
        const int batchSize = 10;
        var batches = texts
            .Select((text, index) => new { Text = text, Index = index })
            .GroupBy(x => x.Index / batchSize)
            .ToList();

        var tasks = batches.Select(async batch =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var batchItems = batch.ToList();
                var translations = await TranslateBatchInternalAsync(
                    batchItems.Select(x => x.Text).ToList(),
                    targetLanguage,
                    sourceLanguage,
                    cancellationToken);

                for (int i = 0; i < batchItems.Count && i < translations.Count; i++)
                {
                    results[batchItems[i].Index] = translations[i];
                }

                Interlocked.Add(ref completed, batchItems.Count);
                progress?.Report(completed);
            }
            finally
            {
                semaphore.Release();
            }
        }).ToList();

        await Task.WhenAll(tasks);
        return results.ToList();
    }

    private async Task<List<string>> TranslateBatchInternalAsync(List<string> texts, string targetLanguage, string? sourceLanguage, CancellationToken cancellationToken)
    {
        var endpoint = _config.Settings.LocalLlmEndpoint;
        var model = _config.Settings.LocalLlmModel;

        var languageName = GetLanguageName(targetLanguage);
        var sourceLanguageName = sourceLanguage != null ? GetLanguageName(sourceLanguage) : "the source language";

        // Create numbered entries for batch translation
        var numberedTexts = new StringBuilder();
        for (int i = 0; i < texts.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(texts[i]))
            {
                numberedTexts.AppendLine($"[{i + 1}] {texts[i]}");
            }
        }

        var prompt = $"""
            Translate the following numbered subtitle texts from {sourceLanguageName} to {languageName}.
            Keep translations natural and preserve the meaning.
            Output ONLY the translations in the same numbered format.
            Preserve any formatting tags like <i>, </i>, etc.

            Texts to translate:
            {numberedTexts}

            Translations:
            """;

        var request = new OllamaGenerateRequest
        {
            Model = model,
            Prompt = prompt,
            Stream = false
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(endpoint, request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // Fallback to individual translations
                var fallbackResults = new List<string>();
                foreach (var text in texts)
                {
                    fallbackResults.Add(await TranslateAsync(text, targetLanguage, sourceLanguage, cancellationToken));
                }
                return fallbackResults;
            }

            var result = await response.Content.ReadFromJsonAsync<OllamaGenerateResponse>(cancellationToken: cancellationToken);
            var responseText = result?.Response ?? "";

            // Parse numbered responses
            var translations = new List<string>(texts.Count);
            var lines = responseText.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    translations.Add(text);
                    continue;
                }

                var index = texts.IndexOf(text);
                var marker = $"[{index + 1}]";
                var matchingLine = lines.FirstOrDefault(l => l.Trim().StartsWith(marker));

                if (matchingLine != null)
                {
                    var translation = matchingLine.Substring(matchingLine.IndexOf(']') + 1).Trim();
                    translations.Add(translation);
                }
                else
                {
                    // Fallback: translate individually
                    translations.Add(await TranslateAsync(text, targetLanguage, sourceLanguage, cancellationToken));
                }
            }

            return translations;
        }
        catch
        {
            // Fallback to individual translations
            var fallbackResults = new List<string>();
            foreach (var text in texts)
            {
                fallbackResults.Add(await TranslateAsync(text, targetLanguage, sourceLanguage, cancellationToken));
            }
            return fallbackResults;
        }
    }

    public async Task TranslateSubtitleFileAsync(SubtitleFile subtitleFile, string targetLanguage, string? sourceLanguage = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var texts = subtitleFile.Entries.Select(e => e.Text).ToList();
        var translations = await TranslateBatchAsync(texts, targetLanguage, sourceLanguage, progress, cancellationToken);

        for (int i = 0; i < subtitleFile.Entries.Count && i < translations.Count; i++)
        {
            subtitleFile.Entries[i].TranslatedText = translations[i];
        }

        LoggingService.Info($"Translated {subtitleFile.Entries.Count} subtitle entries using Local LLM");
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
            _ => code
        };
    }

    private class OllamaGenerateRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("prompt")]
        public string Prompt { get; set; } = string.Empty;

        [JsonPropertyName("stream")]
        public bool Stream { get; set; }
    }

    private class OllamaGenerateResponse
    {
        [JsonPropertyName("response")]
        public string Response { get; set; } = string.Empty;

        [JsonPropertyName("done")]
        public bool Done { get; set; }
    }
}
