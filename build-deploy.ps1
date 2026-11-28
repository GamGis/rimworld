<#
.SYNOPSIS
  모드를 Release로 빌드하고 워크스페이스와 게임 Mods 폴더에 배포한다.

.DESCRIPTION
  AGENTS.md의 배포 규칙을 스크립트로 고정한 것:
    1. Release 구성으로 빌드 (구성이 섞여 Debug DLL이 배포되던 문제 방지)
    2. 산출된 DLL을 워크스페이스 <모드>/1.6/Assemblies/ 및 명시된 1.7 공유 오버레이에 반영
    3. RimWorld가 실행 중이면 배포를 중단 (파일 잠김/무결성 보호)
    4. 게임 Mods/<모드>의 해당 버전 Assemblies 폴더로 복사
    5. SHA256 해시로 3곳이 동일한지 검증

  csproj의 OutputPath가 모드마다 달라도(Assemblies\, ..\1.6\Assemblies\, bin 등)
  빌드 후 가장 최근에 생성된 해당 이름의 DLL을 찾아 처리한다.

.PARAMETER Mod
  대상 모드 폴더명. 생략하면 C# 프로젝트가 있는 모든 모드.

.PARAMETER NoDeploy
  게임 Mods 폴더 복사를 건너뛰고 빌드와 워크스페이스 반영만 수행한다.

.PARAMETER ContentOnly
  코드 변경 없이 검증한 기존 1.6 DLL과 1.7 공유 오버레이,
  About/LoadFolders만 배포한다. 다른 개발 중 콘텐츠는 동기화하지 않는다.
  대상 Mod를 명시해야 하며 새 컴파일 산출물을 고르지 않는다.

.EXAMPLE
  .\build-deploy.ps1 GravshipGarden
  .\build-deploy.ps1 GravshipGarden, MechanoidMilk, ProductionAdjuster
  .\build-deploy.ps1                 # 전체
  .\build-deploy.ps1 -NoDeploy       # 게임이 켜져 있을 때
#>
[CmdletBinding()]
param(
    [string[]]$Mod,
    [switch]$NoDeploy,
    [switch]$ContentOnly
)

$ErrorActionPreference = 'Stop'
$workspace = $PSScriptRoot
$modsRoot = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods'

function Test-RimWorldRunning {
    return $null -ne (Get-Process -Name 'RimWorldWin64', 'RimWorld' -ErrorAction SilentlyContinue)
}

if ($ContentOnly -and (-not $Mod -or $Mod.Count -eq 0)) {
    throw '-ContentOnly requires explicit mod names.'
}

# 대상 결정: 지정이 없으면 Source/*.csproj 를 가진 모드 전부
if (-not $Mod -or $Mod.Count -eq 0) {
    $Mod = Get-ChildItem $workspace -Directory |
        Where-Object { Test-Path (Join-Path $_.FullName 'Source') } |
        Where-Object { Get-ChildItem (Join-Path $_.FullName 'Source') -Filter *.csproj -File -ErrorAction SilentlyContinue } |
        Select-Object -ExpandProperty Name
}

$deployBlocked = (-not $NoDeploy) -and (Test-RimWorldRunning)
if ($deployBlocked) {
    Write-Warning 'RimWorld가 실행 중입니다. 빌드와 워크스페이스 반영만 하고 게임 폴더 배포는 건너뜁니다.'
}

$results = @()

