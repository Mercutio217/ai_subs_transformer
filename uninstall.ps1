#Requires -Version 5.1
<#
.SYNOPSIS
    Uninstalls SubsTransformer by delegating to install.ps1 -Uninstall
.DESCRIPTION
    This is a small wrapper that calls `install.ps1 -Uninstall` so users
    can run a dedicated uninstall script.
#>

$ScriptDir = Split-Path -Path $MyInvocation.MyCommand.Path -Parent
$InstallScript = Join-Path $ScriptDir 'install.ps1'

if (Test-Path $InstallScript) {
    & $InstallScript -Uninstall
    exit $LASTEXITCODE
} else {
    Write-Host "install.ps1 not found in $ScriptDir. Cannot uninstall." -ForegroundColor Red
    exit 1
}
