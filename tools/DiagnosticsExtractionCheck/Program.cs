using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Mono.Cecil;

if (args.Length != 6) throw new ArgumentException("Game, EDM, old RN, new RN, old trace, new trace required.");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) => {
    string file = Path.Combine(game, name.Name + ".dll");
    return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
};
using var oldRn = AssemblyDefinition.ReadAssembly(args[2]);
using var newRn = AssemblyDefinition.ReadAssembly(args[3]);
using var oldTrace = AssemblyDefinition.ReadAssembly(args[4]);
using var newTrace = AssemblyDefinition.ReadAssembly(args[5]);
IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> roots) => roots.SelectMany(t => new[] { t }.Concat(Types(t.NestedTypes)));
var rnTypes = Types(newRn.MainModule.Types).ToDictionary(t => t.FullName);
var traceTypes = Types(newTrace.MainModule.Types).ToDictionary(t => t.FullName);
string Body(MethodDefinition m) => !m.HasBody ? "" : string.Join("\n", m.Body.Instructions.Select(i => i.OpCode + " " + i.Operand))
    + string.Join(";", m.Body.Variables.Select(v => v.VariableType.FullName))
    + string.Join(";", m.Body.ExceptionHandlers.Select(e => $"{e.HandlerType}:{e.TryStart}:{e.TryEnd}:{e.HandlerStart}:{e.HandlerEnd}:{e.CatchType}"));
int Compare(TypeDefinition before, TypeDefinition after) {
    if (!before.Fields.Select(f => f.FullName).SequenceEqual(after.Fields.Select(f => f.FullName))) throw new Exception("Changed fields: " + before.FullName);
    foreach (var method in before.Methods) {
        var replacement = after.Methods.SingleOrDefault(m => m.FullName == method.FullName);
        if (replacement == null || Body(method) != Body(replacement)) throw new Exception("Changed body: " + method.FullName);
    }
    return before.Methods.Count;
}
int retained = 0, moved = 0, observed = 0, movedTypes = 0;
foreach (var type in Types(oldRn.MainModule.Types).Where(t => t.FullName.StartsWith("SpeciesDiversity.") || t.FullName.StartsWith("ModularWorkbench."))) {
    if (rnTypes.TryGetValue(type.FullName, out var same)) {
        if (traceTypes.ContainsKey(type.FullName)) throw new Exception("Double-owned type: " + type.FullName);
        retained += Compare(type, same);
    } else {
        if (!traceTypes.TryGetValue(type.FullName, out var relocated)) throw new Exception("Lost type: " + type.FullName);
        moved += Compare(type, relocated); movedTypes++;
    }
}
foreach (var type in Types(oldTrace.MainModule.Types).Where(t => t.FullName.StartsWith("GGLoadDiagnostics.")))
    observed += Compare(type, traceTypes[type.FullName]);
if (newRn.MainModule.AssemblyReferences.Any(a => a.Name.StartsWith("GGLoadDiagnostics"))) throw new Exception("RN acquired Diagnostics dependency");
if (newTrace.MainModule.AssemblyReferences.Any(a => a.Name == "SpeciesDiversity" || a.Name == "AlienRace")) throw new Exception("Diagnostics acquired RN/HAR dependency");
Console.WriteLine($"PASS migration: {retained} RN core methods retained; {moved} compatibility methods/{movedTypes} types relocated unchanged; {observed} diagnostic methods unchanged; no double owner or RN/HAR hard dependency.");

