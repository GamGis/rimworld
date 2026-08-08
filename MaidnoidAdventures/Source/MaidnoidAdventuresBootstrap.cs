using System;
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
            TryInstall(
                "form switch gizmo",
                () => Patch_Pawn_GetGizmos_MaidnoidFormSwitch.TryInstall(harmony));
            TryInstall(
                "Marina choice integration",
                () => MarinaChoiceIntegration.TryInstall(harmony));
            TryInstall(
                "Marina fleet progression",
                () => MarinaFleetProgressIntegration.TryInstall(harmony));
            TryInstall(
                "mech skill integration",
                () => MechSkillPatches.TryInstall(harmony));
            TryInstall(
                "Vivian third tune slot",
                () => VivianThirdTuneSlotPatches.TryInstall(harmony));
            TryInstall(
                "SS merchant flavor",
                () => SSMerchantFlavor.TryInstall(harmony));
            TryInstall(
                "dossier bill restriction",
                () => DossierBillRestriction.TryInstall(harmony));
            TryInstall(
                "Azur dispatch boost",
                () => AzurDispatchBoostUtil.TryInstall(harmony));
            TryInstall(
                "scenario quest gate",
                () => MaidnoidScenarioQuestGate.TryInstall(harmony));
            TryInstall(
                "scenario quest pacing",
                MaidnoidScenarioQuestTiming.Apply);
            TryInstall(
                "enemy hierarchy validation",
                MaidnoidEnemyHierarchyValidator.Validate);
            TryInstall(
                "enemy command network",
                () => MaidnoidEnemyCommandPatches.TryInstall(harmony));
            TryInstall(
                "scenario arrival adapters",
                () => MaidnoidScenarioArrivalAdapters.TryInstall(harmony));
            TryInstall(
                "production gate",
                () => MaidnoidProductionGate.TryInstall(harmony));
            TryInstall(
                "quest icon override",
                () => MaidnoidQuestIconOverride.TryInstall(harmony));
            TryInstall(
                "quest display names",
                () => MaidnoidQuestDisplayName.TryInstall(harmony));
            TryInstall(
                "Sortie ability progression",
                () => MaidnoidSortieAbilityPatches.TryInstall(harmony));
            TryInstall(
                "campaign threat coordination",
                () => MaidnoidCampaignThreatPatches.TryInstall(harmony));
            TryInstall(
                "maidnoid codex gizmo",
                () => MaidnoidCodexGizmoPatches.TryInstall(harmony));
        }

        private static void TryInstall(
            string featureName,
            Action installer)
        {
            try
            {
                installer();
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] "
                    + featureName
                    + " could not be initialized and was skipped: "
                    + exception.GetBaseException().Message);
            }
        }
    }
}
