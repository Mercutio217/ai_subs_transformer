#!/bin/bash
#
# SubsTransformer Linux Installer
#
# This script installs SubsTransformer on Linux (including DietPi/Raspberry Pi):
# 1. Builds the application (if source is available and dotnet SDK present)
# 2. Copies binaries to ~/.local/share/SubsTransformer
# 3. Creates symlink in ~/.local/bin for PATH access
# 4. Optionally configures the DeepL API key
#
# Usage:
#   ./install.sh                    # Build and install
#   ./install.sh --no-build         # Install pre-built binaries only
#   ./install.sh --uninstall        # Remove installation
#   ./install.sh --api-key "key"    # Install with DeepL API key
#

set -e

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
CYAN='\033[0;36m'
NC='\033[0m' # No Color

# Configuration
APP_NAME="SubsTransformer"
EXE_NAME="sbtransformer"
INSTALL_DIR="$HOME/.local/share/SubsTransformer"
BIN_DIR="$HOME/.local/bin"
SOURCE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_PATH="$SOURCE_DIR/src/SubsTransformer/SubsTransformer.csproj"

# Parse arguments
UNINSTALL=false
NO_BUILD=false
DEEPL_API_KEY=""

while [[ $# -gt 0 ]]; do
    case $1 in
        --uninstall|-u)
            UNINSTALL=true
            shift
            ;;
        --no-build)
            NO_BUILD=true
            shift
            ;;
        --api-key)
            DEEPL_API_KEY="$2"
            shift 2
            ;;
        *)
            echo -e "${RED}Unknown option: $1${NC}"
            exit 1
            ;;
    esac
done

print_header() {
    echo ""
    echo -e "${CYAN}================================${NC}"
    echo -e "${CYAN} $1${NC}"
    echo -e "${CYAN}================================${NC}"
    echo ""
}

print_success() {
    echo -e "${GREEN}[OK]${NC} $1"
}

print_info() {
    echo -e "${BLUE}[INFO]${NC} $1"
}

print_warning() {
    echo -e "${YELLOW}[WARN]${NC} $1"
}

print_error() {
    echo -e "${RED}[ERROR]${NC} $1"
}

detect_architecture() {
    local arch=$(uname -m)
    case $arch in
        x86_64)
            echo "linux-x64"
            ;;
        aarch64|arm64)
            echo "linux-arm64"
            ;;
        armv7l|armhf)
            echo "linux-arm"
            ;;
        *)
            print_warning "Unknown architecture: $arch, defaulting to linux-x64"
            echo "linux-x64"
            ;;
    esac
}

check_dotnet_sdk() {
    if command -v dotnet &> /dev/null; then
        local version=$(dotnet --version 2>/dev/null || echo "0")
        if [[ "$version" == 10.* ]] || [[ "$version" == 9.* ]] || [[ "$version" == 8.* ]]; then
            return 0
        fi
        print_warning ".NET SDK version $version found. .NET 10+ recommended."
        return 0
    fi
    return 1
}

build_application() {
    print_header "Building Application"

    if [ ! -f "$PROJECT_PATH" ]; then
        print_error "Project file not found: $PROJECT_PATH"
        exit 1
    fi

    if ! check_dotnet_sdk; then
        print_error ".NET SDK is required to build from source."
        print_info "Install from: https://dotnet.microsoft.com/download"
        print_info "On DietPi: dietpi-software install 188"
        exit 1
    fi

    local runtime=$(detect_architecture)
    print_info "Building for $runtime..."

    local publish_dir="$SOURCE_DIR/publish"

    if ! dotnet publish "$PROJECT_PATH" \
        -c Release \
        -r "$runtime" \
        --self-contained false \
        -o "$publish_dir" 2>&1; then
        print_error "Build failed"
        exit 1
    fi

    print_success "Build completed successfully"
    echo "$publish_dir"
}

