<#
  Builds the Sekiro Co-op Zero Windows installer.

    powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1

  Output: dist\SekiroCoopHub-Setup-<version>.exe

  The script only writes into <repo>\dist. It never touches the game folder,
  the Sekiro save folder (%APPDATA%\Sekiro) or %LOCALAPPDATA%\SekiroCoopHub.
#>
[CmdletBinding()]
param(
    # Skip the dotnet publish and package whatever is already in dist\publish.
    [switch]$PackageOnly,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot          # H:\sekiro
$publishDir = Join-Path $repo 'dist\publish'
$setupScript = Join-Path $PSScriptRoot 'setup.iss'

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

function Find-ISCC {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    )
    foreach ($c in $candidates) { if (Test-Path $c) { return $c } }
    throw 'ISCC.exe not found. Install Inno Setup 6 or 7 (per-user install is enough).'
}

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

$iscc = Find-ISCC
Write-Host "ISCC  : $iscc"
& $iscc $setupScript
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)." }

$setup = Get-ChildItem (Join-Path $repo 'dist') -Filter 'SekiroCoopHub-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host ("Done  : {0} ({1:N1} MB)" -f $setup.FullName, ($setup.Length / 1MB))
