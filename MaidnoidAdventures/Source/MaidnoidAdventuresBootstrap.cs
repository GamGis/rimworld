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
                "decisive form appearance system",
                () => MaidnoidDecisiveFormSystem.TryInstall(harmony));
            TryInstall(
                "native decisive upgrade compatibility",
                () => MaidnoidNativeDecisiveUpgrades.TryInstall(harmony));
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
                "Azur emergency recall",
                () => Patch_ThingWithComps_GetGizmos_AzurEmergencyRecall
                    .TryInstall(harmony));
            TryInstall(
                "Shepherdi fly-through roof compatibility",
                () => MaidnoidShepherdiRoofCompatibility.TryInstall(harmony));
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
                "campaign enemy mech-carrier safety",
                () => MaidnoidEnemyCarrierSafety.TryInstall(harmony));
            TryInstall(
                "Unica alien mercenary pool",
                () => MaidnoidEnemyRaceMix.TryInstall(harmony));
            TryInstall(
                "outpost enemy count cache",
                () => Patch_OutpostEnemyCountCache.TryInstall(harmony));
            TryInstall(
                "sortie recall mission",
                () => Patch_Pawn_GetGizmos_MaidnoidSortieTrauma
                    .TryInstall(harmony));
            TryInstall(
                "sortie recall temporary support",
                () => SortieRecallSupportCompatibility.TryInstall(harmony));
            TryInstall(
                "recall echo score suppression",
                () => Patch_MorganScoreEchoSuppress.TryInstall(harmony));
            TryInstall(
                "Morgan lineage authorization purchase",
                () => MorganLineageAuthorizationCompatibility
                    .TryInstall(harmony));
            TryInstall(
                "recall echo tint",
                () => Patch_PawnRenderNode_RecallEchoTint.TryInstall(harmony));
            TryInstall(
                "Dubs Bad Hygiene pocket-map compatibility",
                () => DubsBadHygienePocketMapCompatibility.TryInstall(harmony));
            TryInstall(
                "faction culture leak guard",
                () => Patch_CultureLeakGuard.TryInstall(harmony));
            TryInstall(
                "enemy command network",
                () => MaidnoidEnemyCommandPatches.TryInstall(harmony));
            TryInstall(
                "Sortie Hound escape",
                () => MaidnoidSortieHoundEscape.TryInstall(harmony));
            TryInstall(
                "mechlink command amplifier label",
                () => MechlinkCommandAmplifierLabelPatch.TryInstall(harmony));
            TryInstall(
                "scenario arrival adapters",
                () => MaidnoidScenarioArrivalAdapters.TryInstall(harmony));
            TryInstall(
                "production gate",
                () => MaidnoidProductionGate.TryInstall(harmony));
            TryInstall(
                "original Shepherdi gestation completion",
                () => Patch_BuildingMechGestator_ShepherdiOriginal.TryInstall(harmony));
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
                "Sortie special dispatch order",
                () => MaidnoidSortieSpecialDispatch.TryInstall(harmony));
            TryInstall(
                "hostile faction goodwill reward guard",
                () => MaidnoidHostileFactionGoodwill.TryInstall(harmony));
            TryInstall(
                "campaign threat coordination",
                () => MaidnoidCampaignThreatPatches.TryInstall(harmony));
            TryInstall(
                "maidnoid codex gizmo",
                () => MaidnoidCodexGizmoPatches.TryInstall(harmony));
            TryInstall(
                "original maidnoid registry",
                () => MaidnoidOriginalPatches.TryInstall(harmony));
            TryInstall(
                "maidnoid side stories",
                () => MaidnoidSideStoryPatches.TryInstall(harmony));
            TryInstall(
                "orbital return ending",
                () => MaidnoidOrbitalReturnGizmoPatch.TryInstall(harmony));
            TryInstall(
                "Nilokesis stabilization adapter",
                () => NilokesisStabilizationAdapter.TryInstall(harmony));
            TryInstall(
                "maidnoid leisure interruption guard",
                () => MaidnoidLeisureInterruptionGuard
                    .TryInstall(harmony));
            TryInstall(
                "exclusive maidnoid relationship display",
                () => MaidnoidExclusiveBondPatches.TryInstall(harmony));
            TryInstall(
                "Grace Ridge-emong drink",
                () => RidgeChocolateDrinkPatches.TryInstall(harmony));
            TryInstall(
                "Auto Drop Shield Belts pawn-generation compatibility",
                () => AutoDropShieldBeltsCompatibility.TryInstall(harmony));
            TryInstall(
                "Bill Ingredient Source autonomous gestator compatibility",
                () => BillIngredientSourceCompatibility.TryInstall(harmony));
            TryInstall(
                "Mechcrate scenario maidnoid drop guard",
                () => MechcrateDropCompatibility.TryInstall(harmony));
            TryInstall(
                "side story skill bonus",
                MaidnoidSideStorySkillBonusInjector.Apply);
            TryInstall(
                "maidnoid status ledger",
                () => MaidnoidStatusLedgerPatches.TryInstall(harmony));
            TryInstall(
                "levitation command relay pathing",
                () => MaidnoidLevitationCommandPathing.TryInstall(harmony));
            TryInstall(
                "emergency cutoff command relay",
                () => MaidnoidEmergencyCutoffPatches.TryInstall(harmony));
            TryInstall(
                "creative inspiration command relay",
                () => MaidnoidCreativityRelayPatches.TryInstall(harmony));
            TryInstall(
                "Raidraven antigrain strike",
                () => RaidravenAntigrainStrikePatches.TryInstall(harmony));
            TryInstall(
                "post-campaign remnant settlement rewards",
                () => MaidnoidRemnantSettlementRewards.TryInstall(harmony));
            TryInstall(
                "research unlock spoiler mask",
                () => MaidnoidResearchSpoilerMask.TryInstall(harmony));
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
