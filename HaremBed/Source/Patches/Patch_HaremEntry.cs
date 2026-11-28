using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    // 1) 물리 슬롯 대신 하렘 용량으로 빈자리 여부를 계산한다.
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.AnyUnoccupiedSleepingSlot), MethodType.Getter)]
    public static class Patch_AnyUnoccupiedSlot
    {
        public static void Postfix(Building_Bed __instance, ref bool __result)
        {
            if (Comp_HaremBed.IsHaremBed(__instance))
                __result = HaremBedUtil.CountPileOccupants(__instance) < HaremBedUtil.ConfiguredCapacity;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.AnyUnownedSleepingSlot), MethodType.Getter)]
    public static class Patch_AnyUnownedSlot
    {
        public static void Postfix(Building_Bed __instance, ref bool __result)
        {
            if (Comp_HaremBed.IsHaremBed(__instance))
                __result = __instance.OwnersForReading.Count < HaremBedUtil.ConfiguredCapacity;
        }
    }

    // 2) IsValidBedFor: 하렘침대는 예약 캡을 용량으로 완화 → 바닐라가 3번째+ 폰도 침대로 보냄.
    //    (CanUseBedNow는 위 getter 패치로 통과. 나머지 검사는 바닐라와 동일하게 재현)
    [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.IsValidBedFor))]
    public static class Patch_IsValidBedFor
    {
        public static void Postfix(ref bool __result, Thing bedThing, Pawn sleeper, Pawn traveler,
            bool checkSocialProperness, bool allowMedBedEvenIfSetToNoCare,
            bool ignoreOtherReservations, GuestStatus? guestStatus)
        {
            if (__result) return;
            Building_Bed bed = bedThing as Building_Bed;
            if (bed == null || !Comp_HaremBed.IsHaremBed(bed)) return;
            if (bed.OwnersForReading.Count > 0 && !bed.IsOwner(sleeper)) return;

            if (!RestUtility.CanUseBedNow(bedThing, sleeper, checkSocialProperness,
                    allowMedBedEvenIfSetToNoCare, guestStatus)) return;
            if (!traveler.CanReach(bed, PathEndMode.OnCell, Danger.Some, false, false, TraverseMode.ByPawn)) return;
            if (!sleeper.HasReserved(bed, null)
                && !traveler.CanReserve(bed, HaremBedUtil.GetReservationCapacity(bed),
                    0, null, ignoreOtherReservations)) return;
            if (traveler.HasReserved<JobDriver_TakeToBed>(bed, sleeper)) return;
            if (bed.IsForbidden(traveler)) return;

            bool isPrisoner = guestStatus.HasValue && guestStatus.Value == GuestStatus.Prisoner;
            bool isSlave = guestStatus.HasValue && guestStatus.Value == GuestStatus.Slave;
            bool factionOk = isPrisoner || isSlave || bed.Faction == traveler.Faction
                || (traveler.HostFaction != null && bed.Faction == traveler.HostFaction);
            if (!factionOk) return;
            // 하렘 침대는 의료 침대가 아니다. 휴식 욕구 없이 치료 대상인 변이체는 바닐라처럼 거절한다.
            if (ModsConfig.AnomalyActive && sleeper.IsMutant && sleeper.needs.rest == null
                && sleeper.mutant.Def.entitledToMedicalCare) return;

            __result = true;
        }
    }

    // 3) 하렘침대로 향하는 LayDown 잡을 '더미 합류' 잡으로 치환.
    [HarmonyPatch(typeof(JobGiver_GetRest), "TryGiveJob")]
    public static class Patch_GetRest_HaremRedirect
    {
        public static void Postfix(Pawn pawn, ref Job __result)
        {
            if (__result == null || __result.def != JobDefOf.LayDown) return;
            Building_Bed bed = __result.targetA.Thing as Building_Bed;
            if (bed == null || !Comp_HaremBed.IsHaremBed(bed)) return;
            Job redirected = __result.Clone();
            redirected.def = HaremBedDefOf.HaremBed_JoinPile;
            redirected.targetA = bed;
            __result = redirected;
        }
    }

    // 배정되지 않은 연인이 자동으로 끼어들지 않게 한다.
    [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.CanUseBedNow))]
    public static class Patch_CanUseBedNow_AssignedOnly
    {
        public static void Postfix(ref bool __result, Thing bedThing, Pawn sleeper)
        {
            if (!__result) return;
            Building_Bed bed = bedThing as Building_Bed;
            if (bed == null || !Comp_HaremBed.IsHaremBed(bed)) return;
            if (bed.OwnersForReading.Count > 0 && !bed.IsOwner(sleeper))
                __result = false;
        }
    }
}
