using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 패치 8: 단계별 무드 수치를 Settings 값으로 덮어씌우기
    // ========================================================================
    //
    // XML ThoughtDef stages의 baseMoodEffect는 기본값(폴백).
    // Settings에 값이 있으면 그 수치로 교체.
    //
    // ThoughtWorker가 stage를 결정:
    //   stage 0~6 = 단독 (마스코트별)  → count=1 → Settings[0]
    //   stage 7   = 2마리              → count=2 → Settings[1]
    //   stage 8   = 3마리              → count=3 → Settings[2]
    //   ...
    //   stage 12  = 7마리(전원)         → count=7 → Settings[6]
    // ========================================================================
    [HarmonyPatch(typeof(Thought), nameof(Thought.MoodOffset))]
    public static class Patch_Thought_MoodOffset_CozyStages
    {
        // 모든 생각의 무드 계산마다 불린다. 이름 문자열 대신 Def 참조 하나만 비교한다.
        private static ThoughtDef cozyAuraDef;
        private static bool cozyAuraResolved;

        public static void Postfix(Thought __instance, ref float __result)
        {
            if (!cozyAuraResolved)
            {
                if (!PlayDataLoader.Loaded)
                {
                    if (__instance.def == null || __instance.def.defName != "CozyAura") return;
                }
                else
                {
                    cozyAuraDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("CozyAura");
                    cozyAuraResolved = true;
                }
            }
            if (cozyAuraResolved && (cozyAuraDef == null || __instance.def != cozyAuraDef)) return;

            CozyCompanionsSettings settings = CozyCompanionsMod_Settings.Settings;
            if (settings == null) return;

            int stageIndex = __instance.CurStageIndex;
            int totalMascots = CozyMascotRegistry.Mascots.Count; // 7

            int mascotCount;
            if (stageIndex < totalMascots)
            {
                // stage 0~6: 단독 마스코트
                mascotCount = 1;
            }
            else
            {
                // stage 7~12: 복수 (7=2마리, 8=3마리, ...)
                mascotCount = stageIndex - totalMascots + 2;
            }

            __result = settings.GetMoodForCount(mascotCount);
        }
    }
}
