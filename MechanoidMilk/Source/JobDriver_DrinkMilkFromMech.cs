using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechanoidMilk
{
    public class JobDriver_DrinkMilkFromMech : JobDriver
    {
        private const int DrinkingDuration = 400;
        private int forcedWaitJobLoadId = -1;

        private Pawn MechTarget => TargetThingA as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return MechTarget != null
                && MechMilkInteractionUtility.CanDrinkNow(pawn, MechTarget)
                && pawn.Reserve(MechTarget, job, 1, -1, null, errorOnFailed);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref forcedWaitJobLoadId, "forcedWaitJobLoadId", -1);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDowned(TargetIndex.A);
            this.FailOn(() => !MechMilkInteractionUtility.CanDrinkNow(pawn, MechTarget));
            AddFinishAction(delegate { CleanupForcedWait(); });

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil drinkToil = ToilMaker.MakeToil("DrinkMilkFromMech");
            drinkToil.defaultCompleteMode = ToilCompleteMode.Delay;
            drinkToil.defaultDuration = DrinkingDuration;
            drinkToil.WithProgressBarToilDelay(TargetIndex.A);
            drinkToil.handlingFacing = true;
            SoundDef drinkSound = DefDatabase<SoundDef>.GetNamedSilentFail("Ingest_Drink");
            if (drinkSound != null)
                drinkToil.PlaySustainerOrSound(drinkSound);
            drinkToil.initAction = delegate
            {
                pawn.pather.StopDead();
                pawn.rotationTracker.FaceTarget(MechTarget);

                if (MechTarget?.jobs != null && MechTarget.Spawned && !MechTarget.Dead)
                {
                    Job waitJob = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture);
                    waitJob.expiryInterval = DrinkingDuration + 60;
                    MechTarget.jobs.StartJob(
                        waitJob,
                        JobCondition.InterruptForced,
                        null,
                        false,
                        true,
                        null,
                        null,
                        false,
                        false);
                    forcedWaitJobLoadId = MechTarget.CurJob?.loadID ?? -1;
                    MechTarget.rotationTracker.FaceTarget(pawn);
                }
            };
            drinkToil.tickAction = delegate
            {
                if (MechTarget != null && MechTarget.Spawned && !MechTarget.Dead)
                    MechTarget.rotationTracker.FaceTarget(pawn);
            };
            yield return drinkToil;

            Toil finishToil = ToilMaker.MakeToil("FinishDirectMilkDrink");
            finishToil.defaultCompleteMode = ToilCompleteMode.Instant;
            finishToil.initAction = delegate
            {
                CleanupForcedWait();
                if (!MechMilkInteractionUtility.ApplyDirectDrink(pawn, MechTarget))
                    pawn.jobs.EndCurrentJob(JobCondition.Incompletable);
            };
            yield return finishToil;
        }

        private void CleanupForcedWait()
        {
            if (MechTarget != null
                && !MechTarget.Destroyed
                && MechTarget.jobs != null
                && MechTarget.CurJobDef == JobDefOf.Wait_MaintainPosture
                && MechTarget.CurJob != null
                && MechTarget.CurJob.loadID == forcedWaitJobLoadId)
            {
                MechTarget.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }

            forcedWaitJobLoadId = -1;
        }
    }
}
