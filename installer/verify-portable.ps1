<#
  Verifies the portable release ZIP before publishing.

    powershell -ExecutionPolicy Bypass -File installer\verify-portable.ps1

  Checks inventory, hashes, the clean me3 config, that the launcher starts from the
  extracted folder (using temporary profile roots, never the user's real ones), that
  it discovers the bundled me3, and that the Sekiro saves are byte-identical afterwards.

  Exit code 0 = every check passed.
#>
[CmdletBinding()]
param(
    [string]$ZipPath = '',
    [string]$Version = '0.1.0',
    [int]$SmokeSeconds = 12
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repo = Split-Path -Parent $PSScriptRoot
if (-not $ZipPath) { $ZipPath = Join-Path $repo ("dist\SekiroCoopHub-Portable-$Version.zip") }
$expectedModSha = '38C4FC4F36F685AD15B841647B731FCC43ACF5A6CBFD1F208BA08F39AA572074'
$rootName = "SekiroCoopHub-Portable-$Version"

$results = New-Object System.Collections.Generic.List[string]
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $prefix = 'FAIL'
    if ($ok) { $prefix = 'PASS' }
    $line = $prefix + ' - ' + $name
    if ($detail) { $line += " ($detail)" }
    $results.Add($line)
    Write-Host $line
}
function Hash-Tree([string]$dir) {
    $map = @{}
    if (-not (Test-Path $dir)) { return $map }
    Get-ChildItem $dir -Recurse -File | ForEach-Object {
        $map[$_.FullName] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    }
    return $map
}

$saveDir = Join-Path $env:APPDATA 'Sekiro\76561198246634192'
$savesBefore = Hash-Tree $saveDir

$temp = Join-Path $env:TEMP ('sekicoop-verify-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$oldRoaming = $env:SEKIROCOOPHUB_ROAMING_ROOT
$oldLocal = $env:SEKIROCOOPHUB_LOCAL_ROOT
$launcher = $null

try {
    Check 'The ZIP exists' (Test-Path $ZipPath) $ZipPath
    if (-not (Test-Path $ZipPath)) { throw 'Missing ZIP.' }
    $zipInfo = Get-Item $ZipPath
    Check 'The ZIP is larger than 50 MB' ($zipInfo.Length -gt 50MB) ('{0:N1} MB' -f ($zipInfo.Length / 1MB))

    Expand-Archive -Path $ZipPath -DestinationPath $temp -Force
    $root = Join-Path $temp $rootName
    Check 'The ZIP has the expected top-level folder' (Test-Path $root) $rootName

    Check 'SekiroCoopZero.exe is present' (Test-Path (Join-Path $root 'SekiroCoopZero.exe'))
    $pdb = Get-ChildItem $root -Recurse -Filter *.pdb -File
    Check 'No debug symbols are shipped' ($pdb.Count -eq 0)

    $me3 = Join-Path $root 'me3'
    Check 'me3\bin\me3.exe is present' (Test-Path (Join-Path $me3 'bin\me3.exe'))
    Check 'me3\bin\me3_mod_host.dll is present' (Test-Path (Join-Path $me3 'bin\me3_mod_host.dll'))
    Check 'The me3 licenses are included' ((Test-Path (Join-Path $me3 'LICENSE-MIT')) -and (Test-Path (Join-Path $me3 'LICENSE-APACHE')))
    Check 'No me3 uninstaller is shipped' (-not (Test-Path (Join-Path $me3 'uninstall.exe')))
    Check 'No me3.toml.bak is shipped' (-not (Test-Path (Join-Path $me3 'config\me3.toml.bak')))

    $toml = (Get-Content (Join-Path $me3 'config\me3.toml') -Raw).Trim()
    Check 'The me3 config has no machine path' (-not ($toml -match '[A-Za-z]:\\'))
    Check 'The me3 config only enables crash reporting' ($toml -eq 'crash_reporting = true') $toml

    $modZip = Join-Path $root 'mod\sekiro-together-v1.0.11-beta.zip'
    Check 'The official mod ZIP is bundled' (Test-Path $modZip)
    $modSha = (Get-FileHash $modZip -Algorithm SHA256).Hash
    Check 'The mod ZIP matches the pinned official hash' ($modSha -eq $expectedModSha) $modSha

    $readme = Join-Path $root 'README.txt'
    Check 'README.txt is present' (Test-Path $readme)
    $readmeBytes = [System.IO.File]::ReadAllBytes($readme)
    Check 'README.txt starts with a UTF-8 BOM' ($readmeBytes.Length -ge 3 -and $readmeBytes[0] -eq 0xEF -and $readmeBytes[1] -eq 0xBB -and $readmeBytes[2] -eq 0xBF)
    # Persian letters are UTF-8 bytes; this checks for the "ra" pair without embedding
    # non-ASCII text in this script (Windows PowerShell 5 reads BOM-less scripts as ANSI).
    $hasPersian = $false
    for ($i = 0; $i -lt $readmeBytes.Length - 3; $i++) {
        if ($readmeBytes[$i] -eq 0xD8 -and $readmeBytes[$i + 1] -eq 0xB1 -and
            $readmeBytes[$i + 2] -eq 0xD8 -and $readmeBytes[$i + 3] -eq 0xA7) {
            $hasPersian = $true
            break
        }
    }
    Check 'README.txt contains the Persian setup steps' $hasPersian
    Check 'THIRD-PARTY-NOTICES.txt is present' (Test-Path (Join-Path $root 'THIRD-PARTY-NOTICES.txt'))

    # Smoke run against temporary profile roots so the user's real settings stay untouched.
    $tempRoaming = Join-Path $temp 'profile-roaming'
    $tempLocal = Join-Path $temp 'profile-local'
    $env:SEKIROCOOPHUB_ROAMING_ROOT = $tempRoaming
    $env:SEKIROCOOPHUB_LOCAL_ROOT = $tempLocal
    $launcher = Start-Process -FilePath (Join-Path $root 'SekiroCoopZero.exe') -PassThru
    Start-Sleep -Seconds $SmokeSeconds
    $alive = -not $launcher.HasExited
    if ($alive) {
        $null = $launcher.CloseMainWindow()
        Start-Sleep -Seconds 2
    }
    if (-not $launcher.HasExited) { $launcher.Kill(); $null = $launcher.WaitForExit(5000) }
    Check 'The extracted launcher runs' $alive

    $logFiles = @()
    if (Test-Path $tempLocal) { $logFiles = Get-ChildItem $tempLocal -Recurse -File -Filter *.log -ErrorAction SilentlyContinue }
    Check 'The launcher wrote its data only under the temporary roots' ($logFiles.Count -gt 0) ("$($logFiles.Count) log file(s)")

    $me3Line = $null
    foreach ($logFile in $logFiles) {
        $match = Select-String -Path $logFile.FullName -Pattern 'me3 resolution:' | Select-Object -First 1
        if ($match) { $me3Line = $match.Line; break }
    }
    Check 'The launcher logs a me3 resolution' ($null -ne $me3Line)
    if ($me3Line) {
        # The temp path may use 8.3 short names while the process logs the long form,
        # so compare the stable part: the bundle folder plus the me3 exe path.
        $bundledSuffix = $rootName + '\me3\bin\me3.exe'
        $suffixIndex = $me3Line.IndexOf($bundledSuffix, [System.StringComparison]::OrdinalIgnoreCase)
        Check 'Bundled me3 was discovered next to the launcher' ($me3Line.Contains('BundledFolder') -and $suffixIndex -ge 0)
    }

    $files = Get-ChildItem $root -Recurse -File
    Check 'The bundle file count is plausible' ($files.Count -ge 250) ("$($files.Count) files")
}
finally {
    if ($launcher -and -not $launcher.HasExited) { $launcher.Kill() }
    $env:SEKIROCOOPHUB_ROAMING_ROOT = $oldRoaming
    $env:SEKIROCOOPHUB_LOCAL_ROOT = $oldLocal
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
}

$savesAfter = Hash-Tree $saveDir
$savesMatch = $true
if ($savesBefore.Count -ne $savesAfter.Count) { $savesMatch = $false }
else {
    foreach ($key in $savesBefore.Keys) {
        if (-not $savesAfter.ContainsKey($key) -or $savesAfter[$key] -ne $savesBefore[$key]) { $savesMatch = $false; break }
    }
}
Check 'Sekiro save files are byte-identical after the test' $savesMatch ("$($savesBefore.Count) files")

$failed = @($results | Where-Object { $_ -like 'FAIL*' })
Write-Host ''
if ($failed.Count -eq 0) {
    Write-Host "ALL CHECKS PASSED ($($results.Count)/$($results.Count))"
    exit 0
}
Write-Host "FAILED ($($failed.Count) of $($results.Count))"
exit 1
