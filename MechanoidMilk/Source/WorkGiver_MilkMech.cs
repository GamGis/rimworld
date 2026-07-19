using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechanoidMilk
{
    public class WorkGiver_MilkMech : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForGroup(ThingRequestGroup.Pawn);

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            return pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p.RaceProps.IsMechanoid
                    && MilkRegistry.IsMilkable(p.def)
                    && IsControlledMech(pawn, p)
                    && (!MechanoidMilkSettings.requireMotherhood
                        || !MechBabyCompat.IsMechBabyLoaded
                        || MechBabyCompat.HasMotherhood(p)));
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Pawn mech))
                return false;

            if (!mech.RaceProps.IsMechanoid)
                return false;

            if (mech.Dead || mech.Downed)
                return false;

            if (!MilkRegistry.IsMilkable(mech.def))
                return false;

            // Only mechanitors can milk, and the mech must be controlled by that mechanitor
            if (!IsControlledMech(pawn, mech))
                return false;

            MilkTracker tracker = MilkTracker.Get;
            if (tracker == null || !tracker.CanBeMilked(mech))
                return false;

            // === 메카노이드 아기 모드 호환: 임신/출산 경험 있는 메카만 ===
            if (MechBabyCompat.IsMechBabyLoaded
                && MechanoidMilkSettings.requireMotherhood
                && !MechBabyCompat.HasMotherhood(mech))
            {
                if (forced)
                {
                    JobFailReason.Is("MechMilk_NotAMotherYet".Translate());
                }
                return false;
            }

            if (!pawn.CanReserve(t, 1, -1, null, forced))
                return false;

            return true;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("MilkMechanoid"), t);
        }

        /// <summary>
        /// Check if the pawn is a mechanitor and the mech is controlled by that exact pawn.
        /// A controlled mech has an overseer (the mechanitor that controls it).
        /// </summary>
        private static bool IsControlledMech(Pawn worker, Pawn mech)
        {
            // Worker must be a mechanitor
            if (worker.mechanitor == null)
                return false;

            // Mech must be controlled by this exact worker, not merely by the same faction.
            Pawn overseer = mech.GetOverseer();
            if (overseer == null || overseer != worker)
                return false;

            // Must be same faction
            if (worker.Faction == null || mech.Faction == null)
                return false;
            if (worker.Faction != mech.Faction)
                return false;

            return true;
        }
    }
}
