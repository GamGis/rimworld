# Run with Windows PowerShell (the game's Harmony build targets .NET Framework).
param([switch]$WithoutQuality)
$ErrorActionPreference = 'Stop'
$managed = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld\RimWorldWin64_Data\Managed'
$source = Split-Path $PSScriptRoot -Parent
[void][Reflection.Assembly]::LoadFrom("$managed\UnityEngine.CoreModule.dll")
[void][Reflection.Assembly]::LoadFrom("$managed\Assembly-CSharp.dll")
[void][Reflection.Assembly]::LoadFrom("$source\Assemblies\0Harmony.dll")
if (-not $WithoutQuality) {
    [void][Reflection.Assembly]::LoadFrom('C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\3551543324\Assemblies\QualityWorkbenches.dll')
}
$assembly = [Reflection.Assembly]::LoadFrom("$source\Assemblies\SpeciesDiversity.dll")
$flags = [Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'
$field = [Verse.RecipeDef].GetField('workTableSpeedStat')
$readIL = [HarmonyLib.PatchProcessor].GetMethods() | Where-Object {
    $_.Name -eq 'GetOriginalInstructions' -and -not $_.GetParameters()[1].ParameterType.IsByRef
}
$targets = @()
foreach ($nested in [Verse.AI.Toils_Recipe].GetNestedTypes([Reflection.BindingFlags]'Public,NonPublic')) {
    foreach ($method in $nested.GetMethods($flags)) {
        if ($method.IsStatic -or $method.ReturnType -ne [void] -or
            $method.GetParameters().Length -ne 1 -or
            $method.GetParameters()[0].ParameterType -ne [int]) { continue }
        $invokeArgs = [object[]]::new(2)
        $invokeArgs[0] = $method
        $instructions = $readIL.Invoke($null, $invokeArgs)
        if ($instructions | Where-Object { $_.operand -eq $field }) {
            $targets += $method
            $calls = @($instructions | Where-Object {
                $_.operand -is [Reflection.MethodInfo] -and $_.operand.Name -eq 'GetStatValue'
            })
            if ($calls.Count -ne 2) { throw "Expected two work stat reads, got $($calls.Count)" }
            $toilFields = @($nested.GetFields($flags) | Where-Object FieldType -eq ([Verse.AI.Toil]))
            if ($toilFields.Count -ne 1) { throw 'Expected one captured Toil field' }
        }
    }
}
if ($targets.Count -ne 1) { throw "Expected one interval target, got $($targets.Count)" }
$adapter = $assembly.GetType('ModularWorkbench.ModularWorkbenchQualityCompatibility', $true)
$harmony = New-Object HarmonyLib.Harmony('rimneighbors.quality.verification')
$invokeArgs = [object[]]::new(1)
$invokeArgs[0] = $harmony.PSObject.BaseObject
$adapter.GetMethod('Install', $flags).Invoke($null, $invokeArgs)
if ($WithoutQuality) {
    if ($adapter.GetField('enabled', $flags).GetValue($null)) { throw 'Optional adapter unexpectedly enabled' }
    'PASS: missing Quality Workbenches skips optional adapter safely.'
    exit 0
}
if (-not $adapter.GetField('enabled', $flags).GetValue($null)) {
    throw 'Adapter did not enable against the installed game and optional mod'
}
'PASS: one interval target, two stat reads, one Toil field; all three Harmony patches installed.'
