using GravshipGarden;
using HarmonyLib;
using RimWorld;
using Verse;

new Harmony("test.gg.scope").PatchAll(typeof(GravshipGardenArea).Assembly);
var cell = new IntVec3(10, 10);
var next = new IntVec3(11, 10);
int assertions = 0;
var worker = new PlaceWorker_OnlyOnSubstructure();
var pawn = new Pawn();
foreach (int foundation in new[] { 0, 1, 2 })
foreach (int connection in new[] { 0, 1, 2 })
foreach (int roof in new[] { 0, 1, 2 })
foreach (bool player in new[] { false, true })
{
    var map = new Map();
    if (roof > 0) map.roofGrid.Roofs[cell] = new() { isThickRoof = roof == 2 };
    var engine = Engine(map, cell);
    map.terrainGrid.Foundations.Remove(cell);
    if (foundation > 0) map.terrainGrid.Foundations[cell] = new() { IsSubstructure = foundation == 2 };
    if (connection < 2) engine.ValidSubstructureNoRegen.Clear();
    if (connection > 0) engine.AllConnected.Add(cell);
    engine.Faction.IsPlayer = player;
    bool expected = foundation == 2 && connection == 2 && roof != 2 && player;
    Check(worker.AllowsPlacing(null, cell, default, map).Accepted == expected, "Placement matrix");
    var frame = MakeFrame(map, cell, "Soil");
    Check(GenConstruct.CanConstruct(frame, pawn, true, false, null) == expected, "Assigned construction matrix");
    frame.CompleteConstruction(pawn);
    Check(frame.Completions == (expected ? 1 : 0), "Completion matrix");
    Check(GravshipGardenArea.IsManagedWaterBody(Body(map, cell)) == expected, "Water matrix");
}
Check(!worker.AllowsPlacing(null, cell, default, null).Accepted, "Null map");
var validMap = new Map(); var core = Engine(validMap, cell, next);
var pond = Body(validMap, cell, next);
Check(GravshipGardenArea.IsManagedWaterBody(pond), "Valid pond");
core.ValidSubstructureNoRegen.Remove(next);
Check(!GravshipGardenArea.IsManagedWaterBody(pond), "One outside cell granted whole lake boost");
var second = Engine(validMap, next);
Check(!GravshipGardenArea.IsManagedWaterBody(pond), "Two different cores combined");
core.ValidSubstructureNoRegen.Add(next);
validMap.roofGrid.Roofs[next] = new() { isThickRoof = true };
Check(!GravshipGardenArea.IsManagedWaterBody(pond), "One mountain-roof cell");
validMap.roofGrid.Roofs.Clear();
core.ValidSubstructureNoRegen.Clear();
Check(!GravshipGardenArea.IsManagedWaterBody(pond), "Second incomplete core granted pond");
core.ValidSubstructureNoRegen.UnionWith(new[] { cell, next });
var pending = MakeFrame(validMap, cell, "WaterShallow");
Check(GenConstruct.CanConstruct(pending, pawn, true, true, null), "Valid forced construction");
core.ValidSubstructureNoRegen.Clear();
pending.CompleteConstruction(pawn);
Check(pending.Completions == 0 && pending.Spawned && !pending.Destroyed, "Pending frame not preserved after disconnect");
core.ValidSubstructureNoRegen.Add(cell);
pending.CompleteConstruction(pawn);
Check(pending.Completions == 1, "Reconnect did not resume");
var other = MakeFrame(new Map(), cell, "Concrete");
other.CompleteConstruction(pawn);
Check(other.Completions == 1 && GenConstruct.CanConstruct(other, pawn, true, false, null), "Unrelated terrain affected");
GenConstruct.BaseAllowed = false;
Check(!GenConstruct.CanConstruct(pending, pawn, true, false, null), "Overrode vanilla refusal");
GenConstruct.BaseAllowed = true;

var map2 = new Map(); Engine(map2, cell);
var one = Body(map2, cell);
one.cells.Clear();
Check(GravshipGardenArea.IsManagedWaterBody(one), "New one-cell initialization");
one.Size = 2;
Check(!GravshipGardenArea.IsManagedWaterBody(one), "Incomplete body accepted");
one.Size = 1; one.cells.Add(cell);
ModsConfig.OdysseyActive = false;
Check(!GravshipGardenArea.IsManagedWaterBody(one) && !worker.AllowsPlacing(null, cell, default, map2).Accepted, "Missing DLC");
ModsConfig.OdysseyActive = true;
ResearchFixture.Project.IsFinished = false;
Check(one.MaxPopulation == 20 && one.PopulationFactor == 0, "Bonus before research");
ResearchFixture.Project.IsFinished = true;
Check(one.PopulationFactor == .03f && one.MaxPopulation == 60, "Small closed-water bonus");
var natural = Body(new Map(), cell);
Check(natural.PopulationFactor == 0 && natural.MaxPopulation == 20, "Natural water boosted");
var largeNatural = Body(new Map(), Enumerable.Range(0, 100).Select(i => new IntVec3(i, 1)).ToArray());
Check(largeNatural.MaxPopulation == 40, "New-region natural capacity boosted");
core.ValidSubstructureNoRegen.UnionWith(new[] { cell, next });
Check(pond.MaxPopulation == 60, "Connected bonus missing");
core.ValidSubstructureNoRegen.Remove(next);
Check(pond.MaxPopulation == 20, "Disconnected/mixed capacity still boosted");
core.ValidSubstructureNoRegen.Add(next);
Check(pond.MaxPopulation == 60, "Reconnect bonus stale");
pond.Cache = 99; natural.Cache = 88;
validMap.waterBodyTracker.Bodies.Add(pond);
natural.map.waterBodyTracker.Bodies.Add(natural);
Find.Maps = new() { validMap, natural.map };
new ResearchManager().FinishProject(ResearchFixture.Project);
Check(pond.Cache == -1 && natural.Cache == 88, "Research refresh touched natural water");
pond.Population = 100;
core.ValidSubstructureNoRegen.Clear();
_ = pond.MaxPopulation;
Check(pond.Population == 100 && pending.Spawned, "Scope query deleted existing state");
Console.WriteLine($"PASS {assertions} assertions: placement/work/completion/water54-case matrix; valid versus mere connection; mountains/thin roofs; mixed/dual-core/incomplete bodies; initial single cell; pending job disconnect/reconnect; unrelated terrain/vanilla refusal; research/natural/new-region caps; dynamic footprint; no state deletion.");
Console.WriteLine("Actual GG helper, construction/fishing patches and actual Harmony, game-shaped fixture only. No real game/save invoked.");

void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
Building_GravEngine Engine(Map map, params IntVec3[] cells)
{
    var result = new Building_GravEngine { Map = map };
    result.ValidSubstructureNoRegen.UnionWith(cells);
    map.listerBuildings.allBuildingsColonist.Add(result);
    foreach (var c in cells) map.terrainGrid.Foundations[c] = new() { IsSubstructure = true };
    return result;
}
WaterBody Body(Map map, params IntVec3[] cells) => new() { map = map, rootCell = cells[0], cells = cells.ToHashSet(), Size = cells.Length };
Frame MakeFrame(Map map, IntVec3 cell, string terrain) => new() { Map = map, Position = cell, def = new() { entityDefToBuild = new TerrainDef { defName = terrain } } };
