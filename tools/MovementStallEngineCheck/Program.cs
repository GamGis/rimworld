using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Mono.Cecil;
if(args.Length!=4)throw new ArgumentException("Game dir, DDLF DLL, trace DLL, previous trace DLL required");
string game=Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    string file=Path.Combine(game,name.Name+".dll");return File.Exists(file)?context.LoadFromAssemblyPath(file):null;
};
var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var ddl=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var trace=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
const BindingFlags any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
Type E(string type)=>engine.GetType("Verse."+type,true)!;
var observer=trace.GetType("GGLoadDiagnostics.FloorTrace.MovementStallTrace",true)!;
var follower=E("AI.Pawn_PathFollower");var pawn=E("Pawn");var targetInfo=E("LocalTargetInfo");var mode=E("AI.PathEndMode");
observer.GetMethod("BindOptional",any)!.Invoke(null,null);
if(observer.GetField("pending",any)!.GetValue(null)==null || observer.GetField("tryPending",any)!.GetValue(null)==null)
    throw new Exception("Actual optional route reader did not bind");
var tick=AccessTools.DeclaredMethod(follower,"PatherTick",Type.EmptyTypes);
var blocker=AccessTools.DeclaredMethod(follower,"BuildingBlockingNextPathCell",Type.EmptyTypes);
var start=AccessTools.DeclaredMethod(follower,"StartPath",[targetInfo,mode]);
var continuation=AccessTools.DeclaredMethod(ddl.GetType("LogicalFloors.FloorNavigation",true)!,"StartPathOnFloor",[pawn,targetInfo,typeof(int),mode]);
var harmony=new Harmony("codex.tests.movementtrace.actual");
HarmonyMethod Hook(string name)=>new(observer.GetMethod(name,any)!);
try{
    harmony.Patch(tick,postfix:Hook("Sample"));
    harmony.Patch(blocker,postfix:Hook("ObserveBlocker"));
    harmony.Patch(start,prefix:Hook("BeginStart"),finalizer:Hook("EndStart"));
    harmony.Patch(continuation,prefix:Hook("BeginContinuation"),finalizer:Hook("EndContinuation"));
    int count=0;foreach(var method in observer.GetMethods(any|BindingFlags.DeclaredOnly)){
        if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);count++;}
    }
    // Empty/incomplete subjects do nothing; both finalizers retain the same native error object.
    object state=Activator.CreateInstance(observer.GetNestedType("StartState",any)!)!;
    var error=new InvalidOperationException("original native error");
    foreach(string name in new[]{"EndStart","EndContinuation"})
        if(!ReferenceEquals(error,observer.GetMethod(name,any)!.Invoke(null,[error,state])))throw new Exception("Native exception changed");
    observer.GetMethod("Sample",any)!.Invoke(null,[null,null]);
    observer.GetMethod("ObserveBlocker",any)!.Invoke(null,[null,Activator.CreateInstance(E("IntVec3")),null]);
    var at=observer.GetMethod("At",any)!;
    if((string)at.Invoke(null,[null,0])! != "unavailable"
        || (string)at.Invoke(null,[new ProbeGrid(),1])! != "17"
        || !(at.Invoke(null,[new ProbeGrid(),9]) as string)!.StartsWith("outOfRange")
        || !(at.Invoke(null,[new ProbeGrid(),2]) as string)!.StartsWith("readError"))
        throw new Exception("Snapshot read fault was not isolated");
    // Validate all reflected native snapshot names against actual1.7, without creating a map or reading a live array.
    foreach(string name in new[]{"normalCost","fenceBlockedCost","flyingCost","buildings"})
        if(AccessTools.Field(E("PathFinderMapData"),name)==null)throw new Exception("Missing map data field "+name);
    foreach(string name in new[]{"normalCost","fenceBlockedCost","flyingCost"})
        if(AccessTools.Property(AccessTools.Field(E("PathFinderMapData"),name).FieldType,"Data")==null)
            throw new Exception("Missing cost-source array reader");
    if(AccessTools.Property(AccessTools.Field(E("PathFinderMapData"),"buildings").FieldType,"Buildings")==null)
        throw new Exception("Missing building-bit reader");
    foreach(string name in new[]{"peMode","curPathRequest"})if(AccessTools.Field(follower,name)==null)throw new Exception("Missing follower field "+name);
    if(AccessTools.Property(E("PathFinder"),"MapData")==null)throw new Exception("Missing pathfinder map data");
    var p=E("AI.Pathing");var normal=AccessTools.Property(p,"Normal") as MemberInfo ?? AccessTools.Field(p,"Normal");
    if(normal==null || AccessTools.Field(E("AI.PathingContext"),"pathGrid")==null || AccessTools.Property(E("AI.PathGrid"),"Grid_Unsafe")==null)
        throw new Exception("Missing pathing grid reader");
    Console.WriteLine($"PASS actual1.7 DDLF/Harmony:4 wrappers compiled; optional delegates/route readers bind; {count} methods JIT; null subjects and exact native-error preservation pass; native snapshot fields present.");
}finally{foreach(var target in new[]{tick,blocker,start,continuation})harmony.Unpatch(target,HarmonyPatchType.All,harmony.Id);}
using(var before=AssemblyDefinition.ReadAssembly(args[3]))
using(var after=AssemblyDefinition.ReadAssembly(args[2])){
    static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types)=>types.SelectMany(t=>new[]{t}.Concat(Types(t.NestedTypes)));
    var fresh=Types(after.MainModule.Types).ToDictionary(t=>t.FullName);int preserved=0;
    string Body(MethodDefinition method)=>!method.HasBody?"":string.Join("\n",method.Body.Instructions.Select(i=>i.OpCode+" "+i.Operand))
        +string.Join(";",method.Body.Variables.Select(v=>v.VariableType.FullName))
        +string.Join(";",method.Body.ExceptionHandlers.Select(e=>$"{e.HandlerType}:{e.TryStart}:{e.TryEnd}:{e.HandlerStart}:{e.HandlerEnd}:{e.CatchType}"));
    foreach(var old in Types(before.MainModule.Types).Where(t=>t.FullName.StartsWith("GGLoadDiagnostics."))){
        if(!fresh.TryGetValue(old.FullName,out var current))throw new Exception("Removed original trace type");
        if(!old.Fields.Select(f=>f.FullName).SequenceEqual(current.Fields.Select(f=>f.FullName)))throw new Exception("Original trace fields changed");
        foreach(var method in old.Methods){
            var match=current.Methods.SingleOrDefault(m=>m.FullName==method.FullName);
            if(match==null || Body(method)!=Body(match))throw new Exception("Original load observer changed: "+method.FullName);
            preserved++;
        }
    }
    foreach(var type in fresh.Values.Where(t=>t.FullName.StartsWith("GGLoadDiagnostics.FloorTrace.Movement") || t.Name=="WallStallWindow")){
        foreach(var method in type.Methods.Where(m=>m.HasBody))foreach(var instruction in method.Body.Instructions){
            if(instruction.Operand is MethodReference call &&
                (call.DeclaringType.FullName.StartsWith("Verse.Scribe") || call.DeclaringType.FullName=="LogicalFloors.FloorScope"
                || new[]{"StartPath","StartPathOnFloor","EndCurrentJob","StopDead","SetPositionDirect","SetNewPathRequest","CanReach","WalkableBy","FindPathNow"}.Contains(call.Name)))
                throw new Exception("Unexpected gameplay-changing/reentrant query call: "+call.FullName);
            if(instruction.OpCode.Code==Mono.Cecil.Cil.Code.Stfld && instruction.Operand is FieldReference field
                && (field.DeclaringType.FullName.StartsWith("Verse.") || field.DeclaringType.FullName.StartsWith("RimWorld.")))
                throw new Exception("Engine state write: "+field.FullName);
        }
    }
    Console.WriteLine($"PASS preservation/safety boundary: {preserved} old load-trace methods and fields unchanged; no new native state stores, Scribe, path/job changes, floor scopes or recursive path queries.");
}
Console.WriteLine("No real game/map/save/path search invoked. Runtime wall capture remains pending.");

public class ProbeGrid{
    public int Length=>3;
    public int this[int index]=>index==2?throw new InvalidOperationException("read fault"):17;
}
