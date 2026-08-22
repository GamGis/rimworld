using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    public static class Patch_Pawn_GetGizmos_MaidnoidSortieTrauma
    {
        private const string MapGeneratorDefName =
            "MaidnoidAdventures_RecallMap";

        public static void TryInstall(Harmony harmony)
        {
            harmony?.Patch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos)),
                postfix: new HarmonyMethod(
                    typeof(Patch_Pawn_GetGizmos_MaidnoidSortieTrauma),
                    nameof(Postfix)));
        }

        public static IEnumerable<Gizmo> Postfix(
            IEnumerable<Gizmo> values,
            Pawn __instance)
        {
            foreach (Gizmo gizmo in values)
            {
                yield return gizmo;
            }

            Gizmo extra = Build(__instance);
            if (extra != null)
            {
                yield return extra;
            }
        }

        private static Gizmo Build(Pawn pawn)
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (!SortieCoreUtility.IsSupportedSortie(pawn)
                || pawn?.Spawned != true
                || pawn.Faction != Faction.OfPlayer
                || campaign?.IsScenario != true
                || !campaign.IsOriginal(pawn)
                || campaign.HasMilestone(
                    MaidnoidMilestone.SortieTraumaOvercome))
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_SortieTrauma_Label".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_SortieTrauma_Desc".Translate(),
                icon = ContentFinder<UnityEngine.Texture2D>.Get(
                    "UI/Commands/Draft",
                    false),
                action = () => Confirm(pawn)
            };

            Comp_SortieCoreProgress cores = SortieCoreUtility.GetProgress(pawn);
            Pawn overseer = pawn.GetOverseer();
            if (!campaign.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted))
            {
                command.Disable(
                    "MaidnoidAdventures_SortieTrauma_NeedFront".Translate());
            }
            else if (cores?.FullyRestored != true)
            {
                command.Disable(
                    "MaidnoidAdventures_SortieTrauma_NeedCores".Translate(
                        cores?.RecoveredCores ?? 0,
                        Comp_SortieCoreProgress.MaxRecoveredCores));
            }
            else if (overseer == null)
            {
                command.Disable(
                    "MaidnoidAdventures_SortieTrauma_NoOverseer".Translate());
            }
            else if (overseer.Map != pawn.Map)
            {
                command.Disable(
                    "MaidnoidAdventures_SortieTrauma_Apart".Translate());
            }
            else if (!MaidnoidRecallMissionUtility
                .IsMedicallyStable(overseer)
                || !MaidnoidRecallMissionUtility.IsMedicallyStable(pawn))
            {
                command.Disable(
                    "MaidnoidAdventures_Recall_NeedStable".Translate());
            }
            else if (!MaidnoidMapValidity.IsUsableHome(pawn.Map)
                || pawn.Map.IsPocketMap)
            {
                command.Disable(
                    "MaidnoidAdventures_Recall_NeedHome".Translate());
            }
            else if (GenHostility.AnyHostileActiveThreatToPlayer(pawn.Map))
            {
                command.Disable(
                    "MaidnoidAdventures_Recall_HomeThreat".Translate());
            }
            else if (MaidnoidRecallMissionComponent.Get?.AnyActive == true)
            {
                command.Disable(
                    "MaidnoidAdventures_Recall_AlreadyActive".Translate());
            }

            return command;
        }

        private static void Confirm(Pawn sortie)
        {
            Pawn overseer = sortie.GetOverseer();
            if (overseer == null)
            {
                return;
            }

            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    "MaidnoidAdventures_SortieTrauma_Confirm".Translate(
                        overseer.LabelShortCap,
                        sortie.LabelShortCap),
                    () => Launch(sortie, overseer)));
        }

        private static void Launch(Pawn sortie, Pawn overseer)
        {
            MapGeneratorDef generator =
                DefDatabase<MapGeneratorDef>.GetNamedSilentFail(
                    MapGeneratorDefName);
            if (!MaidnoidRecallMissionUtility.TryBegin(
                    overseer,
                    sortie,
                    generator,
                    MaidnoidMilestone.SortieTraumaOvercome,
                    "MaidnoidAdventures_SortieTrauma_Victory",
                    "MaidnoidAdventures_SortieTrauma_Defeat",
                    out string failReason))
            {
                Messages.Message(
                    failReason.NullOrEmpty()
                        ? "MaidnoidAdventures_Recall_NoMap".Translate().ToString()
                        : failReason,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            MaidnoidSortieTraumaScene.OnEntered(sortie, overseer);
        }
    }

    internal static class MaidnoidSortieTraumaProgression
    {
        public static bool CanUnlockBuster(
            MaidnoidCampaignWorldComponent campaign)
        {
            return campaign?.IsScenario == true
                && campaign.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted)
                && campaign.HasMilestone(
                    MaidnoidMilestone.SortieTraumaOvercome)
                && HasFullyRestoredOriginal(campaign);
        }

        public static void NotifyRecallCompleted(
            MaidnoidMilestone milestone)
        {
            if (milestone != MaidnoidMilestone.SortieTraumaOvercome)
            {
                return;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (CanUnlockBuster(campaign))
            {
                campaign.TryCompleteMilestone(
                    MaidnoidMilestone.SortieBusterUnlocked);
            }
        }

        private static bool HasFullyRestoredOriginal(
            MaidnoidCampaignWorldComponent campaign)
        {
            IReadOnlyList<MaidnoidOriginalRecord> records =
                campaign?.OriginalRecords;
            if (records == null)
            {
                return false;
            }

            for (int index = 0; index < records.Count; index++)
            {
                Pawn pawn = records[index]?.Pawn;
                if (pawn != null
                    && !pawn.Dead
                    && SortieCoreUtility.IsSupportedSortie(pawn)
                    && SortieCoreUtility.GetProgress(pawn)?.FullyRestored
                        == true)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal static class MaidnoidSortieTraumaScene
    {
        private const string FrozenDefName =
            "MaidnoidAdventures_RecallFrozen";
        private const string ResolveDefName =
            "MaidnoidAdventures_RecallResolve";
        private const float ReleaseDistance = 12f;

        public static void OnEntered(Pawn sortie, Pawn overseer)
        {
            HediffDef frozen =
                DefDatabase<HediffDef>.GetNamedSilentFail(FrozenDefName);
            if (frozen != null
                && sortie?.health != null
                && !sortie.health.hediffSet.HasHediff(frozen))
            {
                sortie.health.AddHediff(frozen);
            }

            Messages.Message(
                "MaidnoidAdventures_SortieTrauma_Frozen".Translate(
                    sortie.LabelShortCap),
                new LookTargets(sortie),
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        public static void CheckRelease(Pawn sortie, Pawn overseer)
        {
            HediffDef frozen =
                DefDatabase<HediffDef>.GetNamedSilentFail(FrozenDefName);
            if (frozen == null || sortie?.health == null || overseer == null)
            {
                return;
            }

            Hediff held = sortie.health.hediffSet.GetFirstHediffOfDef(frozen);
            if (held == null || !OverseerInDanger(overseer))
            {
                return;
            }

            sortie.health.RemoveHediff(held);
            HediffDef resolve =
                DefDatabase<HediffDef>.GetNamedSilentFail(ResolveDefName);
            if (resolve != null)
            {
                sortie.health.AddHediff(resolve);
            }

            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_SortieTrauma_Release_Label".Translate(),
                "MaidnoidAdventures_SortieTrauma_Release".Translate(
                    sortie.LabelShortCap,
                    overseer.LabelShortCap),
                LetterDefOf.PositiveEvent,
                new LookTargets(sortie));
        }

        private static bool OverseerInDanger(Pawn overseer)
        {
            if (overseer.health?.hediffSet?.BleedRateTotal > 0f)
            {
                return true;
            }

            IReadOnlyList<Pawn> pawns =
                overseer.Map?.mapPawns?.AllPawnsSpawned;
            return pawns != null && pawns.Any(
                other => MaidnoidRecallEcho.IsEcho(other)
                    && !other.Dead
                    && !other.Downed
                    && other.Position.DistanceTo(overseer.Position)
                        <= ReleaseDistance);
        }
    }
}
