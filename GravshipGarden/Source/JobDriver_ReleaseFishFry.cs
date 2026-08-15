using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace GravshipGarden
{
    // 치어를 들고 물가로 가서 방류한다.
    //
    // 대상 A 는 치어 꾸러미, 대상 B 는 방류할 물 칸이다.
    // 물 칸 위에 설 수는 없으므로 `PathEndMode.Touch` 로 물가까지만 간다.
    public class JobDriver_ReleaseFishFry : JobDriver
    {
        private const int ReleaseTicks = 240;

        private Thing Fry => job.GetTarget(TargetIndex.A).Thing;

        private IntVec3 WaterCell => job.GetTarget(TargetIndex.B).Cell;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !FishFryUtility.CanReleaseAt(WaterCell, base.Map).Accepted);

            // 디스폰 검사는 집으러 가는 동안에만 유효하다. StartCarryThing 뒤에는
            // 같은 치어가 정상적으로 운반 컨테이너에 들어가 디스폰되므로 전역 실패 조건을 걸면 안 된다.
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);

            yield return Toils_Haul.StartCarryThing(TargetIndex.A);

            Toil gotoWater = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            gotoWater.FailOn(() => pawn.carryTracker?.CarriedThing == null);
            yield return gotoWater;

            Toil release = Toils_General.Wait(ReleaseTicks);
            release.WithProgressBarToilDelay(TargetIndex.B);
            release.FailOnCannotTouch(TargetIndex.B, PathEndMode.Touch);
            release.FailOn(() => pawn.carryTracker?.CarriedThing == null);
            yield return release;

            Toil finish = ToilMaker.MakeToil("ReleaseFishFry");
            finish.initAction = delegate
            {
                if (!FishFryUtility.Release(WaterCell, base.Map))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                // 한 꾸러미만 소비한다. 나머지는 손에 남지 않게 내려놓는다.
                Thing carried = pawn.carryTracker?.CarriedThing;
                if (carried != null)
                {
                    carried.SplitOff(1).Destroy();

                    if (pawn.carryTracker.CarriedThing != null)
                    {
                        pawn.carryTracker.TryDropCarriedThing(
                            pawn.Position, ThingPlaceMode.Near, out Thing _);
                    }
                }
                else
                {
                    Fry?.SplitOff(1)?.Destroy();
                }

                Messages.Message(
                    "GG_FishFry_Released".Translate(),
                    new TargetInfo(WaterCell, base.Map),
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
