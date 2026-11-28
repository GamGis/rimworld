using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

if(args.Length!=4)throw new ArgumentException("Game, DDLF DLL, Pumpkin Flight DLL, RN DLL required");
string game=Path.GetFullPath(args[0]); string pumpkinDirectory=Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
string coreDirectory=Path.GetFullPath(Path.Combine(pumpkinDirectory,"../../../Assemblies"));
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    foreach(string folder in new[]{game,pumpkinDirectory,coreDirectory}){
        string candidate=Path.Combine(folder,name.Name+".dll");if(File.Exists(candidate))return context.LoadFromAssemblyPath(candidate);
    }return null;
};
var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var dd=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var pumpkin=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
var rn=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[3]));
Type E(string s)=>engine.GetType("Verse."+s,true)!;
const BindingFlags any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
var policy=rn.GetType("SpeciesDiversity.PumpkinFloorLoadingCompatibility",true)!;
var target=AccessTools.DeclaredMethod(pumpkin.GetType("PumpkinLib.Flight.PumpkinFlightPatch_SpawnBuilding",true)!,"Prefix",[E("Building"),E("Map"),typeof(bool)]);
var canonical=AccessTools.DeclaredMethod(dd.GetType("LogicalFloors.BuildingLoadScope",true)!,"Prefix");
var scope=canonical.GetParameters()[3].ParameterType.GetElementType()!;
if(!typeof(IDisposable).IsAssignableFrom(scope))throw new Exception("Unexpected DDLF scope");
var bridge=policy.GetMethod("BindEntry",any)!.MakeGenericMethod(scope).Invoke(null,[canonical]);
RuntimeHelpers.PrepareMethod(((Delegate)bridge!).Method.MethodHandle);
policy.GetField("enter",any)!.SetValue(null,bridge);
var of=AccessTools.DeclaredMethod(dd.GetType("LogicalFloors.Floors",true)!,"Of",[E("Thing")]);
policy.GetField("floorOf",any)!.SetValue(null,Delegate.CreateDelegate(typeof(Func<,>).MakeGenericType(E("Thing"),typeof(int)),of));
var refund=AccessTools.Method(E("GenSpawn"),"Refund");
if(!PatchProcessor.GetOriginalInstructions(target).Any(i=>i.Calls(refund)))throw new Exception("Pumpkin replacement refund path changed");
var defer=AccessTools.DeclaredMethod(dd.GetType("LogicalFloors.StairConduitLoad",true)!,"Defer");
if(!PatchProcessor.GetOriginalInstructions(canonical).Any(i=>i.Calls(defer)))throw new Exception("Canonical stair deferral changed");
var harmony=new Harmony("codex.tests.pumpkin.ddlf.loading");
try{
    harmony.Patch(target,prefix:new HarmonyMethod(policy.GetMethod("BeforeReplacement",any)!),finalizer:new HarmonyMethod(policy.GetMethod("AfterReplacement",any)!));
    int count=0;
    foreach(var method in policy.GetMethods(any|BindingFlags.DeclaredOnly))if(!method.ContainsGenericParameters){RuntimeHelpers.PrepareMethod(method.MethodHandle);count++;}
    Console.WriteLine($"PASS actual 1.7 engine/DDLF/Pumpkin/Harmony: replacement wrapper compiled; typed canonical bridge bound and JIT-prepared; {count} policy methods prepared; real refund and canonical stair-deferral paths verified.");
}finally{harmony.Unpatch(target,HarmonyPatchType.All,harmony.Id);}
Console.WriteLine("No real game, map initialization, user save, refund, settings or renderer invoked. Full-save verification remains pending.");
