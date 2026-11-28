using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Mono.Cecil;

if (args.Length != 6) throw new ArgumentException("Game, ReBuild DLL, new RN, new MA, old RN, old MA required.");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Assembly-CSharp.dll"));
var rebuild = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var rn = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
var ma = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[3]));
const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
var prefix = rn.GetType("SpeciesDiversity.RebuildRoofLoadingCompatibility", true)!
    .GetMethod("ShouldRunRoofChanged", any)!;
var target = rebuild.GetType("ReBuildDoorsAndCorners.RoofGrid_SetRoof_Patch", true)!
    .GetMethod("Postfix", any)!;
var expectedSignature = new[] { "Verse.RoofGrid", "Verse.IntVec3", "Verse.RoofDef", "Verse.Map" };
if (!target.IsStatic || target.ReturnType != typeof(void)
    || !target.GetParameters().Select(x => x.ParameterType.FullName).SequenceEqual(expectedSignature))
    throw new Exception("Unsupported actual ReBuild callback signature");
var scribe = engine.GetType("Verse.Scribe", true)!;
var mode = scribe.GetField("mode", any)!;
foreach (string name in Enum.GetNames(mode.FieldType))
{
    mode.SetValue(null, Enum.Parse(mode.FieldType, name));
    if ((bool)prefix.Invoke(null, null)! != (name != "LoadingVars"))
        throw new Exception("Wrong real-engine load-phase predicate: " + name);
}
mode.SetValue(null, Enum.Parse(mode.FieldType, "LoadingVars"));
object?[] callArgs = [null, Activator.CreateInstance(engine.GetType("Verse.IntVec3", true)!), null, null];
bool reproduced = false;
try { target.Invoke(null, callArgs); }
catch (TargetInvocationException exception) when (exception.InnerException is NullReferenceException) { reproduced = true; }
if (!reproduced) throw new Exception("Expected unguarded original null-map callback to fail");
var harmony = new Harmony("codex.tests.rebuild.actual.load-boundary");
try
{
    harmony.Patch(target, prefix: new HarmonyMethod(prefix));
    target.Invoke(null, callArgs); // Must skip before touching the unconstructed map.
}
finally
{
    harmony.Unpatch(target, HarmonyPatchType.All, harmony.Id);
    mode.SetValue(null, Enum.Parse(mode.FieldType, "Inactive"));
}
int prepared = 0;
foreach (var type in new[] { rn.GetType("SpeciesDiversity.RebuildRoofLoadingCompatibility", true)!,
    ma.GetType("MaidnoidAdventures.MaidnoidCampaignMusicUtility", true)! })
foreach (var method in type.GetMethods(any | BindingFlags.DeclaredOnly))
{
    RuntimeHelpers.PrepareMethod(method.MethodHandle); prepared++;
}
Console.WriteLine($"PASS actual 1.7 Harmony/ReBuild callback: original failure reproduced, LoadingVars guarded, every other Scribe mode allowed; {prepared} RN/MA methods prepared.");

int rnUnchanged = Compare(args[4], args[2], allowMusic: false);
int maUnchanged = Compare(args[5], args[3], allowMusic: true);
Console.WriteLine($"PASS binary boundary: all {rnUnchanged} existing RN bodies unchanged; {maUnchanged} existing MA bodies unchanged, only MusicUtility.TryPlay changed.");
using var rb = AssemblyDefinition.ReadAssembly(args[1]);
var glassSpawn = rb.MainModule.GetType("ReBuildDoorsAndCorners.CompGlassWall").Methods.Single(x => x.Name == "PostSpawnSetup");
if (!glassSpawn.Body.Instructions.Any(x => x.Operand is MethodReference method && method.Name == "BuildCellsCache"))
    throw new Exception("Actual ReBuild no longer owns the late initial cache build");
Console.WriteLine("PASS actual native CompGlassWall.PostSpawnSetup retains cache rebuilding. No game startup, save load, map allocation, UI or sound playback invoked.");

static int Compare(string before, string after, bool allowMusic)
{
    using var a = AssemblyDefinition.ReadAssembly(before);
    using var b = AssemblyDefinition.ReadAssembly(after);
    static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> input)
        => input.SelectMany(x => new[] { x }.Concat(Types(x.NestedTypes)));
    var newTypes = Types(b.MainModule.Types).ToDictionary(x => x.FullName);
    var newMethods = newTypes.Values.SelectMany(x => x.Methods).ToDictionary(x => x.FullName);
    int unchanged = 0, changed = 0;
    foreach (var oldType in Types(a.MainModule.Types))
    {
        if (!newTypes.TryGetValue(oldType.FullName, out var newType)) throw new Exception("Removed type " + oldType.FullName);
        var oldFields = oldType.Fields.Select(x => x.FullName).ToArray();
        var addedFields = newType.Fields.Select(x => x.FullName).Except(oldFields).ToArray();
        if (oldFields.Except(newType.Fields.Select(x => x.FullName)).Any()
            || addedFields.Length > (allowMusic && oldType.Name == "MaidnoidCampaignMusicUtility" ? 2 : 0))
            throw new Exception("Unexpected field/save boundary change in " + oldType.FullName);
        foreach (var old in oldType.Methods)
        {
            if (!newMethods.TryGetValue(old.FullName, out var fresh)) throw new Exception("Removed method " + old.FullName);
            string Body(MethodDefinition method) => !method.HasBody ? "" : string.Join("\n",
                method.Body.Instructions.Select(x => x.OpCode + " " + x.Operand))
                + string.Join(";", method.Body.Variables.Select(x => x.VariableType.FullName))
                + string.Join(";", method.Body.ExceptionHandlers.Select(x => $"{x.HandlerType}:{x.TryStart}:{x.TryEnd}:{x.HandlerStart}:{x.HandlerEnd}:{x.CatchType}"));
            if (Body(old) == Body(fresh)) { unchanged++; continue; }
            if (!allowMusic || old.DeclaringType.FullName != "MaidnoidAdventures.MaidnoidCampaignMusicUtility" || old.Name != "TryPlay")
                throw new Exception("Unexpected changed method " + old.FullName);
            changed++;
        }
    }
    if (changed != (allowMusic ? 1 : 0)) throw new Exception("Unexpected changed body count");
    return unchanged;
}