install_application() {
    local build_path="$1"

    print_header "Installing $APP_NAME"

    # Create installation directory
    mkdir -p "$INSTALL_DIR"
    print_success "Created installation directory: $INSTALL_DIR"

    # Copy files
    print_info "Copying files..."
    cp -r "$build_path"/* "$INSTALL_DIR/"

    # Make executable
    chmod +x "$INSTALL_DIR/$EXE_NAME"
    print_success "Files copied to $INSTALL_DIR"

    # Verify executable exists
    if [ ! -f "$INSTALL_DIR/$EXE_NAME" ]; then
        print_error "Executable not found after installation: $INSTALL_DIR/$EXE_NAME"
        exit 1
    fi

    # Create bin directory and symlink
    mkdir -p "$BIN_DIR"
    ln -sf "$INSTALL_DIR/$EXE_NAME" "$BIN_DIR/$EXE_NAME"
    print_success "Created symlink: $BIN_DIR/$EXE_NAME"

    # Check if bin is in PATH
    if [[ ":$PATH:" != *":$BIN_DIR:"* ]]; then
        print_warning "$BIN_DIR is not in your PATH"
        print_info "Add this to your ~/.bashrc or ~/.profile:"
        echo ""
        echo "    export PATH=\"\$HOME/.local/bin:\$PATH\""
        echo ""
    fi
}

configure_application() {
    print_header "Configuration"

    local config_dir="$HOME/.config/SubsTransformer"
    local config_file="$config_dir/appsettings.json"

    # Create config directory
    mkdir -p "$config_dir"

    if [ -n "$DEEPL_API_KEY" ]; then
        # Create configuration with API key
        cat > "$config_file" << EOF
{
  "DefaultLanguage": "en",
  "TargetLanguage": "pl",
  "TranslationMode": "DeepL",
  "DeepLApiKey": "$DEEPL_API_KEY",
  "LocalLlmEndpoint": "http://localhost:11434/api/generate",
  "LocalLlmModel": "llama3.2",
  "MkvToolNixPath": "",
  "FfmpegPath": "",
  "MaxParallelTranslations": 5,
  "EnableTranslationCache": true
}
EOF
        print_success "Configuration saved with DeepL API key"
    elif [ ! -f "$config_file" ]; then
        # Create default configuration
        cat > "$config_file" << EOF
{
  "DefaultLanguage": "en",
  "TargetLanguage": "pl",
  "TranslationMode": "DeepL",
  "DeepLApiKey": "",
  "LocalLlmEndpoint": "http://localhost:11434/api/generate",
  "LocalLlmModel": "llama3.2",
  "MkvToolNixPath": "",
  "FfmpegPath": "",
  "MaxParallelTranslations": 5,
  "EnableTranslationCache": true
}
EOF
        print_info "Created default configuration at $config_file"
    fi

    # Check for MKVToolNix
    if command -v mkvextract &> /dev/null; then
        print_success "Found mkvextract in PATH"
    elif [ -x "/usr/bin/mkvextract" ]; then
        print_success "Found MKVToolNix at /usr/bin"
    else
        print_warning "MKVToolNix not found."
        print_info "Install with: sudo apt install mkvtoolnix"
        print_info "On DietPi: sudo apt install mkvtoolnix"
    fi

    # Check for FFmpeg (optional)
    if command -v ffmpeg &> /dev/null; then
        print_success "Found ffmpeg in PATH"
    else
        print_info "FFmpeg not found (optional)"
    fi
}

uninstall_application() {
    print_header "Uninstalling $APP_NAME"

    # Remove symlink
    if [ -L "$BIN_DIR/$EXE_NAME" ]; then
        rm -f "$BIN_DIR/$EXE_NAME"
        print_success "Removed symlink"
    fi

    # Remove installation directory
    if [ -d "$INSTALL_DIR" ]; then
        rm -rf "$INSTALL_DIR"
        print_success "Removed installation directory"
    fi

    # Ask about config
    local config_dir="$HOME/.config/SubsTransformer"
    if [ -d "$config_dir" ]; then
        read -p "Remove configuration files in $config_dir? [y/N] " -n 1 -r
        echo
        if [[ $REPLY =~ ^[Yy]$ ]]; then
            rm -rf "$config_dir"
            print_success "Removed configuration directory"
        else
            print_info "Configuration preserved at $config_dir"
        fi
    fi

    print_success "Uninstallation complete"
}

# Main execution
echo ""
echo -e "${BLUE}  ____        _     _____                     __                              ${NC}"
echo -e "${BLUE} / ___| _   _| |__ |_   _| __ __ _ _ __  ___ / _| ___  _ __ _ __ ___   ___ _ __ ${NC}"
echo -e "${BLUE} \\___ \\| | | | '_ \\  | || '__/ _\` | '_ \\/ __| |_ / _ \\| '__| '_ \` _ \\ / _ \\ '__|${NC}"
echo -e "${BLUE}  ___) | |_| | |_) | | || | | (_| | | | \\__ \\  _| (_) | |  | | | | | |  __/ |   ${NC}"
echo -e "${BLUE} |____/ \\__,_|_.__/  |_||_|  \\__,_|_| |_|___/_|  \\___/|_|  |_| |_| |_|\\___|_|   ${NC}"
echo ""
echo -e "  Subtitle Extraction & Translation Tool"
echo ""

if [ "$UNINSTALL" = true ]; then
    uninstall_application
    exit 0
fi

# Build or use pre-built
build_path="$SOURCE_DIR/publish"

if [ "$NO_BUILD" = false ]; then
    if [ -f "$PROJECT_PATH" ]; then
        build_path=$(build_application)
    elif [ ! -d "$build_path" ]; then
        print_error "No source code or pre-built binaries found."
        print_info "Please run this script from the project directory or provide pre-built binaries in ./publish"
        exit 1
    fi
else
    if [ ! -d "$build_path" ]; then
        print_error "Pre-built binaries not found in $build_path"
        exit 1
    fi
fi

# Install
install_application "$build_path"

# Configure
configure_application

print_header "Installation Complete!"
echo ""
print_info "You can now use SubsTransformer:"
echo ""
echo "  From terminal:"
echo "    $EXE_NAME extract movie.mkv --lang en"
echo "    $EXE_NAME translate subs.en.srt --target pl"
echo "    $EXE_NAME config"
echo ""

if [ -z "$DEEPL_API_KEY" ]; then
    print_warning "Don't forget to configure your DeepL API key:"
    echo "    $EXE_NAME config"
    echo ""
fi
