using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

if(args.Length!=3) throw new ArgumentException("Game directory, Logical Floors DLL, built trace DLL required");
string game=Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    string path=Path.Combine(game,name.Name+".dll");
    return File.Exists(path)?context.LoadFromAssemblyPath(path):null;
};
var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var floors=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var trace=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
Type E(string name)=>engine.GetType("Verse."+name,true)!;
const BindingFlags any=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
Type policy=trace.GetType("GGLoadDiagnostics.FloorTrace.FloorLoadRefundTrace",true)!;
var bind=policy.GetMethod("Bind",any)!;
bind.MakeGenericMethod(E("Thing")).Invoke(null,[floors.GetType("LogicalFloors.Floors",true),"Of"]);
bind.MakeGenericMethod(E("Map")).Invoke(null,[floors.GetType("LogicalFloors.FloorContext",true),"At"]);
var mapLoad=AccessTools.DeclaredMethod(E("Map"),"FinalizeLoading",Type.EmptyTypes);
var spawn=AccessTools.DeclaredMethod(E("GenSpawn"),"SpawnBuildingAsPossible",[E("Building"),E("Map"),typeof(bool)]);
var read=AccessTools.DeclaredMethod(E("GridsUtility"),"GetThingList",[E("IntVec3"),E("Map")]);
var wipe=AccessTools.DeclaredMethod(E("GenSpawn"),"SpawningWipes",[E("BuildableDef"),E("BuildableDef"),typeof(bool)]);
var refund=AccessTools.DeclaredMethod(E("GenSpawn"),"Refund",[E("Thing"),E("Map"),E("CellRect"),typeof(bool),typeof(bool)]);
if(!PatchProcessor.GetOriginalInstructions(mapLoad).Any(i=>i.Calls(spawn)))
    throw new Exception("Native building placement not directly within inspected Map.FinalizeLoading boundary");
if(!PatchProcessor.GetOriginalInstructions(spawn).Any(i=>i.Calls(refund)))
    throw new Exception("Native blocked-placement refund call changed");
var harmony=new Harmony("codex.tests.floorloadtrace.actual");
HarmonyMethod Hook(string name,int priority=Priority.Normal)=>new(policy.GetMethod(name,any)!){priority=priority};
try {
    harmony.Patch(mapLoad,prefix:Hook("BeginLoad",Priority.First),finalizer:Hook("EndLoad",Priority.Last));
    harmony.Patch(spawn,prefix:Hook("BeginAttempt",Priority.First),finalizer:Hook("EndAttempt",Priority.Last));
    harmony.Patch(read,postfix:Hook("ObserveRead",Priority.Last));
    harmony.Patch(wipe,postfix:Hook("ObserveWipe",Priority.Last));
    harmony.Patch(refund,prefix:Hook("ObserveRefund",Priority.First));
    int prepared=0;
    foreach(var method in policy.GetMethods(any|BindingFlags.DeclaredOnly))
        if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);prepared++;}
    Console.WriteLine($"PASS actual 1.7: all 5 Harmony wrappers compiled; optional floor delegates bound; native load->placement->refund ordering verified; {prepared} policy methods JIT-prepared.");
} finally { foreach(var target in new[]{mapLoad,spawn,read,wipe,refund}) harmony.Unpatch(target,HarmonyPatchType.All,harmony.Id); }
Console.WriteLine("No original map method or refund invoked; no game/save/renderer/settings loaded. In-game trace remains pending.");
