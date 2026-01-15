#Requires -Version 5.1
<#
.SYNOPSIS
    Installs SubsTransformer to the system.

.DESCRIPTION
    This script installs SubsTransformer by:
    1. Building the application (if source is available)
    2. Copying binaries to %APPDATA%\SubsTransformer
    3. Registering Windows context menu integration
    4. Adding the tool to the user's PATH
    5. Optionally configuring the DeepL API key

.PARAMETER Uninstall
    Removes SubsTransformer from the system.

.PARAMETER NoBuild
    Skip building from source (use pre-built binaries).

.PARAMETER DeepLApiKey
    DeepL API key to configure during installation.

.EXAMPLE
    .\install.ps1
    Builds and installs SubsTransformer.

.EXAMPLE
    .\install.ps1 -DeepLApiKey "your-api-key"
    Installs with DeepL API key pre-configured.

.EXAMPLE
    .\install.ps1 -Uninstall
    Removes SubsTransformer from the system.
#>

param(
    [switch]$Uninstall,
    [switch]$NoBuild,
    [string]$DeepLApiKey
)

$ErrorActionPreference = "Stop"

# Configuration
$AppName = "SubsTransformer"
$ExeName = "sbtransformer.exe"
$InstallPath = Join-Path $env:APPDATA $AppName
$SourcePath = $PSScriptRoot
$ProjectPath = Join-Path $SourcePath "src\SubsTransformer\SubsTransformer.csproj"

# Registry paths for context menu
$RegistryPaths = @(
    "HKCU:\Software\Classes\SystemFileAssociations\.mkv\shell\SubsTransformer",
    "HKCU:\Software\Classes\SystemFileAssociations\.srt\shell\SubsTransformer",
    "HKCU:\Software\Classes\SystemFileAssociations\.ass\shell\SubsTransformer"
)

function Write-Header {
    param([string]$Text)
    Write-Host ""
    Write-Host "================================" -ForegroundColor Cyan
    Write-Host " $Text" -ForegroundColor Cyan
    Write-Host "================================" -ForegroundColor Cyan
    Write-Host ""
}

function Write-Success {
    param([string]$Text)
    Write-Host "[OK] $Text" -ForegroundColor Green
}

function Write-Info {
    param([string]$Text)
    Write-Host "[INFO] $Text" -ForegroundColor Blue
}

function Write-Warning {
    param([string]$Text)
    Write-Host "[WARN] $Text" -ForegroundColor Yellow
}

function Write-Error {
    param([string]$Text)
    Write-Host "[ERROR] $Text" -ForegroundColor Red
}

function Test-DotNetSdk {
    try {
        $version = dotnet --version 2>$null
        if ($version -match "^(10|9|8)\.") {
            return $true
        }
        Write-Warning ".NET 10+ SDK not found. Found version: $version"
        return $false
    } catch {
        return $false
    }
}

function Build-Application {
    Write-Header "Building Application"

    if (-not (Test-Path $ProjectPath)) {
        Write-Error "Project file not found: $ProjectPath"
        exit 1
    }

    if (-not (Test-DotNetSdk)) {
        Write-Error ".NET 10+ SDK is required to build from source."
        Write-Info "Download from: https://dotnet.microsoft.com/download/dotnet/10.0"
        exit 1
    }

    Write-Info "Building in Release mode..."

    $buildOutput = dotnet publish $ProjectPath `
        -c Release `
        -r win-x64 `
        --self-contained false `
        -o "$SourcePath\publish" `
        2>&1

    if ($LASTEXITCODE -ne 0) {
        Write-Error "Build failed:"
        Write-Host $buildOutput
        exit 1
    }

    Write-Success "Build completed successfully"
    return "$SourcePath\publish"
}

function Install-Application {
    param([string]$BuildPath)

    Write-Header "Installing $AppName"

    # Create installation directory
    if (-not (Test-Path $InstallPath)) {
        New-Item -Path $InstallPath -ItemType Directory -Force | Out-Null
        Write-Success "Created installation directory: $InstallPath"
    }

    # Copy files
    Write-Info "Copying files..."
    Copy-Item -Path "$BuildPath\*" -Destination $InstallPath -Recurse -Force
    Write-Success "Files copied to $InstallPath"

    # Verify executable exists
    $exePath = Join-Path $InstallPath $ExeName
    if (-not (Test-Path $exePath)) {
        Write-Error "Executable not found after installation: $exePath"
        exit 1
    }

    return $exePath
}

function Register-ContextMenu {
    param([string]$ExePath)

    Write-Header "Registering Context Menu"

    foreach ($regPath in $RegistryPaths) {
        $extension = ($regPath -split '\\')[4]  # Extract extension from path

        # Create registry key
        if (-not (Test-Path $regPath)) {
            New-Item -Path $regPath -Force | Out-Null
        }

        # Set display name
        Set-ItemProperty -Path $regPath -Name "(Default)" -Value "SubsTransformer"

        # Set icon
        Set-ItemProperty -Path $regPath -Name "Icon" -Value "`"$ExePath`",0"

        # Create command subkey
        $commandPath = Join-Path $regPath "command"
        if (-not (Test-Path $commandPath)) {
            New-Item -Path $commandPath -Force | Out-Null
        }

        # Set command
        Set-ItemProperty -Path $commandPath -Name "(Default)" -Value "`"$ExePath`" context `"%1`""

        Write-Success "Registered context menu for $extension"
    }
}

