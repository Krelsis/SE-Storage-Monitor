param([string]$SteamDir, [switch]$Rediscover, [switch]$First)
$ErrorActionPreference = "SilentlyContinue"

$configDir = Join-Path $env:LOCALAPPDATA "prototype-engineers"
$configFile = Join-Path $configDir "steam-path.txt"

function Test-SteamRoot([string]$dir) { $dir -and (Test-Path (Join-Path $dir "steamapps")) }
function Save-SteamRoot([string]$dir) {
    New-Item -ItemType Directory -Force $configDir | Out-Null
    [IO.File]::WriteAllText($configFile, $dir, [Text.UTF8Encoding]::new($false))
}

$steamRoot = $null
if ($SteamDir) {
    $SteamDir = $SteamDir.Trim('"').TrimEnd('\', '/')
    if (-not (Test-SteamRoot $SteamDir)) { Write-Output "STEAM NOT FOUND"; exit 1 }
    $steamRoot = (Resolve-Path $SteamDir).Path
    Save-SteamRoot $steamRoot
}
if (-not $steamRoot -and -not $Rediscover -and (Test-Path $configFile)) {
    $remembered = (Get-Content $configFile -Raw).Trim()
    if (Test-SteamRoot $remembered) { $steamRoot = $remembered }
}
if (-not $steamRoot) {
    $candidates = @()
    foreach ($key in "HKCU:\Software\Valve\Steam", "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam", "HKLM:\SOFTWARE\Valve\Steam") {
        $p = Get-ItemProperty $key
        foreach ($v in @($p.SteamPath, $p.InstallPath)) { if ($v) { $candidates += $v.Replace('/', '\') } }
    }
    $candidates += (Join-Path ${env:ProgramFiles(x86)} "Steam"), (Join-Path $env:ProgramFiles "Steam")
    $steamRoot = $candidates | Where-Object { Test-SteamRoot $_ } | Select-Object -First 1
    if (-not $steamRoot) { Write-Output "STEAM NOT FOUND"; exit 1 }
    $steamRoot = (Resolve-Path $steamRoot).Path
    Save-SteamRoot $steamRoot
}

$libraries = @($steamRoot)
foreach ($vdfName in "steamapps\libraryfolders.vdf", "config\libraryfolders.vdf") {
    $vdf = Join-Path $steamRoot $vdfName
    if (-not (Test-Path $vdf)) { continue }
    foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
        $libraries += $m.Groups[1].Value.Replace('\\', '\')
    }
}

foreach ($lib in $libraries | Select-Object -Unique) {
    $manifest = Join-Path $lib "steamapps\appmanifest_1133870.acf"
    if (-not (Test-Path $manifest)) { continue }
    $installDir = "SpaceEngineers2"
    $match = [regex]::Match((Get-Content $manifest -Raw), '"installdir"\s+"([^"]+)"')
    if ($match.Success) { $installDir = $match.Groups[1].Value }
    $root = Join-Path $lib "steamapps\common\$installDir"
    foreach ($dir in (Join-Path $root "Game2"), $root) {
        if ((Test-Path (Join-Path $dir "SpaceEngineers2.exe")) -and (Test-Path (Join-Path $dir "Game2.Simulation.dll"))) {
            $full = (Resolve-Path $dir).Path
            $ver = (Get-Item (Join-Path $full "Game2.Simulation.dll")).VersionInfo.FileVersion
            Write-Output "Steam|$full|$ver"
            exit 0
        }
    }
}

Write-Output "GAME NOT FOUND"
exit 1
