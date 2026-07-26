using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    [StaticConstructorOnStartup]
    internal static class MaidnoidAdventuresBootstrap
    {
        private const string HarmonyId = "gg.silversolmaidnoidadventures";

        static MaidnoidAdventuresBootstrap()
        {
            var harmony = new Harmony(HarmonyId);
            MarinaChoiceIntegration.TryInstall(harmony);
            MarinaFleetProgressIntegration.TryInstall(harmony);
            MechSkillPatches.TryInstall(harmony);
            VivianThirdTuneSlotPatches.TryInstall(harmony);
            SSMerchantFlavor.TryInstall(harmony);
            DossierBillRestriction.TryInstall(harmony);
            AzurDispatchBoostUtil.TryInstall(harmony);
            MaidnoidScenarioQuestGate.TryInstall(harmony);
            MaidnoidScenarioArrivalAdapters.TryInstall(harmony);
            MaidnoidProductionGate.TryInstall(harmony);
            MaidnoidQuestIconOverride.TryInstall(harmony);
            MaidnoidQuestDisplayName.TryInstall(harmony);
            MaidnoidSortieAbilityPatches.TryInstall(harmony);
            MaidnoidCampaignThreatPatches.TryInstall(harmony);
        }
    }
}
