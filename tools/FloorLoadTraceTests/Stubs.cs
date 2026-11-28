using System.Runtime.CompilerServices;
namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public static class ModsConfig { public static bool Active; public static bool IsActive(string id) => Active; }
    public static class Log
    {
        public static List<string> Messages = new(), Warnings = new();
        public static bool Throw;
        public static void Message(string s) { if(Throw) throw new Exception("logger"); Messages.Add(s); }
        public static void Warning(string s) { if(Throw) throw new Exception("logger"); Warnings.Add(s); }
    }
    public struct IntVec3 { public int x; public override string ToString() => "(" + x + ",0,0)"; }
    public struct CellRect { }
    public class BuildableDef { public string defName; }
    public class Thing
    {
        public string ThingID;
        public BuildableDef def = new();
        public IntVec3 Position;
        public bool Spawned, Destroyed;
        public int Floor;
        public bool FailRead;
    }
    public class Building : Thing { public bool Refunded; public Action DuringSpawn; }
    public class Map
    {
        public int uniqueID, Context;
        public List<Thing> Grid = new();
        public Action Load;
        [MethodImpl(MethodImplOptions.NoInlining)] public void FinalizeLoading() => Load?.Invoke();
    }
    public static class GridsUtility
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static List<Thing> GetThingList(IntVec3 cell, Map map) => map.Grid;
    }
    public static class GenSpawn
    {
        public static int Calls, RefundCalls;
        public static Exception NativeError;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SpawnBuildingAsPossible(Building building, Map map, bool respawningAfterLoad = false)
        {
            Calls++;
            building.DuringSpawn?.Invoke();
            foreach(var item in GridsUtility.GetThingList(building.Position, map))
                if (SpawningWipes(building.def, item.def, false)) { Refund(building,map,new CellRect(),false,false); return; }
            building.Spawned = true;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool SpawningWipes(BuildableDef a, BuildableDef b, bool ignoreDestroyable = false) => b.defName == "wall";
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Refund(Thing thing, Map map, CellRect avoid, bool forbid = false, bool replace = false)
        {
            RefundCalls++;
            if (NativeError != null) throw NativeError;
            ((Building)thing).Refunded = true;
        }
    }
}
namespace LogicalFloors
{
    public static class Floors { public static int Of(Verse.Thing t) => t.FailRead ? throw new Exception("floor observer") : t.Floor; }
    public static class FloorContext { public static int At(Verse.Map m) => m.Context; }
}
