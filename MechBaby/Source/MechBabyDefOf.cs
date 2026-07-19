using RimWorld;
using Verse;
using Verse.AI;

namespace MechBaby
{
    [DefOf]
    public static class MechBabyDefOf
    {
        public static HediffDef MechBaby_Ovulation;
        public static HediffDef MechBaby_Gestation;
        public static HediffDef MechBaby_WombInstalled;
        public static ThingDef MechBaby_HumanSperm;
        public static ThingDef MechBaby_ArtificialWombItem;

        public static ThoughtDef MechBaby_BirthedByMyMech_Mechanitor;
        public static ThoughtDef MechBaby_BirthedByMech_Colonist;
        public static ThoughtDef MechBaby_LovinWithMech;

        // 메카 측 사랑 팔로워 잡
        public static JobDef MechBaby_MechLovinPartner;

        static MechBabyDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechBabyDefOf));
        }
    }
}
