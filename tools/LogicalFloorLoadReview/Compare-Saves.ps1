param([Parameter(Mandatory=$true)][string]$Before, [Parameter(Mandatory=$true)][string]$After)
$ErrorActionPreference = 'Stop'
function Read-Save([string]$Path) {
    $doc = New-Object System.Xml.XmlDocument
    $doc.Load((Resolve-Path -LiteralPath $Path).Path)
    return ,$doc
}
function Value($Node, [string]$Name) {
    $child = $Node.SelectSingleNode($Name)
    if ($null -eq $child) { return '' }
    return $child.InnerText
}
function Describe($Node) {
    $parent = $Node.ParentNode
    $placement = if ($Node.Name -eq 'thing') {'spawned'} else {$parent.Name}
    if ($parent.Name -eq 'innerList' -and $parent.ParentNode.Name -eq 'innerContainer') {
        $outer = $parent.ParentNode.ParentNode
        $placement = 'inside ' + (Value $outer 'def') + '/' + (Value $outer 'id') + ' at ' + (Value $outer 'pos') + ' floor=' + (Value $outer 'ddlfFloor')
    }
    [ordered]@{ Id=(Value $Node 'id'); Def=(Value $Node 'def'); Class=$Node.GetAttribute('Class'); Floor=(Value $Node 'ddlfFloor'); Pos=(Value $Node 'pos'); Health=(Value $Node 'health'); Placement=$placement }
}
$old = Read-Save $Before
$new = Read-Save $After
$newById = @{}
foreach ($node in $new.SelectNodes('//*[id and def]')) { $newById[(Value $node 'id')] = $node }
$changes = @()
foreach ($node in $old.SelectNodes('//things/thing[ddlfFloor="1" or ddlfFloor="2"]')) {
    $id = Value $node 'id'
    $current = $newById[$id]
    if ($null -eq $current -or $current.Name -ne 'thing' -or (Value $current 'ddlfFloor') -ne (Value $node 'ddlfFloor') -or (Value $current 'pos') -ne (Value $node 'pos')) {
        $changes += [ordered]@{ Before=(Describe $node); After=$(if ($current) {Describe $current} else {$null}) }
    }
}
$layers = @()
foreach ($doc in @($old, $new)) {
    foreach ($component in $doc.SelectNodes('//*[@Class="LogicalFloors.FloorComponent"]')) {
        foreach ($layer in @($component) + @($component.SelectNodes('./*[starts-with(name(),"ddlfLayer")]'))) {
            $cells = @($layer.SelectNodes('./ddlfUpperCells/li | ./cells/li') | ForEach-Object {$_.InnerText})
            $layers += [ordered]@{ Save=$(if($doc -eq $old){'before'}else{'after'}); Name=$layer.Name; CellCount=$cells.Count; Cells=$cells; CollapseNodes=@($layer.SelectNodes('./*[contains(name(),"ollapse")]') | ForEach-Object {$_.OuterXml}) }
        }
    }
}
[ordered]@{ Before=$Before; After=$After; Changes=$changes; Layers=$layers } | ConvertTo-Json -Depth 12
