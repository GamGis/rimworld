[CmdletBinding()]
param([string[]]$PackageId = @(), [string]$NamePattern = '', [switch]$PreferLocal,
    [string[]]$WorkshopPackageId = @())

# Read installed metadata once. Never modify Workshop or playable mod content.
$ErrorActionPreference = 'Stop'
$qaRoots = @(
    'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Data',
    'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods',
    'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100'
)
$qaIndex = @{}
foreach ($qaRoot in $qaRoots) {
    foreach ($qaDir in [IO.Directory]::EnumerateDirectories($qaRoot)) {
        $qaAbout = [IO.Path]::Combine($qaDir, 'About', 'About.xml')
        if (-not [IO.File]::Exists($qaAbout)) { continue }
        try { $qaDoc = [xml][IO.File]::ReadAllText($qaAbout) } catch { continue }
        $qaMod = $qaDoc.ModMetaData
        $qaId = ([string]$qaMod.packageId).ToLowerInvariant()
        if (-not $qaId) { continue }
        $qaDeps = @($qaMod.modDependencies.li | ForEach-Object { [string]$_.packageId })
        $qaVersionDeps = $qaMod.SelectSingleNode('modDependenciesByVersion/v1.7')
        if ($qaVersionDeps) { $qaDeps += @($qaVersionDeps.li | ForEach-Object { [string]$_.packageId }) }
        $qaRow = [pscustomobject]@{
            id = $qaId; configId = $qaId; name = [string]$qaMod.name; path = $qaDir
            versions = @($qaMod.supportedVersions.li | ForEach-Object { [string]$_ })
            requires = @($qaDeps | Where-Object { $_ } | ForEach-Object { $_.ToLowerInvariant() } | Sort-Object -Unique)
            after = @($qaMod.loadAfter.li | ForEach-Object { ([string]$_).ToLowerInvariant() } | Where-Object { $_ })
            before = @($qaMod.loadBefore.li | ForEach-Object { ([string]$_).ToLowerInvariant() } | Where-Object { $_ })
            incompatible = @($qaMod.incompatibleWith.li | ForEach-Object { ([string]$_).ToLowerInvariant() } | Where-Object { $_ })
        }
        if (-not $qaIndex.ContainsKey($qaId)) { $qaIndex[$qaId] = @() }
        $qaIndex[$qaId] += $qaRow
    }
}
$qaQueue = [Collections.Generic.Queue[string]]::new()
foreach ($qaSeed in $PackageId) { $qaQueue.Enqueue(($qaSeed -replace '_steam$', '').ToLowerInvariant()) }
if ($NamePattern) {
    foreach ($qaEntry in $qaIndex.Values) {
        if (($qaEntry[0].name + ' ' + $qaEntry[0].id) -match $NamePattern) { $qaQueue.Enqueue($qaEntry[0].id) }
    }
}
$qaSelected = @{}
$qaMissing = [Collections.Generic.HashSet[string]]::new()
$qaDuplicates = @()
$qaResolved = @()
while ($qaQueue.Count) {
    $qaKey = $qaQueue.Dequeue()
    if ($qaSelected.ContainsKey($qaKey)) { continue }
    if (-not $qaIndex.ContainsKey($qaKey)) { [void]$qaMissing.Add($qaKey); continue }
    $qaOptions = @($qaIndex[$qaKey])
    if ($qaOptions.Count -gt 1 -and $qaKey -in $WorkshopPackageId) {
        $qaSteam = @($qaOptions | Where-Object { $_.path.StartsWith($qaRoots[2] + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($qaSteam.Count -eq 1) {
            $qaResolved += [pscustomobject]@{ id = $qaKey; chosen = $qaSteam[0].path; alternatives = @($qaOptions.path) }
            $qaOptions = $qaSteam
            # Verified ModMetaData.PackageId uses this suffix for duplicate Workshop copies.
            $qaOptions[0].configId = $qaKey + '_steam'
        }
    } elseif ($qaOptions.Count -gt 1 -and $PreferLocal) {
        $qaLocal = @($qaOptions | Where-Object { $_.path.StartsWith($qaRoots[1] + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($qaLocal.Count -eq 1) {
            $qaResolved += [pscustomobject]@{ id = $qaKey; chosen = $qaLocal[0].path; alternatives = @($qaOptions.path) }
            $qaOptions = $qaLocal
        }
    }
    if ($qaOptions.Count -ne 1) { $qaDuplicates += [pscustomobject]@{ id = $qaKey; paths = @($qaOptions.path) }; continue }
    $qaSelected[$qaKey] = $qaOptions[0]
    foreach ($qaDep in $qaOptions[0].requires) { $qaQueue.Enqueue($qaDep) }
}
[pscustomobject]@{
    missing = @($qaMissing | Sort-Object)
    duplicates = @($qaDuplicates)
    resolvedSources = @($qaResolved)
    selected = @($qaSelected.Values | Sort-Object id)
} | ConvertTo-Json -Depth 6 -Compress
