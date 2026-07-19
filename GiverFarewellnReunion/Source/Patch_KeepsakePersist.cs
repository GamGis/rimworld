using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// (나) 유품 인형을 '시간'으로는 사라지지 않게 만든다.
    ///
    /// 원리: 모드는 주인에게서 슬픔 기억(WB_BondedGiverDied)이 사라지면 인형을 재로 만든다.
    /// 그 기억은 원래 120일 뒤 자동 만료된다 → 이게 '시간 경과 소멸'의 정체.
    /// 이 자동 만료만 막으면, 기억이 계속 살아있어 인형도 계속 남는다.
    /// 그리고 부활 시 ApplyReunion 이 그 기억을 직접 제거하므로,
    /// 인형은 오직 '재회의 순간'에만 재가 되어 사라진다.
    /// </summary>
    [HarmonyPatch(typeof(Thought_Memory), "ShouldDiscard", MethodType.Getter)]
    public static class Patch_GriefMemory_NoTimeExpiry
    {
        static void Postfix(Thought_Memory __instance, ref bool __result)
        {
            if (!__result) return;
            if (__instance?.def != null && __instance.def.defName == "WB_BondedGiverDied")
                __result = false; // 시간 경과로는 만료 X (부활 시 RemoveMemoriesOfDef 로만 제거)
        }
    }

    /// <summary>
    /// 안전장치: 원래 슬픔 기간(durationDays=120)을 넘기면 무드 효과를 0으로.
    /// → 기억은 유지(인형 유지)하되, 정착민이 영원히 우울하진 않게 한다.
    /// 0~120일 구간은 모드 원래 슬픔 곡선 그대로 둔다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_GriefMemory_MoodFadeAfterTerm
    {
        static MethodBase TargetMethod()
        {
            return AccessTools.Method("seekiworks_GiverTheColonyHelper.WB_Thought_Memory_BondedGiverDied:MoodOffset");
        }

        static void Postfix(Thought_Memory __instance, ref float __result)
        {
            if (__instance?.def == null) return;
            if (__instance.age >= __instance.def.DurationTicks)
                __result = 0f;
        }
    }
}