function Add-ToPath {
    Write-Header "Adding to PATH"

    $currentPath = [Environment]::GetEnvironmentVariable("Path", "User")

    if ($currentPath -notlike "*$InstallPath*") {
        $newPath = "$currentPath;$InstallPath"
        [Environment]::SetEnvironmentVariable("Path", $newPath, "User")
        Write-Success "Added $InstallPath to user PATH"
        Write-Info "You may need to restart your terminal for PATH changes to take effect."
    } else {
        Write-Info "$InstallPath is already in PATH"
    }
}

function Set-Configuration {
    Write-Header "Configuration"

    $configPath = Join-Path $InstallPath "appsettings.json"

    if ($DeepLApiKey) {
        # Update configuration with API key
        $config = @{
            DefaultLanguage = "en"
            TargetLanguage = "pl"
            TranslationMode = "DeepL"
            DeepLApiKey = $DeepLApiKey
            LocalLlmEndpoint = "http://localhost:11434/api/generate"
            LocalLlmModel = "llama3.2"
            MkvToolNixPath = ""
            FfmpegPath = ""
            MaxParallelTranslations = 5
            EnableTranslationCache = $true
        }

        $config | ConvertTo-Json | Set-Content -Path $configPath -Encoding UTF8
        Write-Success "Configuration saved with DeepL API key"
    }

    # Check for MKVToolNix
    $mkvPaths = @(
        "C:\Program Files\MKVToolNix",
        "C:\Program Files (x86)\MKVToolNix",
        "$env:LOCALAPPDATA\Programs\MKVToolNix"
    )

    foreach ($path in $mkvPaths) {
        if (Test-Path (Join-Path $path "mkvextract.exe")) {
            Write-Success "Found MKVToolNix at: $path"
            break
        }
    }

    $mkvFound = $false
    foreach ($path in $mkvPaths) {
        if (Test-Path (Join-Path $path "mkvextract.exe")) {
            $mkvFound = $true
            break
        }
    }

    if (-not $mkvFound) {
        Write-Warning "MKVToolNix not found. Please install it from https://mkvtoolnix.download/"
    }
}

function Uninstall-Application {
    Write-Header "Uninstalling $AppName"

    # Remove context menu entries
    foreach ($regPath in $RegistryPaths) {
        if (Test-Path $regPath) {
            Remove-Item -Path $regPath -Recurse -Force
            $extension = ($regPath -split '\\')[4]
            Write-Success "Removed context menu for $extension"
        }
    }

    # Remove from PATH
    $currentPath = [Environment]::GetEnvironmentVariable("Path", "User")
    if ($currentPath -like "*$InstallPath*") {
        $newPath = ($currentPath -split ';' | Where-Object { $_ -ne $InstallPath }) -join ';'
        [Environment]::SetEnvironmentVariable("Path", $newPath, "User")
        Write-Success "Removed from PATH"
    }

    # Remove installation directory
    if (Test-Path $InstallPath) {
        Remove-Item -Path $InstallPath -Recurse -Force
        Write-Success "Removed installation directory"
    }

    Write-Success "Uninstallation complete"
}

# Main execution
Write-Host ""
Write-Host "  ____        _     _____                     __                              " -ForegroundColor Blue
Write-Host " / ___| _   _| |__ |_   _| __ __ _ _ __  ___ / _| ___  _ __ _ __ ___   ___ _ __ " -ForegroundColor Blue
Write-Host " \___ \| | | | '_ \  | || '__/ _`` | '_ \/ __| |_ / _ \| '__| '_ `` _ \ / _ \ '__|" -ForegroundColor Blue
Write-Host "  ___) | |_| | |_) | | || | | (_| | | | \__ \  _| (_) | |  | | | | | |  __/ |   " -ForegroundColor Blue
Write-Host " |____/ \__,_|_.__/  |_||_|  \__,_|_| |_|___/_|  \___/|_|  |_| |_| |_|\___|_|   " -ForegroundColor Blue
Write-Host ""
Write-Host "  Subtitle Extraction & Translation Tool" -ForegroundColor Gray
Write-Host ""

if ($Uninstall) {
    Uninstall-Application
    exit 0
}

# Build (unless NoBuild or pre-built binaries exist)
$buildPath = "$SourcePath\publish"

if (-not $NoBuild) {
    if (Test-Path $ProjectPath) {
        $buildPath = Build-Application
    } elseif (-not (Test-Path $buildPath)) {
        Write-Error "No source code or pre-built binaries found."
        Write-Info "Please run this script from the project directory or provide pre-built binaries."
        exit 1
    }
}

# Install
$exePath = Install-Application -BuildPath $buildPath

# Register context menu
Register-ContextMenu -ExePath $exePath

# Add to PATH
Add-ToPath

# Configure
Set-Configuration

Write-Header "Installation Complete!"
Write-Host ""
Write-Info "You can now use SubsTransformer:"
Write-Host ""
Write-Host "  From terminal:" -ForegroundColor White
Write-Host "    sbtransformer extract movie.mkv" -ForegroundColor Gray
Write-Host "    sbtransformer translate subs.en.srt" -ForegroundColor Gray
Write-Host "    sbtransformer config" -ForegroundColor Gray
Write-Host ""
Write-Host "  From context menu:" -ForegroundColor White
Write-Host "    Right-click any .mkv, .srt, or .ass file" -ForegroundColor Gray
Write-Host ""

if (-not $DeepLApiKey) {
    Write-Warning "Don't forget to configure your DeepL API key:"
    Write-Host "    sbtransformer config" -ForegroundColor Gray
    Write-Host ""
}
