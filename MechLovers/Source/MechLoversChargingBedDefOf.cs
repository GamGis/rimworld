using RimWorld;
using Verse;

namespace MechLovers
{
    [DefOf]
    public static class MechLoversChargingBedDefOf
    {
        public static JobDef MechLovers_MechChargeInBed;

        public static ThingDef MechLovers_Mote_ChargingBed;

        static MechLoversChargingBedDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversChargingBedDefOf));
        }
    }
}
