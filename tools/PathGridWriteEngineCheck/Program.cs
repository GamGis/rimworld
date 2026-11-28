using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Mono.Cecil;
if(args.Length!=4)throw new ArgumentException("Game dir, DDLF DLL, built trace DLL, previous trace DLL required");
string game=Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    string file=Path.Combine(game,name.Name+".dll");return File.Exists(file)?context.LoadFromAssemblyPath(file):null;
};
var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var trace=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
const BindingFlags any=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
Type E(string name)=>engine.GetType("Verse."+name,true)!;
var grid=E("AI.PathGrid");var cell=E("IntVec3");var observer=trace.GetType("GGLoadDiagnostics.FloorTrace.PathGridWriteTrace",true)!;
observer.GetMethod("BindOptional",any)!.Invoke(null,null);
var storedReader=(Delegate)observer.GetField("readStored",any)!.GetValue(null)!;
if(storedReader.DynamicInvoke(RuntimeHelpers.GetUninitializedObject(grid),0)!=null)
    throw new Exception("Uncreated native buffer was read as created");
var recalc=AccessTools.DeclaredMethod(grid,"RecalculatePerceivedPathCostAt",[cell,typeof(bool).MakeByRefType()]);
var direct=AccessTools.DeclaredMethod(grid,"RecalcuateCellDirect",[cell]);
var calculate=AccessTools.DeclaredMethod(grid,"CalculatedCostAt",[cell,typeof(bool),cell,typeof(int?)]);
if(recalc.ReturnType!=typeof(void)||direct.ReturnType!=typeof(bool)||calculate.ReturnType!=typeof(int))throw new Exception("Native API mismatch");
if((int)AccessTools.Field(grid,"ImpassableCost").GetRawConstantValue()! !=10000)throw new Exception("Impassability boundary changed");
var harmony=new Harmony("codex.tests.pathgridwrite.actual");HarmonyMethod Hook(string name)=>new(observer.GetMethod(name,any)!);
try{
    foreach(var method in new[]{recalc,direct})harmony.Patch(method,prefix:Hook("BeginWrite"),finalizer:Hook("EndWrite"));
    harmony.Patch(calculate,postfix:Hook("ObserveCalculation"));
    int prepared=0;foreach(var method in observer.GetMethods(any|BindingFlags.DeclaredOnly))
        if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);prepared++;}
    object?[] beginArgs=[null,Activator.CreateInstance(cell),recalc,null];observer.GetMethod("BeginWrite",any)!.Invoke(null,beginArgs);
    if(beginArgs[3]!=null)throw new Exception("Null subject acquired state");
    observer.GetMethod("ObserveCalculation",any)!.Invoke(null,[null,Activator.CreateInstance(cell),30]);
    var original=new InvalidOperationException("original game error");
    if(!ReferenceEquals(original,observer.GetMethod("EndWrite",any)!.Invoke(null,[original,null])))throw new Exception("Native error object changed");
    Console.WriteLine($"PASS actual1.7/DDLF:3 wrappers compile; optional floor/catalog readers bind; {prepared} observer methods JIT; null/no-state paths and exact native exception preservation pass.");
}finally{foreach(var target in new[]{recalc,direct,calculate})harmony.Unpatch(target,HarmonyPatchType.All,harmony.Id);}

