using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 솔티라이언의 호출 전력은 원본 AbilityDef나 폰의 ability tracker에서 제거하지 않는다.
    // 시나리오 모드에서만 캠페인 진행도를 읽어 표시·사용을 통제하므로,
    // 일반 모드와 기존 세이브 및 원본 ST-01 접속 헤디프의 부여/회수 계약을 그대로 보존한다.
    internal static class MaidnoidSortieAbilityProgression
    {
        private const string SortieDefName = "Mech_Sortie";
        private const string ShieldSquadDefName = "Sortiecalltwo";
        private const string CompanyDropDefName = "Sortiecallthree";

        public static bool IsUnlocked(Ability ability)
        {
            Pawn pawn = ability?.pawn;
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (pawn?.def?.defName != SortieDefName
                || pawn.Faction == null
                || !pawn.Faction.IsPlayer
                || campaign == null
                || !campaign.IsScenario)
            {
                return true;
            }

            switch (ability.def?.defName)
            {
                case ShieldSquadDefName:
                    // 3장 개척 항로에서 첫 유발기 거점을 소탕하면 해금.
                    return (MaidCorpsProtocolUtility.Progress
                        ?.AzurProtocolTier ?? 0) > 0;
                case CompanyDropDefName:
                    // 4장 1/2편 중 어느 전초기지에서든 첫 정보를 회수하면 해금.
                    return campaign.HasMilestone(
                            MaidnoidMilestone.UnicaIntelRecovered)
                        || campaign.HasMilestone(
                            MaidnoidMilestone.ShenlongIntelRecovered);
                default:
                    return true;
            }
        }

        public static string LockedReason(Ability ability)
        {
            return ability?.def?.defName == ShieldSquadDefName
                ? "MaidnoidAdventures_SortieAbility_ShieldLocked".Translate()
                : "MaidnoidAdventures_SortieAbility_CompanyLocked".Translate();
        }

        public static void NotifyAzurProgressChanged(
            int previousTier,
            int currentTier)
        {
            if (previousTier == 0
                && currentTier > 0
                && MaidnoidCampaignUtility.Progress?.IsScenario == true)
            {
                Messages.Message(
                    "MaidnoidAdventures_SortieAbility_ShieldUnlocked"
                        .Translate(),
                    MessageTypeDefOf.PositiveEvent);
            }
        }

        public static void NotifyMilestoneCompleted(
            MaidnoidMilestone milestone)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign == null || !campaign.IsScenario)
            {
                return;
            }

            bool firstChapterFourRecovery =
                (milestone == MaidnoidMilestone.UnicaIntelRecovered
                    && !campaign.HasMilestone(
                        MaidnoidMilestone.ShenlongIntelRecovered))
                || (milestone == MaidnoidMilestone.ShenlongIntelRecovered
                    && !campaign.HasMilestone(
                        MaidnoidMilestone.UnicaIntelRecovered));
            if (firstChapterFourRecovery)
            {
                Messages.Message(
                    "MaidnoidAdventures_SortieAbility_CompanyUnlocked"
                        .Translate(),
                    MessageTypeDefOf.PositiveEvent);
            }
        }
    }

    internal static class MaidnoidSortieAbilityPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo gizmosTarget = AccessTools.Method(
                typeof(Pawn_AbilityTracker),
                nameof(Pawn_AbilityTracker.GetGizmos));
            MethodInfo canCastTarget = AccessTools.PropertyGetter(
                typeof(Ability),
                nameof(Ability.CanCast));
            if (gizmosTarget == null || canCastTarget == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Sortie ability progression "
                    + "entry points were not found; the original abilities "
                    + "remain unchanged.");
                return;
            }

            try
            {
                harmony.Patch(
                    gizmosTarget,
                    postfix: new HarmonyMethod(
                        typeof(MaidnoidSortieAbilityPatches),
                        nameof(FilterGizmosPostfix)));
                harmony.Patch(
                    canCastTarget,
                    postfix: new HarmonyMethod(
                        typeof(MaidnoidSortieAbilityPatches),
                        nameof(CanCastPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Sortie ability progression "
                    + "could not be installed; the original abilities "
                    + "remain unchanged: "
                    + exception.Message);
            }
        }

        public static void FilterGizmosPostfix(
            ref IEnumerable<Gizmo> __result)
        {
            if (__result != null)
            {
                __result = FilterLockedAbilities(__result);
            }
        }

        private static IEnumerable<Gizmo> FilterLockedAbilities(
            IEnumerable<Gizmo> gizmos)
        {
            foreach (Gizmo gizmo in gizmos)
            {
                if (!(gizmo is Command_Ability command)
                    || MaidnoidSortieAbilityProgression.IsUnlocked(
                        command.Ability))
                {
                    yield return gizmo;
                }
            }
        }

        public static void CanCastPostfix(
            Ability __instance,
            ref AcceptanceReport __result)
        {
            if (__result.Accepted
                && !MaidnoidSortieAbilityProgression.IsUnlocked(__instance))
            {
                __result = new AcceptanceReport(
                    MaidnoidSortieAbilityProgression.LockedReason(
                        __instance));
            }
        }
    }
}
