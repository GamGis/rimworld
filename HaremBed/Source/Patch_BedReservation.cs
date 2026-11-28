using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    /// <summary>
    /// 예약 충돌 픽스 (Could not reserve ... for maxPawns 8 / 2 불일치).
    ///
    /// [문제]
    /// 하렘침대 한 개를 서로 다른 경로가 서로 다른 maxPawns로 예약한다:
    ///   - 바닐라 LayDown (러빈 후 이어자기 / ThinkNode_QueuedJob / RestRandomly 등):
    ///       maxPawns = bed.SleepingSlotsCount  (예: RoyalBed = 2)
    ///   - HaremBed_JoinPile (JobDriver_JoinHaremBed):
    ///       maxPawns = 설정된 하렘침대 용량
    ///
    /// RimWorld ReservationManager.Reserve 는 같은 타겟의 기존 예약과
    /// 새 예약의 maxPawns 가 "정확히" 같지 않으면 거부한다:
    ///       if (reservation.MaxPawns != maxPawns) { LogCouldNotReserveError; return false; }
    /// → 2 vs 8 불일치로 에러 + "TryMakePreToilReservations returned false" 경고 발생.
    ///
    /// Patch_GetRest_HaremRedirect 는 JobGiver_GetRest 경로만 JoinPile 로 치환하므로
    /// 큐잉된 LayDown 등 다른 경로는 못 잡는다 → 두더지잡기.
    ///
    /// [해결]
    /// 잡마다 maxPawns 를 맞추려 하지 말고, 예약 단일 길목에서 통일한다.
    /// 타겟이 하렘침대이고 침대 점유 예약(stackCount = 0)이면
    /// maxPawns를 현재 침대 예약 용량으로 통일한다.
    /// → 바닐라 LayDown 이든 JoinPile 이든 모든 예약이 동일한 현재 용량으로 저장되어
    ///   maxPawns 불일치가 원천적으로 사라진다.
    /// 철거처럼 대상 전체를 잡는 예약(stackCount = All)은 바닐라 값을 유지한다.
    ///
    /// 비용: Reserve/CanReserve 는 자주 불리지만, target.Thing is Building_Bed 로
    /// 즉시 단락되어 활성 하렘침대 예약에서만 기존 예약 목록을 확인한다.
    /// 수면 작업 시작 시점에만 실행되며 전역 틱 순회는 추가하지 않는다.
    /// </summary>
    [HarmonyPatch(typeof(ReservationManager), nameof(ReservationManager.Reserve))]
    public static class Patch_Reserve_HaremCapacity
    {
        public static void Prefix(LocalTargetInfo target, int stackCount, ref int maxPawns)
        {
            HaremReservationCap.Apply(target, stackCount, ref maxPawns);
        }
    }

    [HarmonyPatch(typeof(ReservationManager), nameof(ReservationManager.CanReserve))]
    public static class Patch_CanReserve_HaremCapacity
    {
        public static void Prefix(LocalTargetInfo target, int stackCount, ref int maxPawns)
        {
            HaremReservationCap.Apply(target, stackCount, ref maxPawns);
        }
    }

    internal static class HaremReservationCap
    {
        public static void Apply(LocalTargetInfo target, int stackCount, ref int maxPawns)
        {
            // 수면 예약만 같은 maxPawns를 사용한다. 철거 등 stackCount = All인
            // 물건 작업 예약까지 넓히면 maxPawns > 1 조합이 무의미하다는 경고가 난다.
            if (stackCount == 0
                && target.Thing is Building_Bed bed
                && Comp_HaremBed.IsHaremBed(bed))
                maxPawns = HaremBedUtil.GetReservationCapacity(bed);
        }
    }
}
