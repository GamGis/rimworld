using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    // 1) 하렘침대는 항상 "빈 슬롯 있음"으로 보고 → 입실 게이트 통과.
    //    (연인 공유 판정 IsAnyOwnerLovePartnerOf는 그대로라, 결국 owner의 연인만 들어옴)
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.AnyUnoccupiedSleepingSlot), MethodType.Getter)]
    public static class Patch_AnyUnoccupiedSlot
    {
        public static void Postfix(Building_Bed __instance, ref bool __result)
        {
            if (!__result && Comp_HaremBed.IsHaremBed(__instance)) __result = true;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.AnyUnownedSleepingSlot), MethodType.Getter)]
    public static class Patch_AnyUnownedSlot
    {
        public static void Postfix(Building_Bed __instance, ref bool __result)
        {
            if (!__result && Comp_HaremBed.IsHaremBed(__instance)) __result = true;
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

            if (!RestUtility.CanUseBedNow(bedThing, sleeper, checkSocialProperness,
                    allowMedBedEvenIfSetToNoCare, guestStatus)) return;
            if (!traveler.CanReach(bed, PathEndMode.OnCell, Danger.Some, false, false, TraverseMode.ByPawn)) return;
            if (!sleeper.HasReserved(bed, null)
                && !traveler.CanReserve(bed, HaremBedUtil.HaremBedCapacity, 0, null, ignoreOtherReservations)) return;
            if (bed.IsForbidden(traveler)) return;

            bool isPrisoner = guestStatus.HasValue && guestStatus.Value == GuestStatus.Prisoner;
            bool isSlave = guestStatus.HasValue && guestStatus.Value == GuestStatus.Slave;
            bool factionOk = isPrisoner || isSlave || bed.Faction == traveler.Faction
                || (traveler.HostFaction != null && bed.Faction == traveler.HostFaction);
            if (!factionOk) return;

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
            __result = JobMaker.MakeJob(HaremBedDefOf.HaremBed_JoinPile, bed);
        }
    }
}
