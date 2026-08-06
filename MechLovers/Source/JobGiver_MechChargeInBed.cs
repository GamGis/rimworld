using RimWorld;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 배정된 충전 침대가 있으면 바닐라 충전기 대신 그리로 간다.
    //
    // `JobGiver_GetEnergy` 를 상속해 자동 충전 판단(`ShouldAutoRecharge`)을 그대로 쓴다.
    // 직접 임계값을 정하면 통제 그룹의 충전 임계 설정과 어긋난다.
    //
    // 씽크트리에서는 `JobGiver_GetEnergy_Charger` 바로 앞에 놓인다.
    // 배정이 없거나 침대를 쓸 수 없으면 null 을 돌려주므로 그대로 바닐라 충전기로 흘러간다.
    public class JobGiver_MechChargeInBed : JobGiver_GetEnergy
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn?.needs?.energy == null)
                return null;

            if (!ShouldAutoRecharge(pawn))
                return null;

            Building_ChargingBed bed = Building_ChargingBed.FindFor(pawn);
            if (bed == null || !bed.CanMechChargeNow(pawn))
                return null;

            if (bed.IsForbidden(pawn))
                return null;

            int slot = bed.FreeSlotFor(pawn);
            if (slot < 0)
                return null;

            if (!pawn.CanReach(bed.GetSleepingSlotPos(slot), PathEndMode.OnCell, Danger.Some))
                return null;

            return JobMaker.MakeJob(
                MechLoversChargingBedDefOf.MechLovers_MechChargeInBed, bed);
        }
    }
}
