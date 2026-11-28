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
        // 드문 소유권·죄수 상태 등의 전체 재검증. RimWorld 시간으로 6시간.
        private const int FullBedValidityCheckInterval = 15000;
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

            // 바닐라 LayDown은 CanUseBedNow 전체 검사를 매 틱 실행한다. 하렘 침대에서는
            // 그 검사가 AnyUnoccupiedSleepingSlot, CurrentBed, 배정/이념 패치를 거치며
            // 침대 인원수만큼 중복되어 잡 틱의 대부분을 차지한다.
            //
            // 소멸·금지·하렘 해제는 위의 전역 실패 조건이 즉시 잡는다. 나머지 드문
            // 상태 변화(소유권, 죄수/노예 상태, 화재, 진공 등)는 게임 내 6시간마다 재검증한다.
            // Toils_LayDown이 예상과 달리 여러 종료 조건을 갖게 된 게임 버전에서는
            // 안전하게 바닐라 동작을 유지한다.
            if (lay.endConditions.Count == 1)
            {
                lay.endConditions.Clear();
                // 화면 밖 폰은 여러 틱을 묶어 처리하므로 IsHashIntervalTick은 그 틱을
                // 건너뛸 수 있다. 다음 검사 시각을 직접 들고 지난 뒤 첫 처리에서 검사한다.
                int nextFullCheckTick =
                    Find.TickManager.TicksGame + FullBedValidityCheckInterval;
                lay.FailOn(() =>
                {
                    int now = Find.TickManager.TicksGame;
                    if (now < nextFullCheckTick) return false;
                    nextFullCheckTick = now + FullBedValidityCheckInterval;
                    return Toils_Bed.BedNoLongerUsable(
                        pawn, Bed, job.def.makeTargetPrisoner);
                });
            }
            else
            {
                Log.WarningOnce("[HaremBed] Unexpected LayDown end-condition count; "
                    + "keeping vanilla per-tick bed validation.", 1937465201);
            }
            yield return lay;
        }
    }
}
