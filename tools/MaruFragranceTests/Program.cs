using HarmonyLib;
using MaruFragrance;
using RimWorld;
using SpeciesDiversity;
using Verse;

var getter = AccessTools.DeclaredPropertyGetter(typeof(Thought_Situational_fragranceMaru), "CurStageIndex");
const string owner = "GG.SpeciesDiversity.MaruFragranceCompatibility";
ModsConfig.MaruActive = false;
MaruFragranceCompatibility.Install();
Check(Harmony.GetPatchInfo(getter) == null, "Absent mod was patched");
ModsConfig.MaruActive = true;
ModsConfig.BiotechActive = false;
MaruFragranceCompatibility.Install();
Check(Harmony.GetPatchInfo(getter) == null, "Absent DLC was patched");
ModsConfig.BiotechActive = true;

int reproduced = 0;
foreach (var pawn in new[] { new Pawn(), new Pawn { Map = MakeMap(new Pawn()) } })
{
    try { _ = new Thought_Situational_fragranceMaru { pawn = pawn }.CurStageIndex; }
    catch (NullReferenceException) { reproduced++; }
}
Check(reproduced == 2, "Original missing-map/genes failures not reproduced");
var before = NormalCases();
var original = PatchProcessor.GetOriginalInstructions(getter);
var opcodes = original.Select(i => (i.opcode, i.operand)).ToArray();
var transformed = MaruFragranceCompatibility.Transpiler(original).ToList();
Check(transformed.Count == original.Count, "Instruction count changed");
Check(original.Select(i => (i.opcode, i.operand)).SequenceEqual(opcodes), "Original instructions mutated");
int changed = original.Zip(transformed).Count(pair => pair.First.opcode != pair.Second.opcode || !Equals(pair.First.operand, pair.Second.operand));
Check(changed == 5, "Expected only five nullable-access instruction edits");
Reject(Array.Empty<CodeInstruction>());
Reject(original.Concat(original));
var branchIntoMapRead = original.Select(i => new CodeInstruction(i)).ToList();
int mapCall = branchIntoMapRead.FindIndex(i => i.Calls(AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Map))));
var labelGenerator = new System.Reflection.Emit.DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator();
branchIntoMapRead[mapCall + 1].labels.Add(labelGenerator.DefineLabel());
Reject(branchIntoMapRead);
var exceptionalMapRead = original.Select(i => new CodeInstruction(i)).ToList();
exceptionalMapRead[mapCall].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
Reject(exceptionalMapRead);
MaruFragranceCompatibility.Install();
MaruFragranceCompatibility.Install();
Check(Log.Warnings.Count == 0, string.Join("\n", Log.Warnings));
Check(Harmony.GetPatchInfo(getter)?.Transpilers.Count(p => p.owner == owner) == 1, "Duplicate patch");
Check(before.SequenceEqual(NormalCases()), "Normal stages or cache timing changed");

var invalid = new Pawn[]
{
    null, new(), new() { Map = new Map { mapPawns = null } },
    new() { Map = new Map { mapPawns = new MapPawns { FreeColonistsAndPrisonersSpawned = null } } },
    new() { Map = MakeMap(new Pawn()) }, new() { Map = MakeMap(null, new Pawn()) }
};
foreach (var pawn in invalid)
{
    GenTicks.TicksGame = 0;
    var thought = new Thought_Situational_fragranceMaru { pawn = pawn };
    foreach (int tick in new[] { 0, 1, 1999, 2000, 4000 })
    {
        GenTicks.TicksGame = tick;
        Check(thought.CurStageIndex == 0, "Missing data granted active stage");
    }
}
var fragrant = new Pawn { genes = new Pawn_GeneTracker { Active = true } };
GenTicks.TicksGame = 0;
Check(new Thought_Situational_fragranceMaru { pawn = new Pawn { Map = MakeMap(null, new Pawn(), fragrant) } }.CurStageIndex == 1,
    "Invalid candidate prevented valid fragrance");
GenTicks.TicksGame = 0;
var traveling = new Thought_Situational_fragranceMaru { pawn = new Pawn() };
Check(traveling.CurStageIndex == 0, "Off-map stage not inactive");
traveling.pawn.Map = MakeMap(fragrant);
GenTicks.TicksGame = 1999;
Check(traveling.CurStageIndex == 0, "Original cache interval bypassed");
GenTicks.TicksGame = 2000;
Check(traveling.CurStageIndex == 1, "Missing-data result permanently cached");
FragranceDefOf.MR_bodyodor_fragrance = null;
GenTicks.TicksGame = 4000;
Check(traveling.CurStageIndex == 0, "Missing GeneDef was not safe");
Console.WriteLine($"PASS: original map/genes failures reproduced; {before.Count} normal stage/cache/read-count observations identical; 30 missing-data reads; mixed candidates; off-map recovery; missing gene; absent mod/DLC; idempotency; unknown/duplicate/branch-entry/EH IL rejected; exactly5 instruction edits.");
Console.WriteLine("Actual RN source and Harmony, fixture game model only. Real DLL shape is checked separately; no game/save started.");

static List<int> NormalCases()
{
    var observations = new List<int>();
    for (int size = 0; size <= 8; size++)
    for (int activeIndex = -1; activeIndex < size; activeIndex++)
    {
        var candidates = Enumerable.Range(0, size).Select(i => new Pawn { genes = new Pawn_GeneTracker { Active = i == activeIndex } }).ToArray();
        var thought = new Thought_Situational_fragranceMaru { pawn = new Pawn { Map = MakeMap(candidates) } };
        foreach (int tick in new[] { 0, 10, 1999, 2000, 2010, 3999, 4000 })
        {
            GenTicks.TicksGame = tick;
            observations.Add(thought.CurStageIndex);
            observations.Add(candidates.Sum(p => p.genes.Reads));
            if (tick == 10) foreach (var candidate in candidates) candidate.genes.Active = !candidate.genes.Active;
        }
    }
    return observations;
}
static Map MakeMap(params Pawn[] pawns) => new() { mapPawns = new MapPawns { FreeColonistsAndPrisonersSpawned = pawns.ToList() } };
static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static void Reject(IEnumerable<CodeInstruction> code)
{
    bool rejected = false;
    try { _ = MaruFragranceCompatibility.Transpiler(code).ToList(); }
    catch (NotSupportedException) { rejected = true; }
    Check(rejected, "Unknown IL accepted");
}
