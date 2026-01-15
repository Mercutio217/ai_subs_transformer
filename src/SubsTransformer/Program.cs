using Spectre.Console.Cli;
using SubsTransformer.Commands;
using SubsTransformer.Services;

namespace SubsTransformer;

class Program
{
    static int Main(string[] args)
    {
        // Initialize logging
        LoggingService.Initialize();

        try
        {
            var app = new CommandApp();

            app.Configure(config =>
            {
                config.SetApplicationName("sbtransformer");
                config.SetApplicationVersion("1.0.0");

                config.AddCommand<ExtractCommand>("extract")
                    .WithDescription("Extract subtitles from MKV files")
                    .WithExample("extract", "movie.mkv")
                    .WithExample("extract", "movie.mkv", "--lang", "en")
                    .WithExample("extract", "movie.mkv", "--list");

                config.AddCommand<TranslateCommand>("translate")
                    .WithDescription("Translate subtitle files")
                    .WithExample("translate", "subs.en.srt")
                    .WithExample("translate", "subs.en.srt", "--target", "pl")
                    .WithExample("translate", "subs.en.srt", "--mode", "local");

                config.AddCommand<ConfigCommand>("config")
                    .WithDescription("Configure application settings")
                    .WithExample("config")
                    .WithExample("config", "--show")
                    .WithExample("config", "--set-deepl-key", "your-api-key");

                config.AddCommand<InstallCommand>("install")
                    .WithDescription("Install/uninstall Windows context menu integration")
                    .WithExample("install")
                    .WithExample("install", "--uninstall")
                    .WithExample("install", "--check");

                config.AddCommand<ContextCommand>("context")
                    .WithDescription("Context menu handler (internal use)")
                    .IsHidden();

                config.AddCommand<ExtractTranslateCommand>("extrans")
                    .WithDescription("Extract and translate subtitles from MKV files")
                    .WithExample("extrans", "movie.mkv")
                    .WithExample("extrans", "movie.mkv", "--lang", "en", "--target", "pl")
                    .WithExample("extrans", "movie.mkv", "--track", "2", "--mode", "deepl");
            });

            return app.Run(args);
        }
        catch (Exception ex)
        {
            LoggingService.Error("Unhandled exception", ex);
            Console.Error.WriteLine($"Fatal error: {ex.Message}");
            return 1;
        }
        finally
        {
            LoggingService.Close();
        }
    }
}
