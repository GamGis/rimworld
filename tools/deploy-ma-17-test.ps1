[CmdletBinding()]
param([switch]$Deploy)
$ErrorActionPreference = 'Stop'
$workspace = Split-Path $PSScriptRoot -Parent
$modRoot = Join-Path $workspace 'MaidnoidAdventures'
$gameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
$playRoot = Join-Path $gameRoot 'Mods\MaidnoidAdventures'
$overlay = Join-Path $modRoot '1.7'
$reportRoot = Join-Path $workspace 'archive\ma-1.7-test-20261015'
$project = Join-Path $PSScriptRoot 'Maidnoid17Test\LegacyCompatible.csproj'

function Assert-GameClosed {
    if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) {
        throw 'Close RimWorld before deployment. Nothing may be copied while it is running.'
    }
}
function Get-Snapshot([string]$Root) {
    @(Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object {
        [pscustomobject]@{ Path = $_.FullName.Substring($Root.Length).TrimStart('\'); Hash = (Get-FileHash -LiteralPath $_.FullName).Hash }
    })
}
function Copy-Content([string]$From, [string]$To) {
    foreach ($file in Get-ChildItem -LiteralPath $From -Recurse -File) {
        if ($file.Extension -ieq '.dds' -and (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($file.FullName, 'png')))) { continue }
        $rel = $file.FullName.Substring($From.Length).TrimStart('\')
        $target = Join-Path $To $rel
        New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
    }
}

if ($Deploy) { Assert-GameClosed }
New-Item -ItemType Directory -Force $reportRoot | Out-Null
& dotnet build $project -c Release -v minimal
if ($LASTEXITCODE -ne 0) { throw 'MA legacy-compatible build failed.' }
$builtDll = Join-Path $PSScriptRoot 'Maidnoid17Test\bin\Release\net48\MaidnoidAdventures.dll'
if (-not (Test-Path -LiteralPath $builtDll)) { throw 'Built DLL missing.' }

# Full version-specific snapshot: no pending content or new DLL reaches 1.6.
Copy-Content (Join-Path $modRoot '1.6') $overlay
foreach ($folder in @('Textures','Sounds')) {
    Copy-Content (Join-Path $modRoot $folder) (Join-Path $overlay $folder)
}
Copy-Item -LiteralPath $builtDll -Destination (Join-Path $overlay 'Assemblies\MaidnoidAdventures.dll') -Force
$xmlFiles = @(Get-ChildItem -LiteralPath $overlay -Recurse -Filter '*.xml' -File)
foreach ($file in $xmlFiles) { $null = [xml][IO.File]::ReadAllText($file.FullName) }
$null = [xml][IO.File]::ReadAllText((Join-Path $modRoot 'About\About.xml'))
$null = [xml][IO.File]::ReadAllText((Join-Path $modRoot 'LoadFolders.xml'))
$auditTool = Join-Path $workspace 'PersonalPorts\Tools\bin\Release\net10.0\PortTool.dll'
& dotnet $auditTool audit $gameRoot (Join-Path $reportRoot 'binary-audit.json') (Join-Path $overlay 'Assemblies\MaidnoidAdventures.dll')
if ($LASTEXITCODE -ne 0) { throw 'Binary audit failed.' }
$audit = Get-Content -LiteralPath (Join-Path $reportRoot 'binary-audit.json') -Raw | ConvertFrom-Json
foreach ($row in $audit) {
    if ($row.Missing.Count -gt 0 -or @($row.PatchTargets | Where-Object { -not $_.Found }).Count -gt 0) { throw 'Unresolved audited targets.' }
}
Write-Host "MA 1.7 snapshot ready; XML validated: $($xmlFiles.Count + 2)."
if (-not $Deploy) { return }

Assert-GameClosed
if (-not (Test-Path -LiteralPath (Join-Path $playRoot '1.6\Assemblies\MaidnoidAdventures.dll'))) { throw 'Existing MA play copy missing.' }
$before16 = Get-Snapshot (Join-Path $playRoot '1.6')
$source16Before = Get-Snapshot (Join-Path $modRoot '1.6')
$backup = Join-Path $reportRoot ('DeploymentBackup\' + (Get-Date -Format 'yyyyMMddTHHmmssfff'))
New-Item -ItemType Directory -Force $backup | Out-Null
# Recoverable copy of the whole previous MA play mod, not a savegame mutation.
Copy-Item -LiteralPath $playRoot -Destination (Join-Path $backup 'MaidnoidAdventures') -Recurse
Assert-GameClosed
$playOverlay = Join-Path $playRoot '1.7'
Copy-Content $overlay $playOverlay
Copy-Item -LiteralPath (Join-Path $modRoot 'About\About.xml') -Destination (Join-Path $playRoot 'About\About.xml') -Force
Copy-Item -LiteralPath (Join-Path $modRoot 'LoadFolders.xml') -Destination (Join-Path $playRoot 'LoadFolders.xml') -Force
$manifest = Get-Snapshot $overlay
foreach ($entry in $manifest) {
    $target = Join-Path $playOverlay $entry.Path
    if ((Get-FileHash -LiteralPath $target).Hash -ne $entry.Hash) { throw "Deployment mismatch: $($entry.Path)" }
}
foreach ($pair in @(@((Join-Path $playRoot '1.6'),$before16),@((Join-Path $modRoot '1.6'),$source16Before))) {
    $after = Get-Snapshot $pair[0]
    if (Compare-Object $pair[1] $after -Property Path,Hash) { throw '1.6 changed unexpectedly.' }
}
foreach ($rel in @('About\About.xml','LoadFolders.xml')) {
    if ((Get-FileHash -LiteralPath (Join-Path $modRoot $rel)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $playRoot $rel)).Hash) { throw "Metadata mismatch: $rel" }
}
[pscustomobject]@{
    Game = ([IO.File]::ReadAllText((Join-Path $gameRoot 'Version.txt'))).Trim()
    Backup = $backup
    DllHash = (Get-FileHash -LiteralPath (Join-Path $overlay 'Assemblies\MaidnoidAdventures.dll')).Hash
    XmlValidated = $xmlFiles.Count + 2
    Play16Unchanged = $true
    Source16Unchanged = $true
    Files = $manifest
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $reportRoot 'deployment-verification.json') -Encoding UTF8
Write-Host "MA 1.7 deployed. Previous 1.6 files unchanged. Backup: $backup"
