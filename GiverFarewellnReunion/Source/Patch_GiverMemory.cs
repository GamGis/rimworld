using System.Reflection;
using HarmonyLib;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 머리핀(악세서리) 주는 연출이 노래 단계에 도달하면 = 그 순간이 실제로 일어남 → 추억 기록.
    /// 원본 내부 클래스라 리플렉션으로 타겟. 메서드를 못 찾으면 패치 자체를 건너뜀(Prepare).
    /// </summary>
    [HarmonyPatch]
    public static class Patch_RecordAccessoryMemory
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() =>
            AccessTools.Method("seekiworks_GiverTheColonyHelper.WB_JobDriver_GiveAccessoryToGiver:PlayMusic");

        static void Postfix(object __instance)
        {
            Pawn giver = Traverse.Create(__instance).Property("Giver").GetValue<Pawn>();
            Thing gift = Traverse.Create(__instance).Property("Gift").GetValue<Thing>();
            if (giver != null) GiverMemoryTracker.RecordAccessory(giver, gift);
        }
    }

    /// <summary>선물 주는 연출(노래 단계)도 동일하게 추억으로 기록.</summary>
    [HarmonyPatch]
    public static class Patch_RecordGiftMemory
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() =>
            AccessTools.Method("seekiworks_GiverTheColonyHelper.WB_JobDriver_GiveGiftToGiver:PlayMusic");

        static void Postfix(object __instance)
        {
            Pawn giver = Traverse.Create(__instance).Property("Giver").GetValue<Pawn>();
            if (giver != null) GiverMemoryTracker.RecordGift(giver);
        }
    }
}
