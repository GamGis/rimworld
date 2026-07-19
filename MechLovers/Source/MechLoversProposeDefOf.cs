using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversProposeDefOf
    {
        public static JobDef MechLovers_Propose;
        public static SoundDef MechLovers_ProposeSong;

        static MechLoversProposeDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversProposeDefOf));
        }
    }
}
