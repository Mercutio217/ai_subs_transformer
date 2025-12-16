# SubsTransformer (sbtransformer)

A fast, terminal-based tool for extracting and translating subtitles from MKV files on Windows.

## Features

- **Subtitle Extraction**: Extract subtitles from MKV files by language using MKVToolNix
- **Translation**: Translate subtitles to Polish (or other languages) via DeepL API or local LLM
- **Windows Context Menu**: Right-click integration for quick access
- **Terminal UI**: Beautiful console interface using Spectre.Console
- **Performance**: Parallel API calls for fast translation of large files
- **Format Support**: SRT and ASS/SSA subtitle formats

## Requirements

- **Windows 10/11**
- **.NET 8.0 Runtime** - [Download](https://dotnet.microsoft.com/download/dotnet/8.0)
- **MKVToolNix** - [Download](https://mkvtoolnix.download/) (for subtitle extraction)
- **DeepL API Key** - [Get Free API Key](https://www.deepl.com/pro-api) (for translation)

### Optional

- **Ollama** - [Download](https://ollama.ai/) (for local LLM translation)

## Installation

### Option 1: PowerShell Installer (Recommended)

```powershell
# Clone or download the repository
git clone https://github.com/your-repo/ai_subs_transformer.git
cd ai_subs_transformer

# Run the installer
.\install.ps1
```

The installer will:
1. Build the application
2. Copy files to `%APPDATA%\SubsTransformer`
3. Register Windows context menu entries
4. Add the tool to your PATH

### Option 2: Manual Installation

```powershell
# Build the project
dotnet publish src/SubsTransformer/SubsTransformer.csproj -c Release -r win-x64 --self-contained false -o ./publish

# Copy to your preferred location
Copy-Item -Path "./publish/*" -Destination "$env:APPDATA\SubsTransformer" -Recurse

# Add to PATH (run as administrator or restart terminal after)
$path = [Environment]::GetEnvironmentVariable("Path", "User")
[Environment]::SetEnvironmentVariable("Path", "$path;$env:APPDATA\SubsTransformer", "User")

# Register context menu
sbtransformer install
```

### Uninstallation

```powershell
# Using installer
.\install.ps1 -Uninstall

# Or manually
sbtransformer install --uninstall
```

## Configuration

### Initial Setup

After installation, configure your settings:

```bash
# Interactive configuration menu
sbtransformer config

# Or set options directly
sbtransformer config --set-deepl-key "your-api-key-here"
sbtransformer config --set-mode deepl
sbtransformer config --set-target pl
```

### View Current Configuration

```bash
sbtransformer config --show
```

### Configuration Options

| Setting | Description | Default |
|---------|-------------|---------|
| `DefaultLanguage` | Source language to extract | `en` |
| `TargetLanguage` | Translation target language | `pl` |
| `TranslationMode` | `DeepL` or `LocalLlm` | `DeepL` |
| `DeepLApiKey` | Your DeepL API key | - |
| `LocalLlmEndpoint` | Ollama API endpoint | `http://localhost:11434/api/generate` |
| `LocalLlmModel` | LLM model name | `llama3.2` |
| `MkvToolNixPath` | Path to MKVToolNix (auto-detected) | - |
| `MaxParallelTranslations` | Concurrent API requests | `5` |

### Configuration File Location

Settings are stored in JSON format at:
- `%APPDATA%\SubsTransformer\appsettings.json`

## Usage

### Command Line

#### Extract Subtitles

```bash
# Extract English subtitles (default)
sbtransformer extract movie.mkv

# Extract specific language
sbtransformer extract movie.mkv --lang de

# Extract specific track by ID
sbtransformer extract movie.mkv --track 3

# List available subtitle tracks
sbtransformer extract movie.mkv --list

# Specify output path
sbtransformer extract movie.mkv --output subtitles.srt
```

#### Translate Subtitles

```bash
# Translate to Polish (default)
sbtransformer translate subtitles.en.srt

# Translate to specific language
sbtransformer translate subtitles.en.srt --target de

# Specify source language (improves accuracy)
sbtransformer translate subtitles.srt --source en --target pl

# Use local LLM instead of DeepL
sbtransformer translate subtitles.en.srt --mode local

# Specify output path
sbtransformer translate subtitles.en.srt --output subtitles.pl.srt
```

#### Installation Management

```bash
# Install context menu integration
sbtransformer install

# Check installation status
sbtransformer install --check

# Uninstall context menu integration
sbtransformer install --uninstall
```

### Context Menu (Right-Click)

After installation, right-click any `.mkv`, `.srt`, or `.ass` file to access SubsTransformer:

1. **Right-click** on a file
2. Select **SubsTransformer**
3. Choose an action:
   - **Extract Subtitles** (MKV files)
   - **Translate** (subtitle files)
   - **Extract & Translate** (MKV files)

## Examples

### Complete Workflow

```bash
# 1. Extract English subtitles from a movie
sbtransformer extract "Movie (2024).mkv" --lang en
# Output: Movie (2024).en.srt

# 2. Translate to Polish
sbtransformer translate "Movie (2024).en.srt"
# Output: Movie (2024).en.pl.srt
```

### Batch Processing (PowerShell)

```powershell
# Extract and translate all MKV files in a folder
Get-ChildItem -Filter "*.mkv" | ForEach-Object {
    sbtransformer extract $_.FullName --lang en
    $srtFile = $_.FullName -replace '\.mkv$', '.en.srt'
    if (Test-Path $srtFile) {
        sbtransformer translate $srtFile --target pl
    }
}
```

### Using Local LLM (Ollama)

```bash
# 1. Install Ollama and pull a model
ollama pull llama3.2

# 2. Configure SubsTransformer to use local LLM
sbtransformer config --set-mode local

# 3. Translate (uses Ollama)
sbtransformer translate subtitles.en.srt
```

## Supported Languages

### DeepL Supported Languages

| Code | Language | Code | Language |
|------|----------|------|----------|
| `en` | English | `pl` | Polish |
| `de` | German | `fr` | French |
| `es` | Spanish | `it` | Italian |
| `pt` | Portuguese | `ru` | Russian |
| `ja` | Japanese | `zh` | Chinese |
| `nl` | Dutch | `sv` | Swedish |
| `cs` | Czech | `da` | Danish |
| `fi` | Finnish | `hu` | Hungarian |
| `ro` | Romanian | `sk` | Slovak |
| `bg` | Bulgarian | `el` | Greek |
| `tr` | Turkish | `uk` | Ukrainian |
| `ko` | Korean | `id` | Indonesian |

### Local LLM

When using local LLM mode, any language supported by your model can be used.

## Troubleshooting

### MKVToolNix Not Found

```
[ERROR] MKVToolNix is not installed or not found.
```

**Solution**: Install MKVToolNix from https://mkvtoolnix.download/ or configure the path:

```bash
sbtransformer config
# Select option 7 to set MKVToolNix path
```

### DeepL API Key Not Set

```
[ERROR] DeepL API key is not configured.
```

**Solution**: Get a free API key from https://www.deepl.com/pro-api and configure:

```bash
sbtransformer config --set-deepl-key "your-key-here"
```

### No Subtitle Tracks Found

```
[WARN] No subtitle tracks found in the file.
```

**Solution**: The MKV file may not contain embedded subtitles. Use external subtitle files or check with:

```bash
sbtransformer extract movie.mkv --list
```

### Translation Failed

```
[ERROR] Translation failed: ...
```

**Solutions**:
- Check your internet connection
- Verify your DeepL API key is valid
- Check if you've exceeded API quota
- Try using `--mode local` if you have Ollama installed

### Context Menu Not Appearing

**Solution**: Re-run the installation:

```bash
sbtransformer install
```

Or check installation status:

```bash
sbtransformer install --check
```

## Project Structure

```
ai_subs_transformer/
├── src/
│   ├── SubsTransformer/           # Main CLI application
│   │   ├── Commands/              # CLI commands
│   │   ├── Configuration/         # Settings management
│   │   ├── Models/                # Data models
│   │   ├── Services/              # Business logic
│   │   └── UI/                    # Terminal UI components
│   └── SubsTransformer.API/       # Future API project (stub)
├── install.ps1                    # PowerShell installer
├── SubsTransformer.sln            # Visual Studio solution
└── README.md
```

## Building from Source

### Prerequisites

- .NET 8.0 SDK - [Download](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build

```bash
# Clone repository
git clone https://github.com/your-repo/ai_subs_transformer.git
cd ai_subs_transformer

# Restore and build
dotnet restore
dotnet build

# Run
dotnet run --project src/SubsTransformer -- --help
```

### Publish

```bash
# Self-contained executable
dotnet publish src/SubsTransformer -c Release -r win-x64 --self-contained true -o ./publish

# Framework-dependent (smaller, requires .NET runtime)
dotnet publish src/SubsTransformer -c Release -r win-x64 --self-contained false -o ./publish
```

## License

MIT License - See LICENSE file for details.

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## Acknowledgments

- [MKVToolNix](https://mkvtoolnix.download/) - MKV manipulation tools
- [DeepL](https://www.deepl.com/) - Translation API
- [Spectre.Console](https://spectreconsole.net/) - Beautiful console apps
- [Serilog](https://serilog.net/) - Structured logging
