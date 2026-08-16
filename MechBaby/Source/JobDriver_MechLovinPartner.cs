using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechBaby
{
    // ============================================================
    //  메카 측 팔로워 잡: 침대 옆 슬롯으로 와서 인간을 바라보며 하트.
    //  인간이 사랑 잡(MechBaby_LovinWithMech)을 그만두면 FailOn으로 함께 종료.
    //  (바닐라 lovin'의 상호 FailOn 동기화와 동일한 원리)
    //  TargetA = 인간 파트너, TargetB = 더블 침대
    // ============================================================
    public class JobDriver_MechLovinPartner : JobDriver
    {
        private const TargetIndex PartnerInd = TargetIndex.A;
        private const TargetIndex BedInd = TargetIndex.B;
        private const int TicksBetweenHearts = 100;

        private Pawn Partner => (Pawn)job.targetA.Thing;
        private Building_Bed Bed => (Building_Bed)job.targetB.Thing;

        // 인간 리드 잡의 JobDef. defName "MechBaby_LovinWithMech"는 ThoughtDef와도
        // 이름이 겹쳐 MechBabyDefOf 필드가 ThoughtDef로 잡힘 → DefDatabase로 직접 조회·캐시.
        private static JobDef leadJobDef;
        private static JobDef LeadJobDef =>
            leadJobDef ?? (leadJobDef = DefDatabase<JobDef>.GetNamed("MechBaby_LovinWithMech"));

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(PartnerInd);
            this.FailOnDespawnedNullOrForbidden(BedInd);
            // 인간이 사랑 잡을 그만두면 메카도 종료
            this.FailOn(() => Partner.CurJob == null
                || Partner.CurJob.def != LeadJobDef);

            // 침대 옆 슬롯(1번)으로 이동.
            //
            // 뒤쪽 칸을 쓰는 것은 MechLovers 충전 침대와 맞춘 약속이다.
            // 그쪽 `Building_ChargingBed.FreeSlotFor` 도 뒤쪽 칸부터 고른다.
            // 한쪽만 바꾸면 같은 침대인데 충전할 때와 사랑을 나눌 때 눕는 자리가 달라진다.
            // 실제로 그 증상이 났었다. 여기를 고칠 일이 생기면 그쪽도 함께 본다.
            Toil go = ToilMaker.MakeToil("MechGotoSlot");
            go.initAction = delegate
            {
                IntVec3 cell = Bed.GetSleepingSlotPos(1);
                pawn.pather.StartPath(cell, PathEndMode.OnCell);
            };
            go.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            yield return go;

            // 인간 바라보며 대기 + 하트
            Toil wait = ToilMaker.MakeToil("MechLovinWait");
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.handlingFacing = true;
            wait.tickAction = delegate
            {
                if (Partner != null) pawn.rotationTracker.FaceTarget(Partner);
                if (pawn.IsHashIntervalTick(TicksBetweenHearts) && pawn.Spawned)
                    FleckMaker.ThrowMetaIcon(pawn.Position, pawn.Map, FleckDefOf.Heart, 0.42f);
            };
            yield return wait;
        }
    }
}
