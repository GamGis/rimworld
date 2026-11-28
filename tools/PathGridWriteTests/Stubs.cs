using System.Runtime.CompilerServices;
namespace Verse {
    [AttributeUsage(AttributeTargets.Class)]public class StaticConstructorOnStartup:Attribute{}
    public static class ModsConfig{public static bool Active;public static bool IsActive(string id)=>Active;}
    public static class Find{public static TickManager TickManager=new();}
    public class TickManager{public int TicksGame=500;}
    public static class Log{public static List<string> Messages=new(),Warnings=new();public static bool Throw;
        public static void Message(string value){if(Throw)throw new Exception("log fault");Messages.Add(value);}
        public static void Warning(string value)=>Warnings.Add(value);}
    public enum Traversability{Standable,Impassable}
    public class ThingDef{public string defName="Wall";public Traversability passability=Traversability.Impassable;}
    public class Thing{public string ThingID="wall";public ThingDef def=new();public IntVec3 Position;public bool Spawned=true;public int Floor;}
    public class Building:Thing{}
    public readonly record struct IntVec3(int x,int y=0,int z=0){public bool InBounds(Map map)=>x>=0&&x<16&&z>=0&&z<16;}
    public class CellIndices{public int CellToIndex(IntVec3 c)=>c.x+c.z*16;}
    public class Map{public static int Next;public int uniqueID=++Next;public CellIndices cellIndices=new();public Dictionary<int,PathLayer> Layers=new();public int Context;public bool ReadError;}
    public class PathLayer{public Verse.AI.Pathing pathing;public EdificeGrid edificeGrid=new();public ThingGrid thingGrid=new();}
    public class EdificeGrid{public Dictionary<IntVec3,Building> Cells=new();public Building this[IntVec3 cell]=>Cells.GetValueOrDefault(cell);}
    public class ThingGrid{public Dictionary<IntVec3,List<Thing>> Cells=new();public List<Thing> ThingsListAt(IntVec3 c)=>Cells.TryGetValue(c,out var list)?list:[];}
}
namespace RimWorld{public class Building_Door:Verse.Building{}}
namespace Verse.AI{
    public class PathGridDef{public string defName="Normal";}
    public class Buffer{public bool IsCreated{get;set;}=true;public int[] Items=new int[256];public int Length=>Items.Length;public int this[int i]{get=>Items[i];set=>Items[i]=value;}}
    public class Pathing{public PathingContext Normal;}
    public class PathingContext{public PathGrid pathGrid;}
    public class PathGrid{
        public readonly Verse.Map map;public PathGridDef def=new();public Buffer Grid_Unsafe{get;}=new();
        public bool Dirty;public HashSet<Verse.IntVec3> DirtyCells=new();public Exception BeforeError,AfterError;public Action DuringCalculation;
        public int Calls,Calculations;public int? Forced;
        public PathGrid(Verse.Map map){this.map=map;}
        [MethodImpl(MethodImplOptions.NoInlining)]public virtual int CalculatedCostAt(Verse.IntVec3 c,bool perceivedStatic,Verse.IntVec3 previous,int? baseOverride=null){
            Calculations++;DuringCalculation?.Invoke();
            return Forced??(map.Layers[map.Context].thingGrid.ThingsListAt(c).Any(t=>t.def.passability==Verse.Traversability.Impassable)?10000:30);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]public void RecalculatePerceivedPathCostAt(Verse.IntVec3 c,ref bool notified){
            if(!c.InBounds(map))return;if(Dirty){DirtyCells.Add(c);return;}
            if(!notified){if(RecalcuateCellDirect(c))notified=true;}
            else{Calls++;if(BeforeError!=null)throw BeforeError;Grid_Unsafe[map.cellIndices.CellToIndex(c)]=CalculatedCostAt(c,true,default);if(AfterError!=null)throw AfterError;}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]private bool RecalcuateCellDirect(Verse.IntVec3 c){
            Calls++;if(BeforeError!=null)throw BeforeError;int index=map.cellIndices.CellToIndex(c),old=Grid_Unsafe[index];
            Grid_Unsafe[index]=CalculatedCostAt(c,true,default);if(AfterError!=null)throw AfterError;return (old<10000)!=(Grid_Unsafe[index]<10000);
        }
        public void ReEnableIncrementalDirtying(){Dirty=false;foreach(var c in DirtyCells)RecalcuateCellDirect(c);DirtyCells.Clear();}
    }
}
namespace LogicalFloors{
    public static class Floors{public static readonly IReadOnlyList<int> Made=new[]{0,1,7};public static int Of(Verse.Thing thing)=>thing.Floor;}
    public static class FloorContext{public static int At(Verse.Map map)=>map.ReadError?throw new Exception("optional reader fault"):map.Context;}
    public static class FloorNavigation{public static T Manager<T>(Verse.Map map,int floor,string field)where T:class{
        if(!map.Layers.TryGetValue(floor,out var layer))return null;
        return (field switch{"pathing"=>(object)layer.pathing,"edificeGrid"=>layer.edificeGrid,"thingGrid"=>layer.thingGrid,_=>null})as T;
    }}
}
