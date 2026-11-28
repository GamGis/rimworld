using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

if (args.Length != 3) throw new ArgumentException("Game directory, Harmony.dll, built GG DLL required.");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
_ = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Assembly-CSharp.dll"));
var gg = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
Type Engine(string name) => engine.GetType(name, true)!;
var signature = new[] { Engine("Verse.Thing"), Engine("Verse.Pawn"), typeof(bool), typeof(bool), Engine("Verse.JobDef") };
if (Engine("RimWorld.GenConstruct").GetMethod("CanConstruct", signature)?.ReturnType != typeof(bool)
    || Engine("RimWorld.Frame").GetMethod("CompleteConstruction", [Engine("Verse.Pawn")])?.ReturnType != typeof(void)
    || Engine("RimWorld.Building_GravEngine").GetProperty("ValidSubstructureNoRegen") == null
    || Engine("Verse.WaterBody").GetField("cells") == null)
    throw new Exception("Unsupported engine API");
int prepared = 0;
foreach (string name in new[] { "GravshipGardenArea", "GardenConstructionScope", "Patch_ConnectedGardenCanConstruct",
    "Patch_ConnectedGardenCompleteConstruction", "PlaceWorker_OnlyOnSubstructure", "Patch_WaterBody_PopulationFactor",
    "Patch_WaterBody_MaxPopulation", "Patch_FinishProject_RefreshWaterBodies" })
foreach (var method in gg.GetType("GravshipGarden." + name, true)!
    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
{
    if (!method.ContainsGenericParameters) { RuntimeHelpers.PrepareMethod(method.MethodHandle); prepared++; }
}
Console.WriteLine($"PASS actual1.7 metadata/JIT: {prepared} GG scope/construction/fishing methods prepared; construction signatures, valid footprint and water-cell API confirmed.");
Console.WriteLine("No bootstrap, patch installation, game method, save or UI invoked.");
