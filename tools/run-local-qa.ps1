[CmdletBinding()]
param([switch]$Run, [switch]$TranslatorSources, [ValidateSet('celetech','gravshipgarden','gardenflight','starring','starservices','remaining','flows','factory','variants','family','floors','harem','nursing','neighbors','translator','translator-empty','campaign','campaign-late','synthsisters','synthfull','synthfa')][string]$Suite = 'celetech', [ValidateRange(60,1800)][int]$TimeoutSeconds = 900)

$ErrorActionPreference = 'Stop'
if ($TranslatorSources -and $Suite -ne 'translator') { throw 'Source-mod integration is only allowed with the translator suite.' }
$qaWorkspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$qaMod = Join-Path $qaWorkspace 'LocalQARunner'
$qaBuildProject = Join-Path $qaMod 'Build\LocalQARunner.csproj'
$qaStandalone = $Suite -in @('synthsisters','synthfull','synthfa')
$qaManifestSuite = $Suite -in @('remaining','flows','factory','variants','family','floors','harem','nursing','neighbors','translator','translator-empty','campaign','campaign-late')
if ($qaStandalone) {
    $qaMod = Join-Path $qaMod 'Standalone'
    $qaBuildProject = Join-Path $qaMod 'Build\SynthStandalone.csproj'
}
$qaGame = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
$qaDefault = 'C:\Users\pc\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios'
$qaBase = Join-Path $qaWorkspace 'LocalQA'
$qaMain = Join-Path $qaBase 'Profiles\Main-1.7'
$qaTargetSpec = switch ($Suite) {
    'campaign' { @{ Source='MaidnoidAdventures'; Play='MaidnoidAdventures'; Dll='MaidnoidAdventures' } }
    'campaign-late' { @{ Source='MaidnoidAdventures'; Play='MaidnoidAdventures'; Dll='MaidnoidAdventures' } }
    'remaining' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'flows' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'factory' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'variants' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'family' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'floors' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'harem' { @{ Source='HaremBed'; Play='HaremBed'; Dll='HaremBed' } }
    'nursing' { @{ Source='MechBaby'; Play='MechBaby'; Dll='MechBaby' } }
    'neighbors' { @{ Source='MoreRaces'; Play='MoreRaces'; Dll='SpeciesDiversity' } }
    'translator' { @{ Source='HardcodedTranslator'; Play='HardcodedTranslator'; Dll='HardcodedTranslator' } }
    'translator-empty' { @{ Source='HardcodedTranslator'; Play='HardcodedTranslator'; Dll='HardcodedTranslator' } }
    'synthsisters' { @{ Source='SynthSisters'; Play='SynthSisters'; Dll='SynthSisters' } }
    'synthfull' { @{ Source='SynthSisters'; Play='SynthSisters'; Dll='SynthSisters' } }
    'synthfa' { @{ Source='SynthSisters'; Play='SynthSisters'; Dll='SynthSisters' } }
    'gravshipgarden' { @{ Source='GravshipGarden'; Play='GravshipGarden'; Dll='GravshipGarden' } }
    'gardenflight' { @{ Source='GravshipGarden'; Play='GravshipGarden'; Dll='GravshipGarden' } }
    'starring' { @{ Source='StarRingPersonal'; Play='StarRing'; Dll='SRM' } }
    'starservices' { @{ Source='StarRingPersonal'; Play='StarRing'; Dll='SRM' } }
    default { @{ Source='CeleTechShopPersonal'; Play='CeleTechShopPersonal'; Dll='CeleTechShopPersonal' } }
}
$qaTarget = Join-Path $qaGame ("Mods\" + $qaTargetSpec.Play + '\1.7\Assemblies\' + $qaTargetSpec.Dll + '.dll')
$qaSourceTarget = Join-Path $qaWorkspace ($qaTargetSpec.Source + '\1.7\Assemblies\' + $qaTargetSpec.Dll + '.dll')
$qaDestination = Join-Path $qaGame 'Mods\LocalQARunner'

function Assert-NoGame {
    if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) {
        throw 'RimWorld is running. Save and close it yourself; this runner never kills a pre-existing game.'
    }
}

# No generic root build/deploy discovery: the test project intentionally lives in Build/.
& dotnet build $qaBuildProject -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'QA runner build failed' }
& dotnet run --project (Join-Path $PSScriptRoot 'LocalQaBoundaryTests') -c Release
if ($LASTEXITCODE -ne 0) { throw 'QA safety boundary tests failed' }
foreach ($qaXmlFile in @((Join-Path $qaMod 'About\About.xml'), (Join-Path $qaMod 'LoadFolders.xml'))) {
    [xml][IO.File]::ReadAllText($qaXmlFile) | Out-Null
}
$qaTargetHash = (Get-FileHash -LiteralPath $qaTarget).Hash
if ($qaTargetHash -ne (Get-FileHash -LiteralPath $qaSourceTarget).Hash) { throw 'Production source/play target DLL mismatch; no game launched' }
$qaProductionHashes = [ordered]@{}
if ($qaManifestSuite) {
    # Explicit relative paths; never discover arbitrary DLLs or use workshop content as a deployment target.
    $qaRecords = [Collections.Generic.List[object]]::new()
    foreach ($qaName in @('MechBaby','MechLovers','MechanoidMilk','MechSkillGrowth','CozyCompanions','HaremBed','MapwidePsychicArtifacts','ProductionAdjuster','AtelierPersonal','GiverFarewellnReunion')) {
        $qaRecords.Add(@($qaName,$qaName,"1.7\Assemblies\$qaName.dll"))
    }
    $qaRecords.Add(@('MoreRaces','MoreRaces','1.7\Assemblies\SpeciesDiversity.dll'))
    if ($Suite -in @('campaign','campaign-late')) { $qaRecords.Add(@('MaidnoidAdventures','MaidnoidAdventures','1.7\Assemblies\MaidnoidAdventures.dll')) }
    $qaRecords.Add(@('GiverPersonal','Giver','1.7\Assemblies\GiverTheColonyHelper.dll'))
    $qaRecords.Add(@('GiverPersonal','Giver','1.7\Assemblies\GiverPortCompatibility.dll'))
    $qaRecords.Add(@('KemomimiHousePersonal','kemomimihouse','v1.7\Assemblies\KemomimiCore.dll'))
    $qaRecords.Add(@('GGLoadDiagnostics','GGLoadDiagnostics','1.6\Assemblies\GGLoadDiagnostics.dll'))
    $qaRecords.Add(@('GGLoadDiagnostics','GGLoadDiagnostics','1.7\Assemblies\GGLoadDiagnostics.FloorTrace.dll'))
    if ($Suite -in @('translator','translator-empty')) { $qaRecords.Add(@('HardcodedTranslator','HardcodedTranslator','1.7\Assemblies\HardcodedTranslator.dll')) }
    foreach ($qaRecord in $qaRecords) {
        $qaFromDll = Join-Path $qaWorkspace ($qaRecord[0] + '\' + $qaRecord[2])
        $qaPlayDll = Join-Path $qaGame ('Mods\' + $qaRecord[1] + '\' + $qaRecord[2])
        $qaHash = (Get-FileHash -LiteralPath $qaFromDll).Hash
        if ($qaHash -ne (Get-FileHash -LiteralPath $qaPlayDll).Hash) { throw "Source/play mismatch: $qaFromDll" }
        $qaProductionHashes[[IO.Path]::GetFileNameWithoutExtension($qaFromDll)] = $qaHash
    }
    if ($Suite -eq 'floors') {
        $qaFloorRoot = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\3813239016'
        $qaFloorAbout = [xml][IO.File]::ReadAllText((Join-Path $qaFloorRoot 'About\About.xml'))
        if ($qaFloorAbout.ModMetaData.packageId -ne 'moont.dd.logicalfloors') { throw 'Unexpected DD package identity' }
        $qaProductionHashes['dd.LogicalFloors'] = (Get-FileHash -LiteralPath (Join-Path $qaFloorRoot '1.7\Assemblies\dd.LogicalFloors.dll')).Hash
    }
}
if (-not $Run) { Write-Output 'Build/boundary/XML checks complete. No deployment, game, save or profile created. Use -Run only when ready.'; return }
Assert-NoGame

$qaNormalConfig = Join-Path $qaDefault 'Config\ModsConfig.xml'
$qaNormalHash = (Get-FileHash -LiteralPath $qaNormalConfig).Hash
if (Test-Path -LiteralPath (Join-Path $qaDestination 'About\About.xml')) {
    $qaExisting = [xml][IO.File]::ReadAllText((Join-Path $qaDestination 'About\About.xml'))
    if ($qaExisting.ModMetaData.packageId -ne 'gg.localqa.runner') { throw 'Refusing to overwrite unrelated mod destination' }
}
$qaRunId = [Guid]::NewGuid().ToString('N')
$qaRunPath = Join-Path $qaBase ('Runs\Auto-' + $qaRunId)
$qaProfile = Join-Path $qaBase ('Profiles\Auto-' + $qaRunId)
if ((Test-Path -LiteralPath $qaRunPath) -or (Test-Path -LiteralPath $qaProfile)) { throw 'New run paths unexpectedly exist' }
New-Item -ItemType Directory -Path $qaRunPath,(Join-Path $qaProfile 'Config') | Out-Null

# Preserve shared engine logs; savedatafolder does not isolate Waylith's early log root.
foreach ($qaLog in Get-ChildItem -LiteralPath (Join-Path $qaDefault 'Logs') -Filter '*.log' -File) {
    Copy-Item -LiteralPath $qaLog.FullName -Destination (Join-Path $qaRunPath ('Before-' + $qaLog.Name))
}
$qaConfig = [xml][IO.File]::ReadAllText((Join-Path $qaMain 'Config\ModsConfig.xml'))
if ($qaStandalone) {
    $qaMinimalActive = $qaConfig.SelectSingleNode('/ModsConfigData/activeMods')
    $qaMinimalActive.RemoveAll()
    $qaMinimalIds = @('brrainz.harmony','ludeon.rimworld')
    if ($Suite -ne 'synthsisters') { $qaMinimalIds += @('ludeon.rimworld.royalty','ludeon.rimworld.ideology') }
    $qaMinimalIds += 'ludeon.rimworld.biotech'
    if ($Suite -ne 'synthsisters') { $qaMinimalIds += @('ludeon.rimworld.anomaly','ludeon.rimworld.odyssey') }
    if ($Suite -eq 'synthfa') {
        $qaFaRoot = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\1635901197'
        $qaFaAbout = [xml][IO.File]::ReadAllText((Join-Path $qaFaRoot 'About\About.xml'))
        if ($qaFaAbout.ModMetaData.packageId -ne 'Nals.FacialAnimation') { throw 'Unexpected Facial Animation identity' }
        # Test the installed version as-is; do not imply a supported 1.7 release from its metadata.
        $qaMinimalIds += 'nals.facialanimation'
    }
    $qaMinimalIds += 'gg.synthsisters'
    foreach ($qaId in $qaMinimalIds) {
        $qaMinimalNode = $qaConfig.CreateElement('li'); $qaMinimalNode.InnerText = $qaId
        [void]$qaMinimalActive.AppendChild($qaMinimalNode)
    }
}
if (@($qaConfig.ModsConfigData.activeMods.li) -contains 'gg.localqa.runner') { throw 'Manual Main profile must not contain the automatic runner' }
if ($qaManifestSuite -and @($qaConfig.ModsConfigData.activeMods.li) -notcontains 'gg.loaddiagnostics') {
    $qaDiagnosticNode = $qaConfig.CreateElement('li'); $qaDiagnosticNode.InnerText = 'gg.loaddiagnostics'
    [void]$qaConfig.ModsConfigData.activeMods.AppendChild($qaDiagnosticNode)
}
if ($Suite -eq 'floors' -and @($qaConfig.ModsConfigData.activeMods.li) -notcontains 'moont.dd.logicalfloors') {
    $qaFloorNode = $qaConfig.CreateElement('li'); $qaFloorNode.InnerText = 'moont.dd.logicalfloors'
    $qaBeforeDiagnostics = $qaConfig.SelectSingleNode('/ModsConfigData/activeMods/li[text()="gg.loaddiagnostics"]')
    if ($null -ne $qaBeforeDiagnostics) { [void]$qaConfig.ModsConfigData.activeMods.InsertBefore($qaFloorNode, $qaBeforeDiagnostics) }
    else { [void]$qaConfig.ModsConfigData.activeMods.AppendChild($qaFloorNode) }
}
if ($Suite -in @('translator','translator-empty')) {
    if ($TranslatorSources) {
        foreach ($qaExternal in @(@('3805398647','eddie.milianchancellor'),@('3822732534','toushin.harbingerbeast'))) {
            $qaExternalAbout = [xml][IO.File]::ReadAllText((Join-Path ('C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\' + $qaExternal[0]) 'About\About.xml'))
            if ($qaExternalAbout.ModMetaData.packageId -ine $qaExternal[1]) { throw 'Unexpected translator source-mod identity' }
            $qaExternalNode = $qaConfig.CreateElement('li'); $qaExternalNode.InnerText = $qaExternal[1]
            [void]$qaConfig.SelectSingleNode('/ModsConfigData/activeMods').AppendChild($qaExternalNode)
        }
    }
    $qaTranslationNode = $qaConfig.CreateElement('li'); $qaTranslationNode.InnerText = 'gg.hardcodedtranslator'
    [void]$qaConfig.SelectSingleNode('/ModsConfigData/activeMods').AppendChild($qaTranslationNode)
}
$qaNode = $qaConfig.CreateElement('li'); $qaNode.InnerText = 'gg.localqa.runner'
[void]$qaConfig.ModsConfigData.activeMods.AppendChild($qaNode)
$qaConfig.Save((Join-Path $qaProfile 'Config\ModsConfig.xml'))
foreach ($qaSetting in @('Prefs.xml','Mod_MaidnoidAdventures_MaidnoidAdventuresMod.xml')) {
    $qaSettingSource = Join-Path $qaMain ('Config\' + $qaSetting)
    if (Test-Path -LiteralPath $qaSettingSource) { Copy-Item -LiteralPath $qaSettingSource -Destination (Join-Path $qaProfile ('Config\' + $qaSetting)) }
}
if ($Suite -eq 'translator-empty') {
    $qaPrefsPath = Join-Path $qaProfile 'Config\Prefs.xml'
    $qaPrefs = [xml][IO.File]::ReadAllText($qaPrefsPath)
    $qaPrefs.PrefsData.langFolderName = 'English'
    $qaPrefs.Save($qaPrefsPath)
}
if (Test-Path -LiteralPath (Join-Path $qaProfile 'Saves')) { throw 'Fresh profile unexpectedly contains saves' }
$qaRequest = [ordered]@{ RunId=$qaRunId; Profile=$qaProfile; Suite=$Suite; TargetSha256=$qaTargetHash; ExpiresUtc=[DateTime]::UtcNow.AddHours(1).ToString('o') }
if ($qaManifestSuite) { $qaRequest.ProductionHashes = $qaProductionHashes }
[IO.File]::WriteAllText((Join-Path $qaRunPath 'request.json'), ($qaRequest | ConvertTo-Json))

Assert-NoGame
foreach ($qaRelative in @('About\About.xml','LoadFolders.xml','1.7\Assemblies\GG.LocalQARunner.dll')) {
    $qaFrom = Join-Path $qaMod $qaRelative; $qaTo = Join-Path $qaDestination $qaRelative
    if (Test-Path -LiteralPath $qaTo) {
        $qaBackup = Join-Path $qaRunPath ('PreviousRunner\' + $qaRelative)
        New-Item -ItemType Directory -Force (Split-Path $qaBackup) | Out-Null
        Copy-Item -LiteralPath $qaTo -Destination $qaBackup
        if ((Get-FileHash -LiteralPath $qaTo).Hash -ne (Get-FileHash -LiteralPath $qaBackup).Hash) { throw 'Previous runner backup hash mismatch' }
    }
    New-Item -ItemType Directory -Force (Split-Path $qaTo) | Out-Null
    Copy-Item -LiteralPath $qaFrom -Destination $qaTo
    if ((Get-FileHash -LiteralPath $qaFrom).Hash -ne (Get-FileHash -LiteralPath $qaTo).Hash) { throw 'QA content deployment hash mismatch' }
}
# Only this child game receives the arming arguments. Never point at an existing user save.
$qaProcess = Start-Process -FilePath (Join-Path $qaGame 'RimWorld.exe') -WorkingDirectory $qaGame -WindowStyle Normal -PassThru -ArgumentList @(
    ('-savedatafolder="' + $qaProfile + '"'), ('-ggqa="' + $qaRunPath + '"'), '-quicktest'
)
Write-Output ('QA child started, PID=' + $qaProcess.Id + '; report=' + (Join-Path $qaRunPath 'report.json'))
$qaClock = [Diagnostics.Stopwatch]::StartNew()
while (-not $qaProcess.WaitForExit(1000)) {
    if ($qaClock.Elapsed.TotalSeconds -gt $TimeoutSeconds) {
        # Retain a hung game and all evidence instead of force-killing a potentially valuable process.
        throw ('QA exceeded timeout; child left running for inspection. No pass. Evidence: ' + $qaRunPath)
    }
}
foreach ($qaLog in Get-ChildItem -LiteralPath (Join-Path $qaDefault 'Logs') -Filter '*.log' -File) {
    Copy-Item -LiteralPath $qaLog.FullName -Destination (Join-Path $qaRunPath $qaLog.Name)
}
if ((Get-FileHash -LiteralPath $qaNormalConfig).Hash -ne $qaNormalHash) { throw 'Normal mod array changed during QA; investigate separately' }
$qaReportFile = Join-Path $qaRunPath 'report.json'
if (-not (Test-Path -LiteralPath $qaReportFile)) { throw ('Game ended without QA report. No pass: ' + $qaRunPath) }
$qaReport = Get-Content -LiteralPath $qaReportFile -Raw | ConvertFrom-Json
$qaReport | Select-Object runId,status,elapsedSeconds,saveName | Format-List
Write-Output ('Evidence retained: ' + $qaRunPath)
if ($qaReport.status -ne 'passed') { throw ('QA did not pass: ' + $qaReport.error) }
