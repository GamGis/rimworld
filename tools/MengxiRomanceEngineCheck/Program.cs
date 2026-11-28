using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

if(args.Length!=4)throw new ArgumentException("Game, Mengxi DLL, Pumpkin Core DLL, new RN DLL required");
string game=Path.GetFullPath(args[0]);string mengxiDir=Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
string coreDir=Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    foreach(string dir in new[]{game,mengxiDir,coreDir}){string file=Path.Combine(dir,name.Name+".dll");if(File.Exists(file))return context.LoadFromAssemblyPath(file);}return null;
};
var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game,"Assembly-CSharp.dll"));
var mengxi=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var rn=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[3]));
const BindingFlags any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
var policy=rn.GetType("SpeciesDiversity.MengxiRomanceCompatibility",true)!;
var utility=mengxi.GetType("MengxiMagic.MengxiUtility",true)!;
var pawn=engine.GetType("Verse.Pawn",true)!;
var target=AccessTools.DeclaredMethod(utility,"IsBlockedPureLoveRomance",[pawn,pawn]);
var linked=AccessTools.DeclaredMethod(utility,"IsPureLoveLinked",[pawn]);
if(target.ReturnType!=typeof(bool) || !target.IsStatic || linked.ReturnType!=typeof(bool) || !linked.IsStatic)throw new Exception("Optional API mismatch");
policy.GetField("soulLinked",any)!.SetValue(null,Delegate.CreateDelegate(typeof(Func<,>).MakeGenericType(pawn,typeof(bool)),linked));
string[] callers={"Patch_PureLoveRomanceEligibility","Patch_PureLoveRomanceSelection","Patch_PureLoveRomanceInteraction","Patch_MengxiRomanceSuccessChance","Patch_PureLoveMarriageProposal"};
foreach(string name in callers){
    var method=AccessTools.DeclaredMethod(mengxi.GetType("MengxiMagic."+name,true)!,"Prefix");
    if(!PatchProcessor.GetOriginalInstructions(method).Any(i=>i.Calls(target)))throw new Exception("Shared original veto no longer used by "+name);
}
var harmony=new Harmony("codex.tests.mengxi.ideology.actual");
try{
    harmony.Patch(target,postfix:new HarmonyMethod(policy.GetMethod("RespectIdeology",any)!));
    if((bool)target.Invoke(null,[null,null])!)throw new Exception("Original null-pair allow changed");
    int prepared=0;foreach(var method in policy.GetMethods(any|BindingFlags.DeclaredOnly)){RuntimeHelpers.PrepareMethod(method.MethodHandle);prepared++;}
    Console.WriteLine($"PASS actual 1.7 game/Mengxi/Harmony: postfix compiled and null-pair executed; optional delegate bound; {prepared} policy methods JIT-prepared; all 5 original UI/selection/chance/interaction/proposal callers share the guarded helper.");
}finally{harmony.Unpatch(target,HarmonyPatchType.All,harmony.Id);}
Console.WriteLine("No game/save/map/ideology setup, real romance or relationship mutation invoked. In-game verification remains pending.");
