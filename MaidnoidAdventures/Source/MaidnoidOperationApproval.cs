using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal enum MaidnoidOperationApprovalKind
    {
        None,
        SortieFront,
        AzurAirspace,
        ChapterReport
    }

    internal sealed class MaidnoidOperationApprovalContext
    {
        public MaidnoidOperationApprovalKind Kind;
        public TaggedString Label;
        public QuestPart_MaidnoidSortieFrontReport Sortie;
        public QuestPart_MaidnoidAzurAirspaceReport Azur;
        public QuestPart_MaidnoidChapterReport Chapter;
    }

    internal static class MaidnoidOperationApprovalUtility
    {
        private const string JobDefName =
            "MaidnoidAdventures_ApproveOperation";

        private static JobDef jobDef;

        internal static FloatMenuOption CreateOption(
            Pawn worker,
            Thing endpoint)
        {
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || endpoint?.Map?.IsPlayerHome != true
                || !TryResolve(endpoint, out MaidnoidOperationApprovalContext context))
            {
                return null;
            }

            TaggedString rejection = TaggedString.Empty;
            if (endpoint.def?.defName
                    == MaidnoidMechlinkRelayUtility.RelayDefName
                && !MaidnoidMechlinkRelayUtility.IsOperational(endpoint))
            {
                rejection = "MaidnoidAdventures_MechlinkRelay_NoPower"
                    .Translate();
            }
            else if (context.Kind
                == MaidnoidOperationApprovalKind.ChapterReport)
            {
                context.Chapter.TryMarkReadyPreview(out rejection);
            }

            if (!rejection.NullOrEmpty())
            {
                return new FloatMenuOption(
                    context.Label + " (" + rejection + ")",
                    null);
            }

            PathEndMode endMode = EndModeFor(endpoint);
            if (endpoint != worker
                && !worker.CanReserveAndReach(
                    endpoint,
                    endMode,
                    Danger.Deadly))
            {
                return new FloatMenuOption(
                    context.Label + " (" + "CannotReach".Translate() + ")",
                    null);
            }

            if (ApprovalJobDef == null)
            {
                return new FloatMenuOption(context.Label, null);
            }

            return new FloatMenuOption(
                context.Label,
                delegate
                {
                    Job job = JobMaker.MakeJob(ApprovalJobDef, endpoint);
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                endpoint);
        }

        internal static bool TryApprove(
            Thing endpoint,
            out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (!TryResolve(
                    endpoint,
                    out MaidnoidOperationApprovalContext context))
            {
                return false;
            }

            if (endpoint.def?.defName
                    == MaidnoidMechlinkRelayUtility.RelayDefName
                && !MaidnoidMechlinkRelayUtility.IsOperational(endpoint))
            {
                rejection = "MaidnoidAdventures_MechlinkRelay_NoPower"
                    .Translate();
                return false;
            }

            switch (context.Kind)
            {
                case MaidnoidOperationApprovalKind.SortieFront:
                    return context.Sortie.TryMarkReady(endpoint.Map);
                case MaidnoidOperationApprovalKind.AzurAirspace:
                    return context.Azur.TryMarkReady(endpoint.Map);
                case MaidnoidOperationApprovalKind.ChapterReport:
                    if (!context.Chapter.TryMarkReady(
                            endpoint.Map,
                            out rejection))
                    {
                        return false;
                    }

                    Messages.Message(
                        "MaidnoidAdventures_ChapterReport_Ready".Translate(),
                        MessageTypeDefOf.PositiveEvent,
                        false);
                    return true;
                default:
                    return false;
            }
        }

        internal static PathEndMode EndModeFor(Thing endpoint)
        {
            return endpoint?.def?.hasInteractionCell == true
                ? PathEndMode.InteractionCell
                : PathEndMode.Touch;
        }

        private static bool TryResolve(
            Thing endpoint,
            out MaidnoidOperationApprovalContext context)
        {
            context = null;
            if (endpoint?.Map?.IsPlayerHome != true)
            {
                return false;
            }

            bool relay = endpoint.def?.defName
                == MaidnoidMechlinkRelayUtility.RelayDefName;
            Pawn endpointPawn = endpoint as Pawn;
            if (relay)
            {
                if (endpoint.Faction != Faction.OfPlayer)
                {
                    return false;
                }
            }
            else if (endpointPawn?.Faction != Faction.OfPlayer)
            {
                return false;
            }

            QuestPart_MaidnoidSortieFrontReport sortie =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidSortieFrontReport>(
                    MaidnoidSortieChapterQuestUtility
                        .FrontReportQuestDefName);
            bool sortieEndpoint = relay
                || (endpointPawn != null
                    && (SortieCoreUtility.IsSupportedSortie(endpointPawn)
                        || MaidnoidSortieChapterQuestUtility.HasMechlink(
                            endpointPawn)));
            if (sortie?.State == QuestPartState.Enabled && sortieEndpoint)
            {
                context = new MaidnoidOperationApprovalContext
                {
                    Kind = MaidnoidOperationApprovalKind.SortieFront,
                    Label = (relay
                        ? "MaidnoidAdventures_SortieFrontReport_ViaRelay"
                        : SortieCoreUtility.IsSupportedSortie(endpointPawn)
                            ? "MaidnoidAdventures_SortieFrontReport_ToSortie"
                            : "MaidnoidAdventures_SortieFrontReport_ViaMechlink")
                        .Translate(),
                    Sortie = sortie
                };
                return true;
            }

            QuestPart_MaidnoidAzurAirspaceReport azur =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidAzurAirspaceReport>(
                    MaidnoidAzurChapterTwoUtility.ReportQuestDefName);
            bool azurEndpoint = relay
                || (endpointPawn != null
                    && (MaidnoidAzurChapterTwoUtility.IsAzur(endpointPawn)
                        || MaidnoidSortieChapterQuestUtility.HasMechlink(
                            endpointPawn)));
            if (azur?.State == QuestPartState.Enabled && azurEndpoint)
            {
                context = new MaidnoidOperationApprovalContext
                {
                    Kind = MaidnoidOperationApprovalKind.AzurAirspace,
                    Label = (relay
                        ? "MaidnoidAdventures_AzurReport_ViaRelay"
                        : MaidnoidAzurChapterTwoUtility.IsAzur(endpointPawn)
                            ? "MaidnoidAdventures_AzurReport_ToAzur"
                            : "MaidnoidAdventures_AzurReport_ViaMechlink")
                        .Translate(),
                    Azur = azur
                };
                return true;
            }

            QuestPart_MaidnoidChapterReport chapter = relay
                ? FindActiveChapterReport()
                : FloatMenuOptionProvider_MaidnoidChapterReport
                    .FindActivePart(endpointPawn);
            if (chapter?.State == QuestPartState.Enabled)
            {
                context = new MaidnoidOperationApprovalContext
                {
                    Kind = MaidnoidOperationApprovalKind.ChapterReport,
                    Label = chapter.optionLabelKey.Translate(),
                    Chapter = chapter
                };
                return true;
            }

            return false;
        }

        private static QuestPart_MaidnoidChapterReport
            FindActiveChapterReport()
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return null;
            }

            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                Quest quest = quests[questIndex];
                if (quest?.State != QuestState.Ongoing)
                {
                    continue;
                }

                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidChapterReport report
                        && report.State == QuestPartState.Enabled)
                    {
                        return report;
                    }
                }
            }

            return null;
        }

        private static JobDef ApprovalJobDef =>
            jobDef ??= DefDatabase<JobDef>.GetNamedSilentFail(JobDefName);
    }

    public sealed class FloatMenuOptionProvider_MaidnoidRelayApproval
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Thing clickedThing,
            FloatMenuContext context)
        {
            if (clickedThing?.def?.defName
                != MaidnoidMechlinkRelayUtility.RelayDefName)
            {
                yield break;
            }

            FloatMenuOption option =
                MaidnoidOperationApprovalUtility.CreateOption(
                    context.FirstSelectedPawn,
                    clickedThing);
            if (option != null)
            {
                yield return option;
            }
        }
    }

    public sealed class JobDriver_MaidnoidApproveOperation : JobDriver
    {
        private const int ApprovalTicks = 180;

        private Thing Endpoint => job.GetTarget(TargetIndex.A).Thing;
        private Pawn PawnEndpoint => Endpoint as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (Endpoint == pawn)
            {
                return true;
            }

            return pawn.Reserve(
                Endpoint,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);

            if (Endpoint != pawn)
            {
                yield return Toils_Goto.GotoThing(
                    TargetIndex.A,
                    MaidnoidOperationApprovalUtility.EndModeFor(Endpoint));
            }

            if (PawnEndpoint != null && PawnEndpoint != pawn)
            {
                yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                    pawn,
                    () => PawnEndpoint);
            }

            Toil approve = Toils_General.Wait(
                ApprovalTicks,
                TargetIndex.A);
            approve.WithProgressBarToilDelay(TargetIndex.A);
            approve.handlingFacing = true;
            approve.tickAction = delegate
            {
                if (Endpoint != null)
                {
                    if (Endpoint != pawn)
                    {
                        pawn.rotationTracker.FaceTarget(Endpoint);
                        PawnEndpoint?.rotationTracker.FaceTarget(pawn);
                    }
                }
            };
            if (PawnEndpoint != null && PawnEndpoint != pawn)
            {
                MaidnoidDeliveryUtility.AttachRelease(
                    approve,
                    pawn,
                    () => PawnEndpoint);
            }
            yield return approve;

            Toil finish = ToilMaker.MakeToil(
                "CompleteMaidnoidOperationApproval");
            finish.initAction = delegate
            {
                if (MaidnoidOperationApprovalUtility.TryApprove(
                        Endpoint,
                        out TaggedString rejection))
                {
                    return;
                }

                if (!rejection.NullOrEmpty())
                {
                    Messages.Message(
                        rejection,
                        MessageTypeDefOf.RejectInput,
                        false);
                }
                EndJobWith(JobCondition.Incompletable);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
