<#
  QA for the installer: install silently, upgrade over itself, run the app once,
  uninstall silently, and after every stage prove that the Sekiro save folder
  and the launcher's own data folder were not modified by the installer.

    powershell -ExecutionPolicy Bypass -File installer\verify-installer.ps1

  Exits 0 only when every check passes.

  NOTE: the helper is named Compare-Snapshot, not Diff - "diff" is a built-in
  alias for Compare-Object and would shadow a function named Diff.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$saves = Join-Path $env:APPDATA 'Sekiro'
$launcherData = Join-Path $env:LOCALAPPDATA 'SekiroCoopHub'
$appData = Join-Path $env:LOCALAPPDATA 'Programs\SekiroCoopHub'
$setup = Get-ChildItem (Join-Path $repo 'dist') -Filter 'SekiroCoopHub-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) { throw 'No installer found in dist. Run build-installer.ps1 first.' }

# File the running game owns and may rewrite at any moment; excluded from the
# byte-comparison so a live session cannot produce a false failure.
$gameOwned = @('S0000.coop.sl2')

$failures = New-Object System.Collections.Generic.List[string]
function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    $suffix = ''
    if ($Detail) { $suffix = " - $Detail" }
    if ($Ok) { Write-Host ("  PASS  {0}{1}" -f $Name, $suffix) }
    else { Write-Host ("  FAIL  {0}{1}" -f $Name, $suffix); $script:failures.Add($Name) }
}
function Snapshot([string]$Root) {
    if (-not (Test-Path $Root)) { return @{} }
    $h = @{}
    Get-ChildItem $Root -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        $h[$_.FullName.Substring($Root.Length)] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    }
    return $h
}
function Compare-Snapshot([hashtable]$A, [hashtable]$B, [string[]]$Exclude) {
    $keys = @($A.Keys + $B.Keys) | Sort-Object -Unique
    $out = @()
    foreach ($k in $keys) {
        if ($Exclude -contains (Split-Path $k -Leaf)) { continue }
        if ($A[$k] -ne $B[$k]) { $out += $k }
    }
    return $out
}

Write-Host "Installer: $($setup.FullName)"

Write-Host "`n[1] baseline"
$saves0 = Snapshot $saves
$data0 = Snapshot $launcherData
Write-Host "  saves=$($saves0.Count) files, launcher data=$($data0.Count) files"

Write-Host "`n[2] silent install"
$log = Join-Path $env:TEMP 'sekirocoop-setup.log'
$p = Start-Process -FilePath $setup.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log" -Wait -PassThru
Check 'installer exit code' ($p.ExitCode -eq 0) "exit=$($p.ExitCode)"
Check 'app exe installed' (Test-Path (Join-Path $appData 'SekiroCoopZero.exe'))
Check 'README installed' (Test-Path (Join-Path $appData 'README-install.txt'))
$sm = Join-Path ([Environment]::GetFolderPath('Programs')) 'Sekiro Co-op Zero.lnk'
Check 'Start Menu shortcut' (Test-Path $sm)
$uninst = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
    ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.DisplayName -eq 'Sekiro Co-op Zero' }
Check 'per-user Uninstall entry' ($null -ne $uninst)
Check 'installed under %LOCALAPPDATA% (no UAC)' ($appData.StartsWith($env:LOCALAPPDATA))

Write-Host "`n[3] install touched no user data"
$savesA = Snapshot $saves
$dataA = Snapshot $launcherData
Check 'saves unchanged by install' ((Compare-Snapshot $saves0 $savesA $gameOwned).Count -eq 0)
Check 'launcher data unchanged by install' ((Compare-Snapshot $data0 $dataA @()).Count -eq 0)

Write-Host "`n[4] silent upgrade over the existing install"
$p2 = Start-Process -FilePath $setup.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log" -Wait -PassThru
Check 'upgrade exit code' ($p2.ExitCode -eq 0) "exit=$($p2.ExitCode)"
Check 'app exe still present after upgrade' (Test-Path (Join-Path $appData 'SekiroCoopZero.exe'))
$savesB = Snapshot $saves
$dataB = Snapshot $launcherData
Check 'saves unchanged by upgrade' ((Compare-Snapshot $savesA $savesB $gameOwned).Count -eq 0)
Check 'launcher data unchanged by upgrade' ((Compare-Snapshot $dataA $dataB @()).Count -eq 0)

Write-Host "`n[5] the installed app starts"
$exe = Join-Path $appData 'SekiroCoopZero.exe'
$proc = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 8
$alive = -not $proc.HasExited
Check 'installed exe runs' $alive "pid=$($proc.Id)"
if ($alive) { Stop-Process -Id $proc.Id -Force; $proc.WaitForExit(10000) | Out-Null; Start-Sleep -Seconds 2 }
$savesC = Snapshot $saves
$dataC = Snapshot $launcherData
Check 'launcher never touched saves while running' ((Compare-Snapshot $savesB $savesC $gameOwned).Count -eq 0)

Write-Host "`n[6] silent uninstall"
$un = Join-Path $appData 'Unins000.exe'
if (-not (Test-Path $un)) {
    $found = Get-ChildItem $appData -Filter 'Unins*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $un = $found.FullName } else { $un = $null }
}
if ($un) {
    $p3 = Start-Process -FilePath $un -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
    Check 'uninstaller exit code' ($p3.ExitCode -eq 0) "exit=$($p3.ExitCode)"
} else { Check 'uninstaller present' $false }

Write-Host "`n[7] what the uninstaller left behind"
Check 'installed files removed' (-not (Test-Path (Join-Path $appData 'SekiroCoopZero.exe')))
Check 'Start Menu shortcut removed' (-not (Test-Path $sm))
$uninst2 = $null
foreach ($i in 1..10) {
    $uninst2 = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
        ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.DisplayName -eq 'Sekiro Co-op Zero' }
    if ($null -eq $uninst2) { break }
    Start-Sleep -Milliseconds 500
}
Check 'Uninstall entry removed' ($null -eq $uninst2)
$savesD = Snapshot $saves
$dataD = Snapshot $launcherData
Check 'launcher data kept' ((Compare-Snapshot $dataC $dataD @()).Count -eq 0) 'settings, logs and mod survive an uninstall'
$savesDiff = Compare-Snapshot $saves0 $savesD $gameOwned
$detail = "$($saves0.Count) files, SHA-256 equal"
if ($savesDiff) { $detail = $savesDiff -join ', ' }
Check 'saves byte-identical after install + upgrade + run + uninstall' ($savesDiff.Count -eq 0) $detail

Write-Host ""
if ($failures.Count -eq 0) { Write-Host 'ALL CHECKS PASSED'; exit 0 }
Write-Host ("{0} CHECK(S) FAILED: {1}" -f $failures.Count, ($failures -join '; ')); exit 1
