using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversChargingBedDefOf
    {
        public static JobDef MechLovers_MechChargeInBed;

        static MechLoversChargingBedDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversChargingBedDefOf));
        }
    }
}
