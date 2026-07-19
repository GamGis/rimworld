using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 침대(WB_GiverBed)는 기버만 쓸 수 있게 한다 (실제 사용 차단).
    /// bed_humanlike=false 라 사람은 이미 제외 → 여기서 '기버가 아닌 동물'까지 막아 기버 전용으로.
    /// </summary>
    [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.CanUseBedEver))]
    public static class Patch_GiverBedOnly
    {
        static void Postfix(Pawn p, ThingDef bedDef, ref bool __result)
        {
            if (!__result) return;
            if (p == null || bedDef == null) return;

            if (bedDef.defName == "WB_GiverBed" && p.def != GiverResurrect.GiverDef)
                __result = false;
        }
    }

    /// <summary>
    /// 소유자 '할당' UI 목록도 기버만 뜨게 한다.
    /// CompAssignableToPawn_Bed 가 후보를 뽑을 때, 우리 침대면 기버 외 동물을 걸러낸다.
    /// </summary>
    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), "AssigningCandidates", MethodType.Getter)]
    public static class Patch_GiverBedAssignList
    {
        static void Postfix(CompAssignableToPawn __instance, ref IEnumerable<Pawn> __result)
        {
            if (__instance?.parent?.def == null || __result == null) return;
            if (__instance.parent.def.defName != "WB_GiverBed") return;

            ThingDef giver = GiverResurrect.GiverDef;
            __result = __result.Where(x => x != null && x.def == giver).ToList();
        }
    }
}
