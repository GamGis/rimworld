using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 주인이 제단(TargetA)으로 가서 의식을 진행하고, 완료 시 기버를 재소환한다.
    /// ※ Toil API(Toils_Goto / Toils_General.Wait / WithProgressBarToilDelay / ToilMaker)는
    ///   비교적 안정적이지만 버전 확인 권장.
    /// </summary>
    public class JobDriver_OfferKeepsakeAtAltar : JobDriver
    {
        private const int RitualTicks = 600;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil ritual = Toils_General.Wait(RitualTicks, TargetIndex.None);
            ritual.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            ritual.WithProgressBarToilDelay(TargetIndex.A);
            ritual.defaultCompleteMode = ToilCompleteMode.Delay;
            yield return ritual;

            Toil finish = ToilMaker.MakeToil();
            finish.initAction = delegate
            {
                Building altar = job.GetTarget(TargetIndex.A).Thing as Building;
                GiverAltarRitual.Perform(altar, pawn);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
