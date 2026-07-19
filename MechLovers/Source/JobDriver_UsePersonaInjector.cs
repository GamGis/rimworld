using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 인격 주입기를 들고 메카에게 가서 사용. TargetA=메카, TargetB=주입기.
    public class JobDriver_UsePersonaInjector : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex InjInd = TargetIndex.B;

        private Pawn Mech => job.GetTarget(MechInd).Thing as Pawn;
        private Thing Inj => job.GetTarget(InjInd).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Inj, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(MechInd);
            this.FailOn(() => Mech == null || Mech.Dead);
            this.FailOn(() => Inj == null);
            this.FailOn(() => !MechLoversInjectorUtil.CanApply(Inj, Mech));

            yield return Toils_Goto.GotoThing(InjInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(InjInd);
            yield return Toils_Haul.StartCarryThing(InjInd, false, false, false);
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            Toil apply = new Toil();
            apply.initAction = delegate { MechLoversInjectorUtil.Apply(pawn, Mech); };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
