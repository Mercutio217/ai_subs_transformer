using Spectre.Console;
using SubsTransformer.Models;

namespace SubsTransformer.UI;

/// <summary>
/// Terminal UI helper using Spectre.Console
/// </summary>
public static class ConsoleUI
{
    /// <summary>
    /// Displays the application header
    /// </summary>
    public static void ShowHeader()
    {
        AnsiConsole.Write(
            new FigletText("SubsTransformer")
                .Color(Color.Blue));

        AnsiConsole.MarkupLine("[dim]Subtitle extraction and translation tool[/]");
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Shows an informational message
    /// </summary>
    public static void Info(string message)
    {
        AnsiConsole.MarkupLine($"[blue]{Markup.Escape("[INFO]")}[/] {Markup.Escape(message)}");
    }

    /// <summary>
    /// Shows a success message
    /// </summary>
    public static void Success(string message)
    {
        AnsiConsole.MarkupLine($"[green]{Markup.Escape("[SUCCESS]")}[/] {Markup.Escape(message)}");
    }

    /// <summary>
    /// Shows a warning message
    /// </summary>
    public static void Warning(string message)
    {
        AnsiConsole.MarkupLine($"[yellow]{Markup.Escape("[WARN]")}[/] {Markup.Escape(message)}");
    }

    /// <summary>
    /// Shows an error message
    /// </summary>
    public static void Error(string message)
    {
        AnsiConsole.MarkupLine($"[red]{Markup.Escape("[ERROR]")}[/] {Markup.Escape(message)}");
    }

    /// <summary>
    /// Shows a progress bar for a task
    /// </summary>
    public static async Task<T> WithProgressAsync<T>(string description, Func<ProgressContext, Task<T>> action)
    {
        return await AnsiConsole.Progress()
            .AutoRefresh(true)
            .AutoClear(false)
            .HideCompleted(false)
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new SpinnerColumn())
            .StartAsync(action);
    }

    /// <summary>
    /// Shows a status spinner
    /// </summary>
    public static async Task<T> WithStatusAsync<T>(string status, Func<StatusContext, Task<T>> action)
    {
        return await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("blue"))
            .StartAsync(status, action);
    }

    /// <summary>
    /// Prompts user to select a subtitle track
    /// </summary>
    public static SubtitleTrack? SelectSubtitleTrack(List<SubtitleTrack> tracks, string prompt = "Select a subtitle track")
    {
        if (tracks.Count == 0)
        {
            Warning("No subtitle tracks available.");
            return null;
        }

        if (tracks.Count == 1)
        {
            Info($"Using only available track: {Markup.Escape(tracks[0].DisplayName)}");
            return tracks[0];
        }

        var selection = AnsiConsole.Prompt(
            new SelectionPrompt<SubtitleTrack>()
                .Title(Markup.Escape(prompt))
                .PageSize(10)
                .AddChoices(tracks)
                .UseConverter(t => Markup.Escape(t.DisplayName)));

        return selection;
    }

    /// <summary>
    /// Prompts for confirmation
    /// </summary>
    public static bool Confirm(string message, bool defaultValue = true)
    {
        return AnsiConsole.Confirm(message, defaultValue);
    }

    /// <summary>
    /// Prompts for a text input
    /// </summary>
    public static string Prompt(string message, string? defaultValue = null)
    {
        var prompt = new TextPrompt<string>(message)
            .AllowEmpty();

        if (!string.IsNullOrEmpty(defaultValue))
        {
            prompt.DefaultValue(defaultValue);
        }

        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>
    /// Prompts for a secret (masked input)
    /// </summary>
    public static string PromptSecret(string message)
    {
        return AnsiConsole.Prompt(
            new TextPrompt<string>(message)
                .Secret()
                .AllowEmpty());
    }

    /// <summary>
    /// Shows a selection menu
    /// </summary>
    public static T Select<T>(string title, IEnumerable<T> choices, Func<T, string>? converter = null) where T : notnull
    {
        var prompt = new SelectionPrompt<T>()
            .Title(title)
            .PageSize(10)
            .AddChoices(choices);

        if (converter != null)
        {
            prompt.UseConverter(converter);
        }

        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>
    /// Shows a table of subtitle tracks
    /// </summary>
    public static void ShowSubtitleTracks(MediaFileInfo mediaInfo)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Track")
            .AddColumn("Language")
            .AddColumn("Name")
            .AddColumn("Codec")
            .AddColumn("Flags");

        foreach (var track in mediaInfo.SubtitleTracks)
        {
            var flags = new List<string>();
            if (track.IsDefault) flags.Add("Default");
            if (track.IsForced) flags.Add("Forced");

            table.AddRow(
                track.TrackId.ToString(),
                track.Language ?? track.LanguageCode ?? "Unknown",
                track.TrackName ?? "-",
                track.Codec,
                string.Join(", ", flags));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>
    /// Shows file information
    /// </summary>
    public static void ShowFileInfo(string filePath, string? description = null)
    {
        var panel = new Panel(Markup.Escape(filePath))
        {
            Header = new PanelHeader(description ?? "File"),
            Border = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        };

        AnsiConsole.Write(panel);
    }

    /// <summary>
    /// Waits for user to press any key
    /// </summary>
    public static void WaitForKey(string message = "Press any key to continue...")
    {
        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(message)}[/]");
        Console.ReadKey(true);
    }

    /// <summary>
    /// Shows a rule/divider
    /// </summary>
    public static void Rule(string? title = null)
    {
        if (string.IsNullOrEmpty(title))
        {
            AnsiConsole.Write(new Rule().RuleStyle("grey"));
        }
        else
        {
            AnsiConsole.Write(new Rule(Markup.Escape(title)).RuleStyle("blue"));
        }
    }
}
