[CmdletBinding()]
param([ValidateSet('Main','Codex')][string]$Profile = 'Main', [switch]$Launch)

$ErrorActionPreference = 'Stop'
$qaWorkspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$qaBase = Join-Path $qaWorkspace 'LocalQA'
$qaProfile = [IO.Path]::GetFullPath((Join-Path $qaBase ("Profiles\" + $Profile + '-1.7')))
if (-not $qaProfile.StartsWith($qaBase + '\', [StringComparison]::OrdinalIgnoreCase) -or $qaProfile.Contains('=')) { throw 'Invalid QA profile path' }
$qaConfig = Join-Path $qaProfile 'Config\ModsConfig.xml'
$qaMeta = [xml](Get-Content -LiteralPath $qaConfig -Raw)
$qaIds = @($qaMeta.ModsConfigData.activeMods.li)
if ('gg.maidnoidadventures' -in $qaIds -and 'gg.maidnoidcodex' -in $qaIds) { throw 'MA and standalone Codex must not be enabled together' }
if ('ludeon.rimworld' -notin $qaIds) { throw 'QA profile is missing Core' }
if (@($qaIds | Sort-Object -Unique).Count -ne $qaIds.Count) { throw 'Duplicate active package IDs in QA profile' }
$qaExe = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\RimWorld.exe'
$qaGameDir = Split-Path $qaExe
if (-not (Test-Path -LiteralPath $qaExe)) { throw 'Expected installed1.7 game executable missing' }
Write-Output "QA profile: $Profile; active packages: $($qaIds.Count)"
Write-Output "Isolated settings/save root: $qaProfile"
Write-Output 'Default user ModsConfig and Saves are not modified. No automatic test run is started.'
if (-not $Launch) { return }
if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) { throw 'Close the running RimWorld before opening the separate QA profile' }

$qaNormalRoot = 'C:\Users\pc\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios'
# Current Waylith engine ignores savedatafolder for its early log root. Preserve
# normal log files before launching; never promise complete log isolation.
$qaRun = Join-Path $qaBase ('Runs\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $Profile)
New-Item -ItemType Directory -Force $qaRun | Out-Null
foreach ($qaLog in Get-ChildItem -LiteralPath (Join-Path $qaNormalRoot 'Logs') -File -Filter '*.log' -ErrorAction SilentlyContinue) {
    $qaBackup = Join-Path $qaRun ('Before-' + $qaLog.Name)
    Copy-Item -LiteralPath $qaLog.FullName -Destination $qaBackup
    if ((Get-FileHash -LiteralPath $qaLog.FullName).Hash -ne (Get-FileHash -LiteralPath $qaBackup).Hash) { throw 'Pre-launch log backup mismatch' }
}
# Copy display/language preferences once, not mod settings, saves or mod array.
# Preserve any preferences or added packages the user subsequently chooses here.
$qaPrefs = Join-Path $qaProfile 'Config\Prefs.xml'
$qaNormalPrefs = Join-Path $qaNormalRoot 'Config\Prefs.xml'
if (-not (Test-Path -LiteralPath $qaPrefs) -and (Test-Path -LiteralPath $qaNormalPrefs)) {
    Copy-Item -LiteralPath $qaNormalPrefs -Destination $qaPrefs
}
if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) { throw 'Game started during QA preparation; no second game launched' }
# Visible because this entry point explicitly opens an interactive QA game for
# the user to add mods. No UI automation, force-kill, save or scenario execution.
$qaProcess = Start-Process -FilePath $qaExe -ArgumentList ('-savedatafolder="' + $qaProfile + '"') -WorkingDirectory $qaGameDir -WindowStyle Normal -PassThru
Write-Output "QA game launched, PID=$($qaProcess.Id). Add mods in this game's Mods menu, then report ready. Log backups: $qaRun"
