using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

if (args.Length != 3) throw new ArgumentException("Game directory, Logical Floors DLL, built RN DLL required.");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Assembly-CSharp.dll"));
var floors = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var rn = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
Type E(string name) => engine.GetType(name, true)!;
var policy = rn.GetType("SpeciesDiversity.LogicalFloorLightingCompatibility", true)!;
var mapType = E("Verse.Map");
var glowerType = E("Verse.CompGlower");
var managerType = E("RimWorld.PowerNetManager");
var mapInit = AccessTools.DeclaredMethod(mapType, "FinalizeInit", Type.EmptyTypes);
policy.GetMethod("ValidateNativeRefreshOwner", any)!.Invoke(null, [mapInit]);
var reconnect = AccessTools.DeclaredMethod(floors.GetType("LogicalFloors.FloorPowerUpdate", true)!,
    "ConnectionsOnOwnFloor", [managerType]);
if (reconnect == null || !reconnect.IsStatic || reconnect.ReturnType != typeof(void))
    throw new Exception("Unsupported actual Logical Floors reconnect API");
var powerSetter = AccessTools.PropertySetter(E("RimWorld.CompPowerTrader"), "PowerOn");
if (!PatchProcessor.GetOriginalInstructions(reconnect).Any(x => x.Calls(powerSetter)))
    throw new Exception("Actual reconnect no longer emits the inspected power notification");
int prepared = 0;
foreach (var method in policy.GetMethods(any | BindingFlags.DeclaredOnly))
{
    RuntimeHelpers.PrepareMethod(method.MethodHandle); prepared++;
}

// Only isolated uninitialized test objects. No map construction, game/startup,
// audio, settings, world, Scribe or user save is invoked.
object map = RuntimeHelpers.GetUninitializedObject(mapType);
object manager = RuntimeHelpers.GetUninitializedObject(managerType);
AccessTools.Field(managerType, "map").SetValue(manager, map);
object parent = RuntimeHelpers.GetUninitializedObject(E("Verse.ThingWithComps"));
var mapIndex = AccessTools.Field(E("Verse.Thing"), "mapIndexOrState");
mapIndex.SetValue(parent, Convert.ChangeType(-1, mapIndex.FieldType));
object def = RuntimeHelpers.GetUninitializedObject(E("Verse.ThingDef"));
AccessTools.Field(E("Verse.Def"), "defName").SetValue(def, "FixtureLamp");
AccessTools.Field(E("Verse.Thing"), "def").SetValue(parent, def);
object glower = RuntimeHelpers.GetUninitializedObject(glowerType);
AccessTools.Field(E("Verse.ThingComp"), "parent").SetValue(glower, parent);
var lit = AccessTools.Field(glowerType, "glowOnInt");
var update = AccessTools.DeclaredMethod(glowerType, "UpdateLit", [mapType]);
bool OriginalFails()
{
    lit.SetValue(glower, true);
    try { update.Invoke(glower, [null]); }
    catch (TargetInvocationException exception) when (exception.InnerException is NullReferenceException) { return true; }
    return false;
}
if (!OriginalFails()) throw new Exception("Original native null-map light transition not reproduced");
var harmony = new Harmony("codex.tests.logicalfloor.lighting.boundary");
object?[] mapArgs = [map, null];
object?[] reconnectArgs = [manager, null];
try
{
    // Compile all three real Harmony wrappers as well as JIT-preparing the policy.
    // Do not invoke native map initialization or reconnection on fixture objects.
    harmony.Patch(mapInit,
        prefix: new HarmonyMethod(policy.GetMethod("EnterInitialization", any)!),
        finalizer: new HarmonyMethod(policy.GetMethod("LeaveInitialization", any)!));
    harmony.Patch(reconnect,
        prefix: new HarmonyMethod(policy.GetMethod("EnterReconnection", any)!),
        finalizer: new HarmonyMethod(policy.GetMethod("LeaveReconnection", any)!));
    policy.GetMethod("EnterInitialization", any)!.Invoke(null, mapArgs);
    policy.GetMethod("EnterReconnection", any)!.Invoke(null, reconnectArgs);
    harmony.Patch(update, prefix: new HarmonyMethod(policy.GetMethod("RunLightingNow", any)!));
    lit.SetValue(glower, true);
    update.Invoke(glower, [null]);
    if (!(bool)lit.GetValue(glower)!) throw new Exception("Guard changed native lighting state before its late owner");
    object frame = mapArgs[1]!;
    if ((int)AccessTools.Field(frame.GetType(), "Deferred").GetValue(frame)! != 1)
        throw new Exception("Native update was not deferred");
    if (!(bool)AccessTools.Field(frame.GetType(), "SawNullMap").GetValue(frame)!)
        throw new Exception("Native diagnostic did not capture missing map");
    // Avoid exercising the live engine logger in this isolated diagnostic.
    AccessTools.Field(frame.GetType(), "Deferred").SetValue(frame, 0);
}
finally
{
    foreach (var target in new[] { update, reconnect, mapInit })
        harmony.Unpatch(target, HarmonyPatchType.All, harmony.Id);
    policy.GetMethod("LeaveReconnection", any)!.Invoke(null, [null, reconnectArgs[1]]);
    policy.GetMethod("LeaveInitialization", any)!.Invoke(null, [null, mapArgs[1]]);
}
if (!OriginalFails()) throw new Exception("Native behavior/context was not restored outside the boundary");
Console.WriteLine($"PASS actual 1.7 engine/Harmony: all 3 real wrappers compiled; native CompGlower null-map failure reproduced and guarded inside the exact boundary; {prepared} methods prepared; native late refresh order and Logical Floors setter API validated.");
Console.WriteLine("No real map/game/save/config or renderer initialized. Actual failing save's null/device still requires in-game diagnostic confirmation.");
