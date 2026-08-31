param(
    [string]$WorkspaceRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

$sourcePath = Join-Path $WorkspaceRoot 'MAdocuments/MA_SIDE_STORY_SCRIPTS.md'
$outputPath = Join-Path $WorkspaceRoot 'MaidnoidAdventures/1.6/Languages/Korean/Keyed/MaidnoidCommandRelationshipSideStories.xml'
$lines = [System.IO.File]::ReadAllLines($sourcePath)

$stories = @(
    @{ Number = '2.8'; Prefix = 'MaidnoidAdventures_SideStory_SortieMagna_S' },
    @{ Number = '2.9'; Prefix = 'MaidnoidAdventures_SideStory_VivianMorgan_S' },
    @{ Number = '2.10'; Prefix = 'MaidnoidAdventures_SideStory_VivianSortie_S' },
    @{ Number = '2.11'; Prefix = 'MaidnoidAdventures_SideStory_TechReginaMagna_S' },
    @{ Number = '2.12'; Prefix = 'MaidnoidAdventures_SideStory_MarinaFleet_S' }
)

function Find-LineIndex {
    param(
        [int]$Start,
        [int]$End,
        [string]$Pattern
    )

    for ($index = $Start; $index -lt $End; $index++) {
        if ($lines[$index] -match $Pattern) {
            return $index
        }
    }

    throw "Pattern not found: $Pattern"
}

function Normalize-Block {
    param(
        [int]$Start,
        [int]$End
    )

    $paragraphs = [System.Collections.Generic.List[string]]::new()
    $words = [System.Collections.Generic.List[string]]::new()
    for ($index = $Start; $index -lt $End; $index++) {
        $line = $lines[$index].Trim()
        if ($line.Length -eq 0) {
            if ($words.Count -gt 0) {
                $paragraphs.Add(($words -join ' '))
                $words.Clear()
            }
            continue
        }

        $words.Add($line)
    }

    if ($words.Count -gt 0) {
        $paragraphs.Add(($words -join ' '))
    }

    return ($paragraphs -join '\n\n')
}

function Escape-Xml {
    param([string]$Value)
    return [System.Security.SecurityElement]::Escape($Value)
}

$output = [System.Collections.Generic.List[string]]::new()
$output.Add('<?xml version="1.0" encoding="utf-8"?>')
$output.Add('<LanguageData>')

foreach ($story in $stories) {
    $escapedNumber = [regex]::Escape($story.Number)
    $storyStart = Find-LineIndex 0 $lines.Length "^### $escapedNumber .+「(.+)」$"
    if ($lines[$storyStart] -notmatch '^### .+「(.+)」$') {
        throw "Story title not found at line $($storyStart + 1)."
    }
    $storyTitle = $Matches[1]
    $storyEnd = $lines.Length
    for ($index = $storyStart + 1; $index -lt $lines.Length; $index++) {
        if ($lines[$index] -match '^### \d+\.\d+ ') {
            $storyEnd = $index
            break
        }
        if ($lines[$index] -match '^## 3\. 개인 외전') {
            $storyEnd = $index
            break
        }
    }

    for ($scene = 1; $scene -le 3; $scene++) {
        $sceneStart = Find-LineIndex $storyStart $storyEnd "^#### $scene" + '장\. (.+)$'
        if ($lines[$sceneStart] -notmatch '^#### \d장\. (.+)$') {
            throw "Scene title not found at line $($sceneStart + 1)."
        }
        $sceneTitle = $Matches[1]
        $sceneEnd = $storyEnd
        if ($scene -lt 3) {
            $sceneEnd = Find-LineIndex ($sceneStart + 1) $storyEnd "^#### $($scene + 1)" + '장\.'
        }
        else {
            $sceneEnd = Find-LineIndex ($sceneStart + 1) $storyEnd '^#### 완료 결과$'
        }

        $introHeader = Find-LineIndex $sceneStart $sceneEnd '^##### 도입$'
        $choiceHeaders = @{}
        $replyHeaders = @{}
        for ($choice = 1; $choice -le 3; $choice++) {
            $choiceHeaders[$choice] = Find-LineIndex $sceneStart $sceneEnd "^##### 선택 $choice$"
            $replyHeaders[$choice] = Find-LineIndex $sceneStart $sceneEnd "^##### 답변 $choice$"
        }

        $prefix = "$($story.Prefix)$scene"
        $title = Escape-Xml "$storyTitle - $sceneTitle"
        $intro = Escape-Xml (Normalize-Block ($introHeader + 1) $choiceHeaders[1])
        $output.Add("  <$prefix`_Title>$title</$prefix`_Title>")
        $output.Add("  <$prefix`_Intro>$intro</$prefix`_Intro>")

        for ($choice = 1; $choice -le 3; $choice++) {
            $choiceText = Escape-Xml (Normalize-Block ($choiceHeaders[$choice] + 1) $replyHeaders[$choice])
            $replyEnd = if ($choice -lt 3) { $choiceHeaders[$choice + 1] } else { $sceneEnd }
            $replyText = Escape-Xml (Normalize-Block ($replyHeaders[$choice] + 1) $replyEnd)
            $output.Add("  <$prefix`_Choice$choice>$choiceText</$prefix`_Choice$choice>")
            $output.Add("  <$prefix`_Reply$choice>$replyText</$prefix`_Reply$choice>")
        }

        $output.Add('')
    }
}

$output.Add('</LanguageData>')
$text = ($output -join [Environment]::NewLine) + [Environment]::NewLine
[System.IO.File]::WriteAllText(
    $outputPath,
    $text,
    [System.Text.UTF8Encoding]::new($false))

Write-Output "Wrote $outputPath"
