using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    internal static class NilokesisStabilizationAdapter
    {
        private const string OriginalCompTypeName =
            "proj.morgan.CompStopNilo";
        private const string StoryDefName =
            "MaidnoidAdventures_SideStory_Nilokesis";
        private const string LineageDefName =
            "MaidnoidOriginal_Nilokesis";

        // 원본의 문제 행동 기회 가운데 35%만 조용히 흘려보낸다.
        // 원본 카운터와 저장값은 읽거나 덮어쓰지 않는다.
        private const float SuppressionChance = 0.35f;

        internal static void TryInstall(Harmony harmony)
        {
            Type compType = AccessTools.TypeByName(OriginalCompTypeName);
            MethodInfo executeBadEvent = compType == null
                ? null
                : AccessTools.Method(
                    compType,
                    "ExecuteBadEvent",
                    new[] { typeof(Pawn) });
            if (executeBadEvent == null)
            {
                return;
            }

            try
            {
                harmony.Patch(
                    executeBadEvent,
                    prefix: new HarmonyMethod(
                        typeof(NilokesisStabilizationAdapter),
                        nameof(ExecuteBadEventPrefix)));
            }
            catch (Exception)
            {
                // 선택 의존성의 내부 구조가 바뀌면 어댑터만 끈다.
            }
        }

        private static bool ExecuteBadEventPrefix(
            ThingComp __instance,
            Pawn pawn)
        {
            if (pawn == null || __instance?.parent != pawn)
            {
                return true;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidSideStoryDef story =
                DefDatabase<MaidnoidSideStoryDef>.GetNamedSilentFail(
                    StoryDefName);
            MaidnoidOriginalLineageDef lineage =
                DefDatabase<MaidnoidOriginalLineageDef>
                    .GetNamedSilentFail(LineageDefName);
            if (progress?.IsScenario != true
                || story == null
                || lineage == null
                || !progress.HasCompletedSideStory(story)
                || !progress.HasActiveOriginal(pawn, lineage))
            {
                return true;
            }

            return !Rand.Chance(SuppressionChance);
        }
    }
}
