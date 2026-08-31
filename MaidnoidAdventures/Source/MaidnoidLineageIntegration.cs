using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal static class MorganTacticalDispatchAuthorization
    {
        private const string ComponentTypeName =
            "proj.morgan.MorganGameComponent";

        internal static bool HasPurchased(string grantFieldName)
        {
            if (grantFieldName.NullOrEmpty())
            {
                return false;
            }

            try
            {
                Type type = AccessTools.TypeByName(ComponentTypeName);
                FieldInfo field = type == null
                    ? null
                    : AccessTools.Field(type, grantFieldName);
                GameComponent component = type == null
                    ? null
                    : Current.Game?.GetComponent(type);
                return component != null
                    && field?.GetValue(component) is int count
                    && count > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class MaidnoidLineageIntegrationUtility
    {
        internal static Gizmo BuildCommand(
            MaidnoidSideStoryDef story,
            Pawn source)
        {
            Pawn target = FindTarget(story);
            ThingDef targetDef = ResolveTargetDef(story, target);
            if (story?.integrationFrom == null
                || targetDef == null
                || source == null)
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_LineageIntegration_Command".Translate(
                        targetDef.LabelCap),
                defaultDesc =
                    "MaidnoidAdventures_LineageIntegration_Desc".Translate(
                        story.LabelCap,
                        targetDef.LabelCap),
                icon = targetDef.uiIcon ?? BaseContent.BadTex,
                iconAngle = targetDef.uiIconAngle,
                iconOffset = targetDef.uiIconOffset,
                action = delegate { Confirm(story, source); }
            };

            AcceptanceReport report = CanIntegrate(
                story,
                source,
                target);
            if (!report.Accepted)
            {
                command.Disable(
                    report.Reason.NullOrEmpty()
                        ? "MaidnoidAdventures_LineageIntegration_Unavailable"
                            .Translate()
                        : report.Reason);
            }

            return command;
        }

        internal static AcceptanceReport CanIntegrate(
            MaidnoidSideStoryDef story,
            Pawn source,
            Pawn target)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (story == null
                || progress?.IsScenario != true
                || !progress.HasCompletedSideStory(story)
                || source?.def != story.integrationFrom
                || !progress.HasActiveOriginal(source, story.primaryLineage)
                || source.Spawned != true
                || source.Map?.IsPlayerHome != true
                || source.Faction != Faction.OfPlayer
                || source.Dead
                || source.Downed
                || source.Drafted)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageIntegration_SourceUnavailable"
                        .Translate());
            }

            if (!MorganTacticalDispatchAuthorization.HasPurchased(
                    story.requiredMorganGrantField))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageIntegration_PurchaseRequired"
                        .Translate());
            }

            ThingDef targetDef = ResolveTargetDef(story, target);
            if (targetDef == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageIntegration_Unavailable"
                        .Translate());
            }

            if (story.integrationTargetLineage != null
                && (target == null
                    || !progress.HasActiveOriginal(
                        target,
                        story.integrationTargetLineage)
                    || target == source
                    || target.Spawned != true
                    || target.Map != source.Map
                    || target.Faction != Faction.OfPlayer
                    || target.Dead
                    || target.Downed
                    || target.Drafted))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageIntegration_TargetUnavailable"
                        .Translate(
                            story.integrationTargetLineage?.LabelCap ?? "?"));
            }

            if (story.requiredOriginals != null)
            {
                IReadOnlyList<MaidnoidOriginalRecord> records =
                    progress.OriginalRecords;
                for (int lineageIndex = 0;
                    lineageIndex < story.requiredOriginals.Count;
                    lineageIndex++)
                {
                    MaidnoidOriginalLineageDef lineage =
                        story.requiredOriginals[lineageIndex];
                    MaidnoidOriginalRecord record = null;
                    for (int recordIndex = 0;
                        recordIndex < records.Count;
                        recordIndex++)
                    {
                        if (records[recordIndex]?.Lineage == lineage)
                        {
                            record = records[recordIndex];
                            break;
                        }
                    }

                    Pawn participant = record?.Pawn;
                    if (record?.State != MaidnoidOriginalState.Active
                        || participant?.Spawned != true
                        || participant.Map != source.Map
                        || participant.Faction != Faction.OfPlayer
                        || participant.Dead
                        || participant.Downed
                        || participant.Drafted)
                    {
                        return new AcceptanceReport(
                            "MaidnoidAdventures_LineageIntegration_RequiredOriginal"
                                .Translate(lineage?.LabelCap ?? "?"));
                    }
                }
            }

            Pawn overseer = source.GetOverseer();
            if (overseer == null
                || (target != null && target.GetOverseer() != overseer))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageIntegration_SameController"
                        .Translate());
            }

            Pawn_MechanitorTracker tracker = overseer.mechanitor;
            int current = Mathf.RoundToInt(
                source.GetStatValue(StatDefOf.BandwidthCost));
            int wanted = Mathf.RoundToInt(
                targetDef.GetStatValueAbstract(StatDefOf.BandwidthCost));
            int delta = wanted - current;
            int free = tracker == null
                ? 0
                : tracker.TotalBandwidth - tracker.UsedBandwidth;
            if (tracker == null || delta > free)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoBandwidth".Translate(
                        Mathf.Max(0, delta),
                        free));
            }

            if (!overseer.Spawned
                || overseer.Map != source.Map
                || overseer.Dead
                || overseer.Downed
                || overseer.Drafted
                || overseer.InMentalState
                || overseer.health?.capacities?.CapableOf(
                    PawnCapacityDefOf.Manipulation) != true
                || !overseer.CanReserveAndReach(
                    source,
                    PathEndMode.Touch,
                    Danger.Some)
                || (target != null
                    && !overseer.CanReserveAndReach(
                        target,
                        PathEndMode.Touch,
                        Danger.Some)))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_ControllerUnavailable"
                        .Translate());
            }

            return true;
        }

        internal static MaidnoidSideStoryDef StoryFromJob(Job job)
        {
            if (job == null)
            {
                return null;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story?.integrationFrom != null
                    && story.shortHash == (ushort)job.count)
                {
                    return story;
                }
            }

            return null;
        }

        internal static bool Execute(
            MaidnoidSideStoryDef story,
            Pawn source,
            Pawn target)
        {
            AcceptanceReport report = CanIntegrate(story, source, target);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason,
                    source,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            Pawn replacement = MaidnoidPawnReplacementService
                .ReplaceIntegrated(
                    source,
                    ResolveTargetDef(story, target),
                    story.primaryLineage);
            if (replacement == null)
            {
                Messages.Message(
                    "MaidnoidAdventures_LineageIntegration_Failed".Translate(),
                    source,
                    MessageTypeDefOf.RejectInput,
                    false);
                return false;
            }

            Messages.Message(
                "MaidnoidAdventures_LineageIntegration_Done".Translate(
                    replacement.LabelShortCap,
                    replacement.def.LabelCap),
                replacement,
                MessageTypeDefOf.PositiveEvent,
                false);
            return true;
        }

        private static Pawn FindTarget(MaidnoidSideStoryDef story)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (story?.integrationTargetLineage == null || progress == null)
            {
                return null;
            }

            IReadOnlyList<MaidnoidOriginalRecord> records =
                progress.OriginalRecords;
            for (int index = 0; index < records.Count; index++)
            {
                MaidnoidOriginalRecord record = records[index];
                if (record?.Lineage == story.integrationTargetLineage
                    && record.State == MaidnoidOriginalState.Active)
                {
                    return record.Pawn;
                }
            }

            return null;
        }

        private static ThingDef ResolveTargetDef(
            MaidnoidSideStoryDef story,
            Pawn target)
        {
            if (story == null)
            {
                return null;
            }

            if (story.integrationTo != null)
            {
                return story.integrationTo;
            }

            return target?.def
                ?? (story.integrationTargetLineage?.forms.NullOrEmpty() == false
                    ? story.integrationTargetLineage.forms[0]
                    : null);
        }

        private static void Confirm(
            MaidnoidSideStoryDef story,
            Pawn source)
        {
            Pawn target = FindTarget(story);
            ThingDef targetDef = ResolveTargetDef(story, target);
            AcceptanceReport report = CanIntegrate(story, source, target);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason,
                    source,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            string confirmation = target == null
                ? "MaidnoidAdventures_LineageIntegration_AuthorizationConfirm"
                    .Translate(
                        source.LabelShortCap,
                        targetDef?.LabelCap ?? "?")
                : "MaidnoidAdventures_LineageIntegration_Confirm".Translate(
                    source.LabelShortCap,
                    target.LabelShortCap,
                    targetDef?.LabelCap ?? "?");
            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    confirmation,
                    delegate { StartJob(story, source, target); },
                    destructive: false));
        }

        private static void StartJob(
            MaidnoidSideStoryDef story,
            Pawn source,
            Pawn target)
        {
            AcceptanceReport report = CanIntegrate(story, source, target);
            Pawn overseer = source?.GetOverseer();
            JobDef jobDef = MaidnoidAdventuresDefOf
                .MaidnoidAdventures_IntegrateMaidnoidLineage;
            if (!report.Accepted || overseer?.jobs == null || jobDef == null)
            {
                Messages.Message(
                    report.Accepted
                        ? "MaidnoidAdventures_LineageIntegration_Failed"
                            .Translate()
                        : report.Reason,
                    source,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job job = target == null
                ? JobMaker.MakeJob(jobDef, source)
                : JobMaker.MakeJob(jobDef, source, target);
            job.count = story.shortHash;
            job.playerForced = true;
            overseer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public sealed class JobDriver_IntegrateMaidnoidLineage : JobDriver
    {
        private const int IntegrationTicks = 1200;
        private const int HoldExpiryTicks = IntegrationTicks + 15000;

        private Pawn Source => job.GetTarget(TargetIndex.A).Pawn;
        private Pawn Target => job.GetTarget(TargetIndex.B).Pawn;
        private bool HasTargetPawn => Target != null;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(Source, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }

            return !HasTargetPawn
                || pawn.Reserve(Target, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Source?.GetOverseer() != pawn
                || Source.Dead
                || Source.Downed
                || Source.Drafted
                || (HasTargetPawn
                    && (Target.GetOverseer() != pawn
                        || Target.Dead
                        || Target.Downed
                        || Target.Drafted)));

            if (HasTargetPawn)
            {
                this.FailOnDespawnedOrNull(TargetIndex.B);
            }

            AddFinishAction(delegate(JobCondition _)
            {
                MaidnoidDeliveryUtility.ReleaseRecipient(Source, pawn);
                if (HasTargetPawn)
                {
                    MaidnoidDeliveryUtility.ReleaseRecipient(Target, pawn);
                }
            });

            yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                pawn,
                () => Source,
                HoldExpiryTicks,
                playerForced: true);
            if (HasTargetPawn)
            {
                yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                    pawn,
                    () => Target,
                    HoldExpiryTicks,
                    playerForced: true);
            }
            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil integrate = Toils_General.Wait(
                IntegrationTicks,
                TargetIndex.A);
            integrate.WithProgressBarToilDelay(TargetIndex.A);
            integrate.handlingFacing = true;
            yield return integrate;

            Toil finish = ToilMaker.MakeToil("IntegrateMaidnoidLineage");
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            finish.initAction = delegate
            {
                MaidnoidSideStoryDef story =
                    MaidnoidLineageIntegrationUtility.StoryFromJob(job);
                if (story == null
                    || !MaidnoidLineageIntegrationUtility.Execute(
                        story,
                        Source,
                        Target))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            yield return finish;
        }
    }
}
