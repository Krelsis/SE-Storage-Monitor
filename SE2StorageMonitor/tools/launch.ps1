param([string]$SteamDir)
$ErrorActionPreference = "Stop"

$plugin = Join-Path $PSScriptRoot "SE2StorageMonitor.dll"
if (-not (Test-Path $plugin)) { throw "SE2StorageMonitor.dll not found next to this script." }

$minimumVersion = [version]"0.0"
$builtFor = Join-Path $PSScriptRoot "built-for.txt"
if (Test-Path $builtFor) { [void][version]::TryParse((Get-Content $builtFor -Raw).Trim(), [ref]$minimumVersion) }

$findArgs = @{}
if ($SteamDir) { $findArgs.SteamDir = $SteamDir }
$line = & (Join-Path $PSScriptRoot "find-game.ps1") @findArgs | Select-Object -First 1
if ($line -notmatch '^Steam\|') { throw "$line" }

$gameInfo = $line -split '\|'
$gameDir = $gameInfo[1]
$gameVersion = $null
[void][version]::TryParse($gameInfo[2], [ref]$gameVersion)
$gameExe = Join-Path $gameDir "SpaceEngineers2.exe"
if ($gameVersion -and $gameVersion -lt $minimumVersion) {
    throw "This plugin needs Space Engineers 2 $minimumVersion or newer; Steam has $gameVersion."
}

Write-Host "Game:   $gameExe ($gameVersion)"
Write-Host "Plugin: $plugin"
Start-Process $gameExe -WorkingDirectory $gameDir -ArgumentList "`"-plugins:$plugin`""