var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Assembly-CSharp.dll"));
var edm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var trace = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[5]));
const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
var policy = trace.GetType("GGLoadDiagnostics.Compatibility.ElderDragonLoverGuardCompatibility", true)!;
var guard = policy.GetMethod("HasRelationshipTracker", any)!;
var target = AccessTools.DeclaredMethod(edm.GetType("ElderDragonMaid.Patch_LoverGuard", true)!, "Postfix");
var pawnType = engine.GetType("Verse.Pawn", true)!;
var relationField = AccessTools.Field(pawnType, "relations");
object victim = RuntimeHelpers.GetUninitializedObject(pawnType);
object tracker = RuntimeHelpers.GetUninitializedObject(relationField.FieldType);
if ((bool)guard.Invoke(null, [null])! || (bool)guard.Invoke(null, [victim])!) throw new Exception("Absent data allowed");
relationField.SetValue(victim, tracker);
if (!(bool)guard.Invoke(null, [victim])!) throw new Exception("Tracked non-humanlike pawn excluded");
relationField.SetValue(victim, null);
object health = RuntimeHelpers.GetUninitializedObject(AccessTools.Field(pawnType, "health").FieldType);
AccessTools.Field(pawnType, "health").SetValue(victim, health);
var healthState = AccessTools.Field(health.GetType(), "healthState");
healthState.SetValue(health, Enum.Parse(healthState.FieldType, "Mobile"));
var mapIndex = AccessTools.Field(pawnType, "mapIndexOrState");
mapIndex.SetValue(victim, Convert.ChangeType(0, mapIndex.FieldType));
object damage = Activator.CreateInstance(engine.GetType("Verse.DamageInfo", true)!)!;
AccessTools.Field(damage.GetType(), "instigatorInt").SetValue(damage, RuntimeHelpers.GetUninitializedObject(pawnType));
var harmony = new Harmony("codex.tests.edm.guard.actual");
var spawned = AccessTools.DeclaredPropertyGetter(engine.GetType("Verse.Thing", true)!, "Spawned");
try {
    // Isolated process only: stand in for an already-spawned victim without
    // constructing a game/map. Leave the real EDM and relation-query bodies intact.
    harmony.Patch(spawned, prefix: new HarmonyMethod(typeof(SpawnedFixture), nameof(SpawnedFixture.Prefix)));
    bool reproduced = false;
    try { target.Invoke(null, [victim, damage, 1f]); }
    catch (TargetInvocationException error) when (error.InnerException is NullReferenceException &&
        (error.InnerException.StackTrace!.Contains("HasAnyLovePartner") || error.InnerException.StackTrace.Contains("ExistingLovePartner"))) { reproduced = true; }
    if (!reproduced) throw new Exception("Actual missing-relation EDM failure not reproduced");
    harmony.Patch(target, prefix: new HarmonyMethod(guard));
    for (int i = 0; i < 100; i++) target.Invoke(null, [victim, damage, 1f]);
    if (relationField.GetValue(victim) != null) throw new Exception("Guard mutated relationship data");
    relationField.SetValue(victim, tracker);
    target.Invoke(null, [victim, damage, 0f]); // Original no-damage branch remains allowed.
    foreach (var method in policy.GetMethods(any | BindingFlags.DeclaredOnly)) RuntimeHelpers.PrepareMethod(method.MethodHandle);
    Console.WriteLine("PASS actual1.7 EDM/Harmony: original missing-relation damage failure reproduced, 100 patched repeats safe, tracked victim allowed, no relation mutation, wrapper and policy JIT pass.");
} finally { harmony.Unpatch(target, HarmonyPatchType.All, harmony.Id); harmony.Unpatch(spawned, HarmonyPatchType.All, harmony.Id); }

// Force runtime signature resolution for every migrated type, not merely a
// textual API audit. This catches engine assembly moves in native-array types.
foreach (var type in trace.GetTypes().Where(t => t.Namespace == "SpeciesDiversity")) {
    _ = type.GetFields(any | BindingFlags.DeclaredOnly).Select(f => f.FieldType).ToArray();
    foreach (var method in type.GetMethods(any | BindingFlags.DeclaredOnly).Where(m => !m.ContainsGenericParameters)) RuntimeHelpers.PrepareMethod(method.MethodHandle);
}
Console.WriteLine("PASS migrated runtime signatures/JIT. No user game/save/startup or real map initialized; in-game validation pending.");

// Use the actual engine's file-overlay selector, explicitly supplying folders.
// Only directory/file enumeration occurs; no ModContentPack/game is constructed.
var selector = AccessTools.DeclaredMethod(engine.GetType("Verse.ModContentPack", true)!, "GetAllFilesForMod");
string modRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[5])!, "../.."));
if (!File.Exists(Path.Combine(modRoot, "LoadFolders.xml")))
    modRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[5])!, "../../.."));
foreach (string version in new[] { "1.6", "1.7" }) {
    var folders = version == "1.7" ? new List<string> { Path.Combine(modRoot,"1.7"), Path.Combine(modRoot,"1.6"), modRoot }
        : new List<string> { Path.Combine(modRoot,"1.6"), modRoot };
    var selected = (System.Collections.IDictionary)selector.Invoke(null, [null, "Assemblies", (Func<string,bool>)(ext => ext == ".dll"), folders])!;
    var values = selected.Values.Cast<FileInfo>().ToArray();
    if (values.Length != 2 || values.Single(f => f.Name == "GGLoadDiagnostics.FloorTrace.dll").Directory!.Parent!.Name != version)
        throw new Exception("Wrong runtime DLL overlay for " + version);
}
Console.WriteLine("PASS actual engine folder selector: one companion per version, correct1.6/1.7 override, original diagnostic retained.");

static class SpawnedFixture
{
    public static bool Prefix(ref bool __result) { __result = true; return false; }
}
