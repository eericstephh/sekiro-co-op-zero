<#
  Builds the portable release bundle: launcher + me3 + official mod ZIP + docs.

    powershell -ExecutionPolicy Bypass -File installer\build-portable.ps1

  Output: dist\SekiroCoopHub-Portable-<version>.zip

  The script writes only into <repo>\dist. It never touches the game folder,
  the Sekiro save folder (%APPDATA%\Sekiro) or %LOCALAPPDATA%\SekiroCoopHub.
#>
[CmdletBinding()]
param(
    # Skip the dotnet publish and package whatever is already in dist\publish.
    [switch]$PackageOnly,
    [string]$Configuration = 'Release',
    [string]$Version = '0.1.0',
    # Folder that contains bin\me3.exe; defaults to <repo>\me3.
    [string]$Me3Source = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo 'dist'
$publishDir = Join-Path $dist 'publish'
$modZip = Join-Path $repo '.phase3a\sekiro-together-v1.0.11-beta.zip'
# Pinned in src\SekiroCoopHub.Core\Models\ModReleaseModels.cs (OfficialModRelease).
$expectedModSha = '38C4FC4F36F685AD15B841647B731FCC43ACF5A6CBFD1F208BA08F39AA572074'
if (-not $Me3Source) { $Me3Source = Join-Path $repo 'me3' }

$rootName = "SekiroCoopHub-Portable-$Version"
$zipPath = Join-Path $dist "$rootName.zip"
$stageRoot = Join-Path $dist ('portable-stage-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$stage = Join-Path $stageRoot $rootName

function Find-DotNet {
    $candidates = @()
    $onPath = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($onPath) { $candidates += $onPath.Source }
    $candidates += Join-Path $env:LOCALAPPDATA 'Temp\opencode\dotnet8\dotnet.exe'
    $candidates += Join-Path $env:LOCALAPPDATA 'Temp\opencode\dotnet-install\sdk\dotnet.exe'
    $candidates += Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'

    foreach ($c in $candidates) {
        if (-not $c -or -not (Test-Path $c)) { continue }
        $sdks = & $c --list-sdks 2>$null
        if ($sdks) { return $c }
    }
    throw 'No .NET SDK found. Install the .NET 8 SDK or restore the portable SDK under %LOCALAPPDATA%\Temp\opencode\dotnet8.'
}

# 1) Launcher build (self-contained, no .NET install needed on the target PC).
if (-not $PackageOnly) {
    $dotnet = Find-DotNet
    Write-Host "SDK   : $dotnet"
    if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
    & $dotnet publish (Join-Path $repo 'src\SekiroCoopHub.Presentation\SekiroCoopHub.Presentation.csproj') `
        -c $Configuration -r win-x64 --self-contained true -o $publishDir -v m
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
    Get-ChildItem $publishDir -Recurse -Filter *.pdb | Remove-Item -Force
}

if (-not (Test-Path (Join-Path $publishDir 'SekiroCoopZero.exe'))) {
    throw "Nothing to package: $publishDir\SekiroCoopZero.exe is missing."
}

# 2) Verify the official mod ZIP against the pinned hash before shipping it.
if (-not (Test-Path $modZip)) { throw "Official mod ZIP not found: $modZip" }
$modSha = (Get-FileHash $modZip -Algorithm SHA256).Hash
if ($modSha -ne $expectedModSha) {
    throw "The mod ZIP does not match the pinned official release. Expected $expectedModSha, got $modSha."
}
Write-Host "Mod   : $modZip ($modSha)"

# 3) me3 must contain the files the launcher looks for.
foreach ($required in @('bin\me3.exe', 'bin\me3_mod_host.dll')) {
    if (-not (Test-Path (Join-Path $Me3Source $required))) {
        throw "The me3 source folder does not contain $required : $Me3Source"
    }
}

# 4) Stage the bundle.
if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item (Join-Path $publishDir '*') -Destination $stage -Recurse -Force

$me3Target = Join-Path $stage 'me3'
Copy-Item $Me3Source -Destination $me3Target -Recurse -Force
Remove-Item (Join-Path $me3Target 'uninstall.exe') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $me3Target 'config\me3.toml.bak') -Force -ErrorAction SilentlyContinue
# Ship a clean config: the launcher passes the game path and --skip-steam-init on the
# command line, so a machine-specific [game.sekiro] entry must not leak into the bundle.
$configDir = Join-Path $me3Target 'config'
if (-not (Test-Path $configDir)) { New-Item -ItemType Directory -Path $configDir -Force | Out-Null }
Set-Content -Path (Join-Path $configDir 'me3.toml') -Value 'crash_reporting = true' -Encoding ASCII

$modTarget = Join-Path $stage 'mod'
New-Item -ItemType Directory -Path $modTarget -Force | Out-Null
Copy-Item $modZip -Destination $modTarget -Force

# Documents are copied as UTF-8 with BOM so Windows Notepad shows the Persian text.
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
foreach ($doc in @('README-portable.txt', 'THIRD-PARTY-NOTICES.txt')) {
    $src = Join-Path $PSScriptRoot $doc
    $dstName = if ($doc -eq 'README-portable.txt') { 'README.txt' } else { $doc }
    [System.IO.File]::WriteAllText(
        (Join-Path $stage $dstName),
        [System.IO.File]::ReadAllText($src, [System.Text.Encoding]::UTF8),
        $utf8Bom)
}

# 5) Safety check: no machine-specific path may leak into the staged config.
$toml = Get-Content (Join-Path $me3Target 'config\me3.toml') -Raw
if ($toml -match '[A-Za-z]:\\') {
    throw "The staged me3.toml still contains a machine path: $toml"
}

# 6) Compress the staged folder (the ZIP keeps a single top-level folder).
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stageRoot,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)

$fileCount = (Get-ChildItem $stageRoot -Recurse -File).Count
$bundleMb = ((Get-ChildItem $stageRoot -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB
Remove-Item $stageRoot -Recurse -Force

$zipInfo = Get-Item $zipPath
$zipSha = (Get-FileHash $zipPath -Algorithm SHA256).Hash
Write-Host ("Stage : {0} files, {1:N1} MB uncompressed" -f $fileCount, $bundleMb)
Write-Host ("Done  : {0} ({1:N1} MB)" -f $zipPath, ($zipInfo.Length / 1MB))
Write-Host "SHA256: $zipSha"
