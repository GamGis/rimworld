using RimWorld;
using Verse;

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

        static MechBabyDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechBabyDefOf));
        }
    }
}
