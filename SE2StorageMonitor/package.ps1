param([string]$Version = "0.1.1")
$ErrorActionPreference = "Stop"

$repo = $PSScriptRoot
$project = Join-Path $repo "SE2StorageMonitor.csproj"
$dist = Join-Path $repo "dist"
$name = "SE2StorageMonitor"
$retailDir = 'A:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
$playtestDir = 'A:\SteamLibrary\steamapps\common\SpaceEngineers2Playtest\Game2'

foreach ($gameDir in @($retailDir, $playtestDir)) {
    if (-not (Test-Path (Join-Path $gameDir "Game2.Simulation.dll"))) {
        throw "Required SE2 game assemblies not found: $gameDir"
    }
}

function Build-Package([string]$Variant, [string]$GameDir) {
    dotnet build $project -c Release --nologo -v q -p:"Game2Dir=$GameDir"
    if ($LASTEXITCODE -ne 0) { throw "$Variant Release build failed" }

    $folder = if ($Variant -eq "retail") {
        Join-Path $dist (Join-Path $Version "retail")
    } else {
        Join-Path $dist (Join-Path $Version "multiplayer playtest")
    }

    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    New-Item -ItemType Directory -Force $folder | Out-Null

    Copy-Item (Join-Path $repo "bin\Release\$name.dll") $folder
    Copy-Item (Join-Path $repo "bin\Release\0Harmony.dll") $folder
    Copy-Item (Join-Path $repo "tools\launch.cmd") $folder
    Copy-Item (Join-Path $repo "tools\launch.ps1") $folder
    if ($Variant -eq "retail") {
        Copy-Item (Join-Path $repo "tools\find-retail-game.ps1") (Join-Path $folder "find-game.ps1")
    } else {
        Copy-Item (Join-Path $repo "tools\find-game.ps1") $folder
    }
    Copy-Item (Join-Path $repo "..\README.md") $folder

    $harmonyLicense = Join-Path $repo "tools\0Harmony-LICENSE.txt"
    if (-not (Test-Path $harmonyLicense)) {
        throw "tools\0Harmony-LICENSE.txt is missing."
    }
    Copy-Item $harmonyLicense $folder

    $simulation = Join-Path $GameDir "Game2.Simulation.dll"
    Set-Content (Join-Path $folder "built-for.txt") (Get-Item $simulation).VersionInfo.FileVersion -Encoding ascii

    $zip = Join-Path $dist "${name}_v${Version}_${Variant}.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($file in Get-ChildItem $folder -Recurse -File) {
            $entry = $file.FullName.Substring((Get-Item $folder).FullName.Length + 1).Replace('\', '/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry) | Out-Null
        }
    } finally {
        $archive.Dispose()
    }

    Write-Host "Package extracted: $folder"
    Write-Host "Package zip:      $zip"
}

Build-Package "retail" $retailDir
Build-Package "playtest" $playtestDir
