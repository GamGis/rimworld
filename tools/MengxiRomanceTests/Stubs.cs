using System.Runtime.CompilerServices;
namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public static class ModsConfig { public static bool Active,IdeologyActive=true; public static bool IsActive(string s)=>Active; }
    public static class Log { public static List<string> Messages=new(),Warnings=new(); public static void Message(string s)=>Messages.Add(s); public static void Warning(string s)=>Warnings.Add(s); }
    public class Ideo { public int MaleMax=1,FemaleMax=1; }
    public class Pawn
    {
        public Ideo Ideo=new(); public RimWorld.Relations relations=new();
        public bool Female,SoulLinked,ReadError,NativeBlocked=true;
        public object LinkObject=new(); public int Age=25;
        public List<RimWorld.Relation> GetLoveRelations(bool includeDead=false)
            =>relations.Partners.Where(r=>includeDead || !r.Dead).ToList();
        public RimWorld.HistoryEventDef GetHistoryEventLoveRelationCount()=>new(Math.Max(1,GetLoveRelations().Count));
        public RimWorld.HistoryEventDef GetHistoryEventForLoveRelationCountPlusOne()=>new(GetLoveRelations().Count+1);
        public Pawn Named(string key)=>this;
    }
}
namespace RimWorld
{
    public class Relation { public Verse.Pawn Other; public bool Dead; public string Kind="Lover"; }
    public class Relations { public List<Relation> Partners=new(); }
    public class HistoryEventDef { public int Count; public HistoryEventDef(int count)=>Count=count; }
    public static class HistoryEventDefOf { public static HistoryEventDef GotMarried_SpouseCount_Two=new(2); }
    public static class HistoryEventArgsNames { public const string Doer="doer"; }
    public readonly struct HistoryEvent
    {
        readonly HistoryEventDef def; readonly Verse.Pawn pawn;
        public static int Queries;
        public HistoryEvent(HistoryEventDef d,Verse.Pawn p){def=d;pawn=p;}
        public bool DoerWillingToDo(){Queries++;if(pawn.ReadError)throw new Exception("fixture policy read");return def.Count<=(pawn.Female?pawn.Ideo.FemaleMax:pawn.Ideo.MaleMax);}
    }
    public static class LovePartnerRelationUtility
    {
        public static bool LovePartnerRelationExists(Verse.Pawn a,Verse.Pawn b)
            =>a.relations?.Partners.Any(r=>r.Other==b && !r.Dead)==true;
    }
}
namespace MengxiMagic
{
    public static class MengxiUtility
    {
        public static bool Throw;
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool IsBlockedPureLoveRomance(Verse.Pawn a,Verse.Pawn b)=>a?.NativeBlocked==true && b!=null && a!=b;
        public static bool IsPureLoveLinked(Verse.Pawn p)=>Throw?throw new Exception("fixture optional read"):p.SoulLinked;
    }
}
