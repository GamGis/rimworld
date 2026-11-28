using System.Runtime.CompilerServices;
namespace UnityEngine { public static class Mathf { public static int Max(int a, int b) => Math.Max(a, b); } }
namespace Verse
{
    public readonly record struct IntVec3(int x, int z)
    {
        public bool InBounds(Map map) => map != null && x >= 0 && z >= 0 && x < 1000 && z < 1000;
    }
    public struct Rot4 { }
    public class BuildableDef { public string defName; }
    public class TerrainDef : BuildableDef { public bool IsSubstructure; }
    public class ThingDef { public BuildableDef entityDefToBuild; }
    public class Faction { public bool IsPlayer; }
    public class Thing
    {
        public Map Map;
        public IntVec3 Position;
        public ThingDef def;
        public bool Spawned = true, Destroyed;
        public Faction Faction = new() { IsPlayer = true };
    }
    public class Pawn : Thing { }
    public class Building : Thing { }
    public class JobDef { }
    public readonly struct AcceptanceReport
    {
        public bool Accepted { get; }
        public string Reason { get; }
        public AcceptanceReport(string reason) { Accepted = false; Reason = reason; }
        private AcceptanceReport(bool value) { Accepted = value; Reason = ""; }
        public static implicit operator AcceptanceReport(bool value) => new(value);
    }
    public class PlaceWorker
    {
        public virtual AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null) => true;
    }
    public class RoofDef { public bool isThickRoof; }
    public class RoofGrid
    {
        public readonly Dictionary<IntVec3, RoofDef> Roofs = new();
        public RoofDef RoofAt(IntVec3 cell) => Roofs.GetValueOrDefault(cell);
    }
    public class TerrainGrid
    {
        public readonly Dictionary<IntVec3, TerrainDef> Foundations = new();
        public TerrainDef FoundationAt(IntVec3 cell) => Foundations.GetValueOrDefault(cell);
    }
    public class ListerBuildings { public readonly List<Building> allBuildingsColonist = new(); }
    public class Map
    {
        public TerrainGrid terrainGrid = new();
        public RoofGrid roofGrid = new();
        public ListerBuildings listerBuildings = new();
        public RimWorld.WaterBodyTracker waterBodyTracker = new();
    }
    public static class ModsConfig { public static bool OdysseyActive = true; }
    public static class Translator { public static string Translate(this string key) => key; }
    public static class Find { public static List<Map> Maps = new(); }
    public class ResearchProjectDef { public string defName; public bool IsFinished; }
    public static class ResearchFixture { public static readonly ResearchProjectDef Project = new() { defName = "GG_ClosedWaterEcology" }; }
    public static class DefDatabase<T>
    {
        public static T GetNamedSilentFail(string name) => (T)(object)ResearchFixture.Project;
    }
    public enum WaterBodyType { None, Freshwater, Saltwater }
    public class WaterBody
    {
        public Map map;
        public IntVec3 rootCell;
        public WaterBodyType waterBodyType = WaterBodyType.Freshwater;
        public HashSet<IntVec3> cells = new();
        public int Size { get; set; }
        private float cachedPopulationFactor = -1;
        public float Cache { get => cachedPopulationFactor; set => cachedPopulationFactor = value; }
        public float Population = 10;
        public float PopulationFactor
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get { if (cachedPopulationFactor < 0) cachedPopulationFactor = RimWorld.FishingUtility.FishPopulationFactorPerBodySizeCurve.Evaluate(Size); return cachedPopulationFactor; }
        }
        public float MaxPopulation
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => Math.Max(1000 * PopulationFactor, 20);
        }
    }
}
namespace Verse.AI { public static class JobFailReason { public static string Last; public static void Is(string reason) => Last = reason; } }
namespace RimWorld
{
    public class Building_GravEngine : Verse.Building
    {
        public HashSet<Verse.IntVec3> ValidSubstructureNoRegen = new();
        public HashSet<Verse.IntVec3> AllConnected = new();
    }
    public class Blueprint : Verse.Thing { }
    public class Frame : Verse.Thing
    {
        public int Completions;
        [MethodImpl(MethodImplOptions.NoInlining)] public void CompleteConstruction(Verse.Pawn worker) { Completions++; }
    }
    public static class GenConstruct
    {
        public static bool BaseAllowed = true;
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool CanConstruct(Verse.Thing t, Verse.Pawn p, bool checkSkills, bool forced, Verse.JobDef jobForReservation) => BaseAllowed;
    }
    public class Curve { public float Evaluate(int size) => size < 75 ? 0 : size / 2500f; }
    public static class FishingUtility { public static readonly Curve FishPopulationFactorPerBodySizeCurve = new(); }
    public class WaterBodyTracker { public List<Verse.WaterBody> Bodies = new(); }
    public class ResearchManager
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public void FinishProject(Verse.ResearchProjectDef proj) { proj.IsFinished = true; }
    }
}
namespace GravshipGarden
{
    public static class Patch_GravshipSoilUnderGrid
    {
        public static readonly HashSet<string> OurTerrains = new() { "Soil", "SoilRich", "WaterShallow", "HotSpring" };
    }
}