foreach ($name in $Mod) {
    $modDir = Join-Path $workspace $name
    $srcDir = Join-Path $modDir 'Source'
    $proj = Get-ChildItem $srcDir -Filter *.csproj -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $proj) {
        $results += [pscustomobject]@{ Mod = $name; Status = 'SKIP (csproj 없음)'; Hash = '' }
        continue
    }

    # AssemblyName 이 없으면 csproj 파일명을 어셈블리 이름으로 사용한다 (MSBuild 기본 동작)
    $projXml = [xml](Get-Content $proj.FullName -Raw)
    # Opt-in runtime-specific output. Never copy a net10/1.7 binary into 1.6.
    $separate17 = @($projXml.Project.PropertyGroup.Separate17Binary | Where-Object { $_ -eq 'true' }).Count -gt 0
    $output17 = Join-Path $srcDir 'Assemblies17'
    $asmName = ($projXml.Project.PropertyGroup.AssemblyName | Where-Object { $_ }) | Select-Object -First 1
    if (-not $asmName) { $asmName = [IO.Path]::GetFileNameWithoutExtension($proj.Name) }

    $wsAsmDir = Join-Path $modDir '1.6\Assemblies'
    $wsAsm17Dir = Join-Path $modDir '1.7\Assemblies'
    if ($ContentOnly) {
        $dllPath = Join-Path $wsAsmDir "$asmName.dll"
        if (-not (Test-Path -LiteralPath $dllPath)) {
            throw "$name : verified content DLL is missing ($dllPath)"
        }
        $dll = Get-Item -LiteralPath $dllPath
        Write-Host "[$name] Reusing verified 1.6 content DLL." -ForegroundColor Cyan
    }
    else {
    Write-Host "[$name] Release 빌드 중..." -ForegroundColor Cyan
    $buildStart = Get-Date
    $log = & dotnet build $proj.FullName -c Release -v q 2>&1
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 8 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        $results += [pscustomobject]@{ Mod = $name; Status = 'BUILD FAILED'; Hash = '' }
        continue
    }

    # 산출 DLL 찾기 (출력 경로가 모드마다 달라 탐색으로 해결).
    # 배포본이 아닌 빌드 산출물만 후보로 두기 위해 콘텐츠용 1.6/1.7 Assemblies는 제외한다.
    $candidates = Get-ChildItem $srcDir, $modDir -Recurse -Filter "$asmName.dll" -File -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -ne $wsAsmDir -and $_.DirectoryName -ne $wsAsm17Dir -and
            (-not $separate17 -or $_.DirectoryName -ne $output17) }

    # 이번 빌드로 갱신된 것을 우선하되, 증분 빌드로 컴파일이 생략된 경우
    # (변경 없음) 기존 산출물이 곧 최신이므로 가장 최근 것을 쓴다.
    $dll = $candidates | Where-Object { $_.LastWriteTime -ge $buildStart.AddSeconds(-5) } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $dll) {
        $dll = $candidates | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    }
    if (-not $dll) {
        $results += [pscustomobject]@{ Mod = $name; Status = "DLL 못 찾음 ($asmName.dll)"; Hash = '' }
        continue
    }
    }

    # 워크스페이스 1.6/Assemblies 반영 (게임이 읽는 위치이자 git이 추적하는 원본)
    $wsAsm = Join-Path $modDir '1.6\Assemblies'
    if (-not (Test-Path $wsAsm)) { New-Item -ItemType Directory -Force $wsAsm | Out-Null }
    $wsDll = Join-Path $wsAsm "$asmName.dll"
    if ($dll.FullName -ne $wsDll) { Copy-Item $dll.FullName $wsDll -Force }

    $status = if ($ContentOnly) { 'CONTENT ONLY' } else { 'BUILT' }
    $hash = (Get-FileHash $wsDll).Hash

    # 기존 모드는 공유 DLL 오버레이를 유지한다. Separate17Binary를 명시한
    # 모드만 해당 엔진용으로 별도 빌드한다. 임시 시험 DLL은 대상이 아니다.
    $has17Overlay = $false
    $hash17 = $hash
    $loadFoldersPath = Join-Path $modDir 'LoadFolders.xml'
    if ((Test-Path (Join-Path $modDir '1.7')) -and (Test-Path $loadFoldersPath)) {
        $loadFoldersXml = [xml](Get-Content $loadFoldersPath -Raw)
        $shared17Folders = @($loadFoldersXml.loadFolders.'v1.7'.li)
        # Full-content versions (MA loads only 1.7) need DLL deployment too.
        # Separate17Binary still controls whether that DLL must be built separately.
        $has17Overlay = '1.7' -in $shared17Folders
    }
    if ($has17Overlay) {
        if (-not (Test-Path $wsAsm17Dir)) { New-Item -ItemType Directory -Force $wsAsm17Dir | Out-Null }
        $wsDll17 = Join-Path $wsAsm17Dir "$asmName.dll"
        if ($separate17) {
            if (-not $ContentOnly) {
                $log17 = & dotnet build $proj.FullName -c Release -p:RimWorldVersion=1.7 -v q 2>&1
                if ($LASTEXITCODE -ne 0) { throw "$name : separate 1.7 build failed: $($log17 -join [Environment]::NewLine)" }
                $built17 = Join-Path $output17 "$asmName.dll"
                if (-not (Test-Path -LiteralPath $built17)) { throw "$name : separate 1.7 output missing" }
                Copy-Item -LiteralPath $built17 -Destination $wsDll17 -Force
                if ((Get-FileHash -LiteralPath $built17).Hash -ne (Get-FileHash -LiteralPath $wsDll17).Hash) {
                    throw "$name : separate 1.7 workspace hash mismatch"
                }
            }
            if (-not (Test-Path -LiteralPath $wsDll17)) { throw "$name : verified separate 1.7 content missing" }
            $hash17 = (Get-FileHash -LiteralPath $wsDll17).Hash
        }
        else {
            Copy-Item $wsDll $wsDll17 -Force
            if ((Get-FileHash $wsDll17).Hash -ne $hash) { throw "$name : 1.7 DLL 해시 불일치" }
        }
    }

    # 긴 빌드 동안 게임이 켜졌을 수 있으므로 복사 직전에 다시 확인한다.
    if (-not $NoDeploy -and (Test-RimWorldRunning)) { $deployBlocked = $true }

    if (-not $NoDeploy -and -not $deployBlocked) {
        $depAsm = Join-Path $modsRoot "$name\1.6\Assemblies"
        if (Test-Path $depAsm) {
            $depDll = Join-Path $depAsm "$asmName.dll"
            Copy-Item $wsDll $depDll -Force
            $status = if ((Get-FileHash $depDll).Hash -eq $hash) { 'DEPLOYED (해시 일치)' } else { 'DEPLOY 해시 불일치!' }
            if ($has17Overlay) {
                $depAsm17 = Join-Path $modsRoot "$name\1.7\Assemblies"
                if (-not (Test-Path $depAsm17)) { New-Item -ItemType Directory -Force $depAsm17 | Out-Null }
                $depDll17 = Join-Path $depAsm17 "$asmName.dll"
                Copy-Item $wsDll17 $depDll17 -Force
                if ((Get-FileHash $depDll17).Hash -ne $hash17) { throw "$name : 배포 1.7 DLL 해시 불일치" }
            }
        }
        else {
            $status = 'BUILT (배포 폴더 없음)'
        }
    }

    # 콘텐츠(Defs/Languages/Patches/Textures/About 등) 동기화.
    # DLL만 배포하던 탓에 XML 수정이 게임에 반영되지 않는 사고가 반복돼 추가했다.
    # 워크스페이스가 원본이지만 게임 폴더를 직접 편집하는 경우가 있으므로,
    # 배포본이 더 최신인 파일은 덮어쓰지 않고 CONFLICT 로 보고만 한다.
    if (-not $NoDeploy -and -not $deployBlocked) {
        $depRoot = Join-Path $modsRoot $name
        if (Test-Path $depRoot) {
            $copied = 0
            $conflicts = @()
            $skipDirs = @('\Source\', '\obj\', '\bin\', '\.git\', '\1.6\Assemblies\', '\1.7\Assemblies\')

            foreach ($file in Get-ChildItem $modDir -Recurse -File -ErrorAction SilentlyContinue) {
                $rel = $file.FullName.Substring($modDir.Length).TrimStart('\')
                if ($ContentOnly -and $rel -notmatch '^(About\\|LoadFolders\.xml$)') { continue }
                $relDir = '\' + $rel
                if ($skipDirs | Where-Object { $relDir -like "*$_*" }) { continue }
                # 작업 메모와 배포용 문서는 배포 대상이 아니다.
                # 확장자만으로 거르면 .md 를 .txt 로 바꾼 순간 새어 나간다(실제로 겪음).
                # 파일 이름으로도 함께 막는다.
                $leafName = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
                if ($rel -like '*.md') { continue }
                if ($leafName -in @('PATCHNOTE', 'WORKSHOP_DESCRIPTION', 'CHANGES', 'README', 'AGENTS', 'CLAUDE')) { continue }
                # PNG와 중복된 DDS를 다시 배포해 예전 그림이 우선 로드되지 않도록 한다.
                # DDS만 있는 자원은 정상적인 원본이므로 계속 배포한다.
                if ($file.Extension -ieq '.dds' -and
                    (Test-Path ([IO.Path]::ChangeExtension($file.FullName, 'png')))) { continue }

                $target = Join-Path $depRoot $rel
                if (Test-Path $target) {
                    $t = Get-Item $target
                    # 내용이 같으면 할 일 없음. Copy-Item 이 수정 시각을 보존하지 않아
                    # 시각 비교만으로는 방금 배포한 파일도 '더 최신'으로 잡히므로 해시로 판정한다.
                    if ($t.Length -eq $file.Length -and
                        (Get-FileHash $target).Hash -eq (Get-FileHash $file.FullName).Hash) {
                        if ($t.LastWriteTime -ne $file.LastWriteTime) { $t.LastWriteTime = $file.LastWriteTime }
                        continue
                    }
                    # 내용이 다르고 배포본이 더 최신 = 게임 폴더에서 직접 수정했을 가능성
                    if ($t.LastWriteTime -gt $file.LastWriteTime) { $conflicts += $rel; continue }
                }
                else {
                    $targetDir = Split-Path $target -Parent
                    if (-not (Test-Path $targetDir)) { New-Item -ItemType Directory -Force $targetDir | Out-Null }
                }
                Copy-Item $file.FullName $target -Force
                # 다음 실행에서 방향 판정이 의미를 갖도록 수정 시각을 원본과 맞춘다
                (Get-Item $target).LastWriteTime = $file.LastWriteTime
                $copied++
            }

            if ($copied -gt 0) { Write-Host "  콘텐츠 $copied 개 반영" -ForegroundColor DarkGray }
            foreach ($c in $conflicts) {
                Write-Warning "$name : 배포본이 더 최신이라 건너뜀 (게임 폴더에서 직접 수정?) -> $c"
            }
        }
    }

    $results += [pscustomobject]@{ Mod = $name; Status = $status; Hash = $hash.Substring(0, 16) }
}

Write-Host ''
# Format-Table 은 파이프로 잘릴 때(Select-Object 등) 예외를 내므로 직접 출력한다.
foreach ($r in $results) {
    Write-Host ("{0,-24} {1,-24} {2}" -f $r.Mod, $r.Status, $r.Hash)
}
