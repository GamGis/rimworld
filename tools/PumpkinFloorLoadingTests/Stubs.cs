using System.Runtime.CompilerServices;
namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public static class ModsConfig { public static HashSet<string> Active = new(); public static bool IsActive(string id)=>Active.Contains(id); }
    public static class Log { public static List<string> Messages=new(),Warnings=new(); public static void Message(string s)=>Messages.Add(s); public static void Warning(string s)=>Warnings.Add(s); }
    public class Thing { public int Floor; public bool Flying, Pawn; }
    public class Building : Thing { public bool Spawned, Refunded, Stair; public int SpawnFloor=-1,RefundFloor=-1; public Action During; public Exception Error; }
    public class Map { public int Context; public Dictionary<int,List<Thing>> Grids=new(); public List<Thing> Read()=>Grids.TryGetValue(Context,out var v)?v:[]; }
    public static class GenSpawn
    {
        public static int NativeCalls;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void SpawnBuildingAsPossible(Building building,Map map,bool respawningAfterLoad=false)
        { NativeCalls++; building.Spawned=true; building.SpawnFloor=map.Context; }
    }
}
namespace LogicalFloors
{
    public static class Floors { public static int Of(Verse.Thing t)=>t.Floor; }
    public sealed class FloorScope : IDisposable
    {
        private Verse.Map map; private int previous; public static int Active;
        public FloorScope(Verse.Map m,int f){map=m;previous=m.Context;m.Context=f;Active++;}
        public void Dispose(){ if(map==null) throw new Exception("double dispose"); map.Context=previous;map=null;Active--; }
    }
    public static class BuildingLoadScope
    {
        public static int Entries,Queued;
        public static Exception BeforeError,AfterError;
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool Prefix(Verse.Building building,Verse.Map map,bool respawningAfterLoad,out FloorScope __state)
        {
            __state=null; Entries++; if(BeforeError!=null) throw BeforeError;
            __state=new FloorScope(map,building.Floor);
            if(AfterError!=null) throw AfterError;
            if(respawningAfterLoad && building.Stair && map.Read().Count>0){Queued++;return false;}
            return true;
        }
        public static void Postfix(FloorScope __state)=>__state?.Dispose();
    }
}
namespace PumpkinLib.Flight
{
    public static class PumpkinFlightPatch_SpawnBuilding
    {
        public static int Bodies;
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool Prefix(Verse.Building building,Verse.Map map,bool respawningAfterLoad=false)
        {
            Bodies++; if(!respawningAfterLoad) return true;
            building.During?.Invoke(); if(building.Error!=null) throw building.Error;
            foreach(var thing in map.Read())
                if(!thing.Pawn || !thing.Flying){building.Refunded=true;building.RefundFloor=map.Context;return false;}
            building.Spawned=true;building.SpawnFloor=building.Floor;return false;
        }
    }
}
