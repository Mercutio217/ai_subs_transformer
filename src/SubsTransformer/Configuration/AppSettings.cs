namespace SubsTransformer.Configuration;

/// <summary>
/// Application settings model that maps to appsettings.json
/// </summary>
public class AppSettings
{
    public string DefaultLanguage { get; set; } = "en";
    public string TargetLanguage { get; set; } = "pl";
    public TranslationMode TranslationMode { get; set; } = TranslationMode.DeepL;
    public string? DeepLApiKey { get; set; }
    public string LocalLlmEndpoint { get; set; } = "http://localhost:11434/api/generate";
    public string LocalLlmModel { get; set; } = "llama3.2";
    public string? MkvToolNixPath { get; set; }
    public string? FfmpegPath { get; set; }
    public int MaxParallelTranslations { get; set; } = 5;
    public bool EnableTranslationCache { get; set; } = true;
}

public enum TranslationMode
{
    DeepL,
    LocalLlm
}
