using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    // 배터리를 들고 메이드노이드에게 가서 사용한다. TargetA=기체, TargetB=배터리.
    // ML 의 주입기 잡과 같은 구조로 맞췄다.
    public class JobDriver_UseMaidnoidBattery : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex BatteryInd = TargetIndex.B;

        private Pawn Mech => job.GetTarget(MechInd).Thing as Pawn;
        private Thing Battery => job.GetTarget(BatteryInd).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Battery, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(MechInd);
            this.FailOn(() => Mech == null || Mech.Dead);
            this.FailOn(() => Battery == null);

            // 도착했을 때 이미 다른 배터리로 가득 찼다면 소모하지 않고 끝낸다.
            this.FailOn(() => !MaidnoidRaceUtil.CanReceiveCharge(Mech));

            yield return Toils_Goto.GotoThing(BatteryInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(BatteryInd);
            yield return Toils_Haul.StartCarryThing(BatteryInd, false, true, false);
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            Toil apply = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            apply.initAction = delegate
            {
                Thing carried = pawn.carryTracker?.CarriedThing ?? Battery;
                Comp_MaidnoidBattery.Apply(carried, Mech);
            };
            yield return apply;
        }
    }
}
