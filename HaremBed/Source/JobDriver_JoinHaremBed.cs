using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed
{
    // 하렘침대 더미 합류 잡.
    //  - 예약을 '슬롯 수'가 아니라 '하렘 용량'으로 잡아 여러 명이 한 침대 공유.
    //  - 실제 취침은 바닐라 Toils_LayDown.LayDown에 위임 (rest/무드/Z 그대로).
    //  - 분배 셀로 이동 후 누움 (자리 부족하면 겹침 = 더미).
    public class JobDriver_JoinHaremBed : JobDriver
    {
        private const TargetIndex BedInd = TargetIndex.A;
        private Building_Bed Bed => (Building_Bed)job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Bed, job, HaremBedUtil.GetReservationCapacity(Bed),
                0, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(BedInd);
            this.FailOn(() => !Comp_HaremBed.IsHaremBed(Bed));   // 도중에 지정 해제되면 종료
            this.KeepLyingDown(BedInd);

            // 미배정 첫 소유자가 빈 하렘 침대를 골랐을 때 실제 소유권을 확정한다.
            yield return Toils_Bed.ClaimBedIfNonMedical(BedInd);

            // 분배된 침대 셀로 이동
            Toil goCell = ToilMaker.MakeToil("HaremGotoCell");
            goCell.initAction = delegate
            {
                IntVec3 cell = HaremBedUtil.GetPileCellFor(Bed, pawn);
                pawn.pather.StartPath(cell, PathEndMode.OnCell);
            };
            goCell.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            goCell.FailOnDespawnedNullOrForbidden(BedInd);
            yield return goCell;

            // 바닐라 취침 토일 (자체 예약 없음 → 우리 예약 캡 유지)
            Toil lay = Toils_LayDown.LayDown(BedInd, true, true, true, true);
            yield return lay;
        }
    }
}
