using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    // 원본 애드온별 자동 합류 경로는 서로 다르므로, 각 경로를 독립 어댑터로 둔다.
    // 이 첫 어댑터는 원본 설정이나 저장 필드를 바꾸지 않고, 시나리오 저장에서만
    // 비비안의 "메크링크 감지" 진입점 하나를 보류한다.
    internal static class MaidnoidScenarioArrivalAdapters
    {
        public static void TryInstall(Harmony harmony)
        {
            SteelVivianArrivalAdapter.TryInstall(harmony);
        }
    }

    internal static class SteelVivianArrivalAdapter
    {
        private const string PromptComponentTypeName =
            "proj.vivian.WorldComp_VivianMechlinkPrompt";
        private const string MechlinkDetectedMethodName =
            "OnMechlinkDetected";

        public static void TryInstall(Harmony harmony)
        {
            Type promptComponentType =
                AccessTools.TypeByName(PromptComponentTypeName);
            if (promptComponentType == null)
            {
                return;
            }

            MethodInfo mechlinkDetected = AccessTools.Method(
                promptComponentType,
                MechlinkDetectedMethodName);
            if (mechlinkDetected == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian mechlink arrival "
                    + "entry point was not found; scenario arrival hold is inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    mechlinkDetected,
                    prefix: new HarmonyMethod(
                        typeof(SteelVivianArrivalAdapter),
                        nameof(MechlinkDetectedPrefix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SteelVivian scenario arrival hold "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        // 원본은 이 메서드에서 3일 뒤의 비비안 통신 제안을 예약한다.
        // 일반 모드와 기존 저장은 원본 흐름을 그대로 통과시키고, 시나리오만 보류한다.
        public static bool MechlinkDetectedPrefix()
        {
            return !(MaidnoidCampaignUtility.Progress?.IsScenario ?? false);
        }
    }
}
