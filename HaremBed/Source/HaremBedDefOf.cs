using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed
{
    [DefOf]
    public static class HaremBedDefOf
    {
        public static JobDef HaremBed_JoinPile;
        public static JobDef HaremBed_GroupLovinParticipant;

        static HaremBedDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(HaremBedDefOf));
        }
    }
}
