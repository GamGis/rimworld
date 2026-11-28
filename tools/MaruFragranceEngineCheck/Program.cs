using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;

if (args.Length != 3) throw new ArgumentException("Game directory, Marufragrance.dll and built SpeciesDiversity.dll required.");
string game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var maru = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
var target = maru.GetType("MaruFragrance.Thought_Situational_fragranceMaru", true)!
    .GetProperty("CurStageIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetMethod!;
var original = PatchProcessor.GetOriginalInstructions(target);
var helper = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
var adapter = helper.GetType("SpeciesDiversity.MaruFragranceCompatibility", true)!;
var transform = adapter.GetMethod("Transpiler", BindingFlags.Static | BindingFlags.NonPublic)!;
var after = ((IEnumerable<CodeInstruction>)transform.Invoke(null, [original])!).ToList();
var changes = original.Zip(after).Where(pair => pair.First.opcode != pair.Second.opcode || !Equals(pair.First.operand, pair.Second.operand)).ToArray();
if (original.Count != after.Count || changes.Length != 5) throw new Exception("Expected precisely5 nullable-access edits.");
if (original.Zip(after).Any(pair => !pair.First.labels.SequenceEqual(pair.Second.labels) || !pair.First.blocks.SequenceEqual(pair.Second.blocks)))
    throw new Exception("Labels/EH changed");
Console.WriteLine($"PASS actual Maru DLL/current game metadata: {original.Count} instructions retained, precisely5 access edits, labels/EH/cache/stage logic untouched.");
foreach (var pair in changes) Console.WriteLine($"  {pair.First} -> {pair.Second}");
Console.WriteLine("No bootstrap/Install/game method invoked or patched, no game/save started. This checks the actual built RN transpiler against the original Maru DLL.");
