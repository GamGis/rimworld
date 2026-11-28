[CmdletBinding()]
param([switch]$Deploy)

$ErrorActionPreference = 'Stop'
$taskWorkspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskModsRoot = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods'
$taskArchive = Join-Path $taskWorkspace 'archive\diagnostics-extraction-20261023'
$staleRelative = 'MoreRaces\1.6\Patches\Compatibility_WhaleGirl_Intimacy.xml'
$movedXml = Join-Path $taskWorkspace 'GGLoadDiagnostics\Patches\Compatibility_WhaleGirl_Intimacy.xml'
$staleTarget = [IO.Path]::GetFullPath((Join-Path $taskModsRoot $staleRelative))
if (-not $staleTarget.StartsWith($taskModsRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid stale XML target' }
$files = @(
    'MoreRaces\1.6\Assemblies\SpeciesDiversity.dll',
    'MoreRaces\1.7\Assemblies\SpeciesDiversity.dll',
    'GGLoadDiagnostics\1.6\Assemblies\GGLoadDiagnostics.FloorTrace.dll',
    'GGLoadDiagnostics\1.7\Assemblies\GGLoadDiagnostics.FloorTrace.dll',
    'GGLoadDiagnostics\About\About.xml',
    'GGLoadDiagnostics\LoadFolders.xml',
    'GGLoadDiagnostics\Patches\Compatibility_WhaleGirl_Intimacy.xml'
)
foreach ($rel in $files) {
    $source = Join-Path $taskWorkspace $rel
    if (-not (Test-Path -LiteralPath $source)) { throw "Prepared bundle file missing: $rel" }
    if ($source.EndsWith('.xml')) { [xml](Get-Content -LiteralPath $source -Raw) | Out-Null }
}
if (Test-Path -LiteralPath $staleTarget) {
    if ((Get-FileHash -LiteralPath $staleTarget).Hash -ne (Get-FileHash -LiteralPath $movedXml).Hash) {
        throw 'Deployed RN XML differs from the relocated original; refusing to remove user edits.'
    }
}
if ((Get-FileHash (Join-Path $taskWorkspace $files[0])).Hash -ne (Get-FileHash (Join-Path $taskWorkspace $files[1])).Hash) { throw 'RN version copies differ' }
if ((Get-FileHash (Join-Path $taskWorkspace $files[2])).Hash -eq (Get-FileHash (Join-Path $taskWorkspace $files[3])).Hash) { throw 'Diagnostics must use distinct runtime builds' }
if (-not $Deploy) { Write-Output 'Prepared 7-file bundle and exact stale-XML target validated; no playable files changed.'; return }
if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) { throw 'Close RimWorld before deploying the coupled bundle.' }
foreach ($mod in @('MoreRaces','GGLoadDiagnostics')) {
    if (-not (Test-Path -LiteralPath (Join-Path $taskModsRoot $mod))) { throw "Existing playable mod missing: $mod" }
}
$backupRoot = Join-Path $taskArchive ('PlayBefore-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
foreach ($rel in ($files + $staleRelative)) {
    $target = Join-Path $taskModsRoot $rel
    if (Test-Path -LiteralPath $target) {
        $backup = Join-Path $backupRoot $rel
        New-Item -ItemType Directory -Force (Split-Path $backup) | Out-Null
        Copy-Item -LiteralPath $target -Destination $backup
        if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $backup).Hash) { throw "Backup mismatch: $rel" }
    }
}
foreach ($rel in $files) {
    if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) { throw "Game started mid-deploy; stop and rerun with it closed. Backups: $backupRoot" }
    $source = Join-Path $taskWorkspace $rel
    $target = Join-Path $taskModsRoot $rel
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target -Force
    if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash) { throw "Deployment hash mismatch: $rel" }
    Write-Output ("MATCH " + $rel + ' ' + (Get-FileHash -LiteralPath $target).Hash)
}
if (Test-Path -LiteralPath $staleTarget) {
    if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) { throw 'Game started before stale XML removal; close and rerun.' }
    # Only this exact, already-hash-verified, backed-up file. No recursive deletion.
    Remove-Item -LiteralPath $staleTarget
}
Write-Output "Deployed 7-file bundle; removed backed-up duplicate RN XML. Recoverable backup: $backupRoot"