using(var native=AssemblyDefinition.ReadAssembly(Path.Combine(game,"Assembly-CSharp.dll"))){
    var pathGrid=native.MainModule.GetType("Verse.AI.PathGrid");
    var writers=pathGrid.Methods.Where(m=>m.HasBody&&m.Body.Instructions.Any(i=>i.Operand is MethodReference call
        &&call.Name=="set_Item"&&call.DeclaringType is GenericInstanceType array
        &&array.ElementType.FullName=="Unity.Collections.NativeArray`1"&&array.GenericArguments[0].FullName=="System.Int32")).ToArray();
    if(writers.Length!=2||writers.Any(m=>!new[]{"RecalculatePerceivedPathCostAt","RecalcuateCellDirect"}.Contains(m.Name)))
        throw new Exception("Uncovered native path-grid writer: "+string.Join(",",writers.Select(m=>m.FullName)));
    var flush=pathGrid.Methods.Single(m=>m.Name=="ReEnableIncrementalDirtying");
    if(!flush.Body.Instructions.Any(i=>i.Operand is MethodReference call&&call.Name=="RecalcuateCellDirect"))throw new Exception("Deferred flush boundary changed");
    Console.WriteLine("PASS IL coverage: both native int PathGrid array writers covered; deferred dirty flush calls guarded direct writer. External raw-array stores are not covered.");
}
using(var old=AssemblyDefinition.ReadAssembly(args[3]))using(var fresh=AssemblyDefinition.ReadAssembly(args[2])){
    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> roots)=>roots.SelectMany(t=>new[]{t}.Concat(All(t.NestedTypes)));
    var newTypes=All(fresh.MainModule.Types).ToDictionary(t=>t.FullName);int preserved=0;
    string Body(MethodDefinition method)=>!method.HasBody?"":string.Join("\n",method.Body.Instructions.Select(i=>i.OpCode+" "+i.Operand))
        +string.Join(";",method.Body.Variables.Select(v=>v.VariableType.FullName))
        +string.Join(";",method.Body.ExceptionHandlers.Select(e=>$"{e.HandlerType}:{e.TryStart}:{e.TryEnd}:{e.HandlerStart}:{e.HandlerEnd}:{e.CatchType}"));
    foreach(var type in All(old.MainModule.Types).Where(t=>t.FullName.StartsWith("GGLoadDiagnostics."))){
        if(!newTypes.TryGetValue(type.FullName,out var replacement))throw new Exception("Removed old diagnostic type");
        if(!type.Fields.Select(f=>f.FullName).SequenceEqual(replacement.Fields.Select(f=>f.FullName)))throw new Exception("Old diagnostic fields changed");
        foreach(var method in type.Methods){
            var other=replacement.Methods.SingleOrDefault(m=>m.FullName==method.FullName);
            if(other==null||Body(method)!=Body(other))throw new Exception("Old diagnostic method changed: "+method.FullName);
            preserved++;
        }
    }
    foreach(var type in newTypes.Values.Where(t=>t.FullName.StartsWith("GGLoadDiagnostics.FloorTrace.PathGridWrite")))
        foreach(var method in type.Methods.Where(m=>m.HasBody))foreach(var instruction in method.Body.Instructions){
            if(instruction.Operand is MethodReference call){
                if(call.DeclaringType.FullName.StartsWith("Verse.Scribe")||call.DeclaringType.FullName=="LogicalFloors.FloorScope"
                    ||new[]{"StartPath","EndCurrentJob","StopDead","SetPositionDirect","FindPathNow","CalculatedCostAt","RecalcuateCellDirect","RecalculatePerceivedPathCostAt","RecalculateAllPerceivedPathCosts","ReEnableIncrementalDirtying","CanReach","WalkableBy"}.Contains(call.Name)
                    ||(call.Name=="set_Item"&&call.DeclaringType.FullName.StartsWith("Unity.Collections.NativeArray")))
                    throw new Exception("Observer changes/reenters game: "+call.FullName);
            }
            if(instruction.OpCode.Code==Mono.Cecil.Cil.Code.Stfld&&instruction.Operand is FieldReference field
                &&(field.DeclaringType.FullName.StartsWith("Verse.")||field.DeclaringType.FullName.StartsWith("RimWorld.")))throw new Exception("Native field write");
        }
    Console.WriteLine($"PASS {preserved} previous diagnostic method bodies/fields unchanged; new observer has no native state/array stores, recomputation, floor scopes, path/job changes or Scribe.");
}
Console.WriteLine("No real map/save initialized or native grid changed. Actual last-writer capture remains pending.");
