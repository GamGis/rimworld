using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 연구 협력 기록은 정착민이 비비안에게 전달하는 물건이므로,
    // 메카노이드(특히 지능 20 스틸비비안 본인)가 작성하는 것을 막는다.
    // WorkGiver_DoBill이 Bill.PawnAllowedToStartAnew로 작업자를 거르므로 이 지점 하나면 충분하다.
    internal static class DossierBillRestriction
    {
        private const string SingleDossierRecipeDefName =
            "MaidnoidAdventures_WriteSingleResearchDossier";
        private const string BatchDossierRecipeDefName =
            "MaidnoidAdventures_WriteResearchDossier";

        public static void TryInstall(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew)),
                postfix: new HarmonyMethod(typeof(DossierBillRestriction), nameof(BlockMechanoidsPostfix)));
        }

        public static void BlockMechanoidsPostfix(Bill __instance, Pawn p, ref bool __result)
        {
            if (!__result || p?.RaceProps == null || !p.RaceProps.IsMechanoid)
            {
                return;
            }

            string recipeDefName = __instance?.recipe?.defName;
            if (recipeDefName == SingleDossierRecipeDefName
                || recipeDefName == BatchDossierRecipeDefName)
            {
                __result = false;
            }
        }
    }
}
