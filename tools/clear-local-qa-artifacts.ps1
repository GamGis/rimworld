param([switch]$Apply)

# Default is inventory only. This script is restricted to generated Auto-GUID profiles.
$ErrorActionPreference = 'Stop'
$qaRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../LocalQA'))
$qaProfiles = Join-Path $qaRoot 'Profiles'
$qaRuns = Join-Path $qaRoot 'Runs'
$qaAudit = Join-Path $qaRoot ('Cleanup/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))

function Assert-NoQaGame {
    if (Get-Process -Name RimWorld,RimWorldWin64 -ErrorAction SilentlyContinue) {
        throw 'RimWorld is running; no cleanup performed.'
    }
}

function Assert-QaTarget([string]$Target, [string]$Profile) {
    $qaResolvedProfile = (Resolve-Path -LiteralPath $Profile).ProviderPath
    $qaResolvedTarget = (Resolve-Path -LiteralPath $Target).ProviderPath
    $qaExpectedParent = [IO.Path]::GetFullPath($qaProfiles)
    if ([IO.Path]::GetDirectoryName($qaResolvedProfile) -ine $qaExpectedParent -or
        [IO.Path]::GetFileName($qaResolvedProfile) -notmatch '^Auto-[0-9a-f]{32}$') {
        throw "Invalid generated profile boundary: $qaResolvedProfile"
    }
    if ($qaResolvedTarget -ine $qaResolvedProfile -and
        $qaResolvedTarget -ine (Join-Path $qaResolvedProfile 'TextureCache')) {
        throw "Invalid cleanup target: $qaResolvedTarget"
    }
    foreach ($qaAncestor in @($qaRoot,$qaProfiles,$qaResolvedProfile,$qaResolvedTarget)) {
        if ((Get-Item -LiteralPath $qaAncestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point refused: $qaAncestor"
        }
    }
    if (Get-ChildItem -LiteralPath $qaResolvedTarget -Recurse -Force -Attributes ReparsePoint) {
        throw "Linked descendant refused: $qaResolvedTarget"
    }
}

Assert-NoQaGame
$qaPlan = @(foreach ($qaProfile in Get-ChildItem -LiteralPath $qaProfiles -Directory) {
    if ($qaProfile.Name -notmatch '^Auto-([0-9a-f]{32})$') { continue }
    $qaRunId = $Matches[1]
    $qaRunPath = Join-Path $qaRuns $qaProfile.Name
    $qaReportFile = Join-Path $qaRunPath 'report.json'
    $qaReport = if (Test-Path -LiteralPath $qaReportFile) {
        Get-Content -LiteralPath $qaReportFile -Raw | ConvertFrom-Json
    } else { $null }
    $qaPassed = $qaReport -and $qaReport.status -ceq 'passed' -and
        $qaReport.runId -ceq $qaRunId -and
        [IO.Path]::GetFullPath($qaReport.profile) -ieq $qaProfile.FullName -and
        @($qaReport.checks).Count -gt 0 -and
        @($qaReport.checks | Where-Object { $_.Passed -ne $true }).Count -eq 0 -and
        -not $qaReport.error
    $qaTarget = if ($qaPassed) { $qaProfile.FullName } else { Join-Path $qaProfile.FullName 'TextureCache' }
    if (!(Test-Path -LiteralPath $qaTarget)) { continue }
    Assert-QaTarget $qaTarget $qaProfile.FullName
    $qaFiles = @(Get-ChildItem -LiteralPath $qaTarget -Recurse -File -Force)
    [pscustomobject]@{
        Profile = $qaProfile.FullName
        Target = $qaTarget
        Kind = if ($qaPassed) { 'passed-profile' } else { 'regeneratable-texture-cache-only' }
        Status = $qaReport.status
        Suite = $qaReport.suite
        Bytes = [long]($qaFiles | Measure-Object Length -Sum).Sum
        Files = $qaFiles.Count
        ReportSha256 = if ($qaReport) { (Get-FileHash -LiteralPath $qaReportFile).Hash } else { $null }
    }
})
$qaSummary = [pscustomobject]@{
    Apply = [bool]$Apply
    PassedProfiles = @($qaPlan | Where-Object Kind -eq 'passed-profile').Count
    OtherCaches = @($qaPlan | Where-Object Kind -ne 'passed-profile').Count
    PlannedGiB = [math]::Round(($qaPlan | Measure-Object Bytes -Sum).Sum / 1GB, 3)
    AuditPath = if ($Apply) { $qaAudit } else { $null }
}
$qaSummary | ConvertTo-Json
if (!$Apply) { return }

New-Item -ItemType Directory -Path $qaAudit | Out-Null
$qaPlan | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $qaAudit 'plan.json') -Encoding utf8
$qaDeleted = [Collections.Generic.List[object]]::new()
foreach ($qaItem in $qaPlan) {
    Assert-NoQaGame
    Assert-QaTarget $qaItem.Target $qaItem.Profile
    if ($qaItem.Kind -eq 'passed-profile') {
        $qaName = [IO.Path]::GetFileName($qaItem.Profile)
        $qaReportPath = Join-Path $qaRuns ($qaName + '/report.json')
        if ((Get-FileHash -LiteralPath $qaReportPath).Hash -cne $qaItem.ReportSha256) {
            throw "Report changed since planning: $qaName"
        }
        # Keep the array/settings needed to reproduce passed runs; reports and logs stay in Runs.
        $qaConfig = Join-Path $qaItem.Profile 'Config'
        if (Test-Path -LiteralPath $qaConfig) {
            $qaSavedConfig = Join-Path $qaAudit ($qaName + '/Config')
            New-Item -ItemType Directory -Path $qaSavedConfig -Force | Out-Null
            Get-ChildItem -LiteralPath $qaConfig -Recurse -File | ForEach-Object {
                $qaRelative = [IO.Path]::GetRelativePath($qaConfig,$_.FullName)
                $qaCopy = Join-Path $qaSavedConfig $qaRelative
                New-Item -ItemType Directory -Path (Split-Path $qaCopy) -Force | Out-Null
                Copy-Item -LiteralPath $_.FullName -Destination $qaCopy
                if ((Get-FileHash -LiteralPath $_.FullName).Hash -cne (Get-FileHash -LiteralPath $qaCopy).Hash) {
                    throw "Settings backup mismatch: $qaCopy"
                }
            }
        }
    }
    # Native PowerShell only, after absolute path and no-link validation above.
    Remove-Item -LiteralPath $qaItem.Target -Recurse -Force
    if (Test-Path -LiteralPath $qaItem.Target) { throw "Cleanup incomplete: $($qaItem.Target)" }
    $qaDeleted.Add($qaItem)
    $qaDeleted.ToArray() | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $qaAudit 'deleted.json') -Encoding utf8
}
$qaSummary | Add-Member -NotePropertyName DeletedBytes -NotePropertyValue ([long]($qaDeleted | Measure-Object Bytes -Sum).Sum)
$qaSummary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $qaAudit 'summary.json') -Encoding utf8
