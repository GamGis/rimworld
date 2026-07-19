using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace MechBaby
{
    // Compatibility only: saves made during the short-lived MedicalHold experiment
    // can resolve the old JobDef, then immediately return the mech to normal AI.
    public class JobDriver_MechMedicalHoldLegacy : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil finish = ToilMaker.MakeToil("FinishLegacyMedicalHold");
            finish.initAction = delegate
            {
                pawn.jobs.EndCurrentJob(JobCondition.Succeeded);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
