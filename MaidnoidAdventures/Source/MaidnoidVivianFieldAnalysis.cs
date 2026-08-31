using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using VEF.Storyteller;
using Verse;
using Verse.AI;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal static class MaidnoidResearchSubmissionRouter
    {
        public static bool IsSubmissionQuestActive =>
            MaidnoidDossierTrialUtility.IsActive
            || MaidnoidFieldAnalysisUtility.IsActive
            || MaidnoidVivianDirectLinkReviewUtility.IsActive;

        public static void NotifyDossiersSubmitted(int count)
        {
            if (count <= 0)
            {
                return;
            }

            MaidnoidDossierTrialUtility.NotifyDossiersSubmitted(count);
            MaidnoidFieldAnalysisUtility.NotifyDossiersSubmitted(count);
            MaidnoidVivianDirectLinkReviewUtility
                .NotifyDossiersSubmitted(count);
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const int VivianFieldAnalysisPreparationTicks = 120000;

        private int vivianFieldAnalysisReadyTick;
        private bool vivianFieldAnalysisReadyNotified;

        internal bool ShouldShowVivianFieldAnalysisRequest =>
            IsScenario
            && HasMilestone(MaidnoidMilestone.VivianDossierTrialCompleted)
            && !HasMilestone(MaidnoidMilestone.VivianFieldAnalysisRequested)
            && !HasMilestone(MaidnoidMilestone.VivianFieldAnalysisCompleted);

        internal int VivianFieldAnalysisTicksRemaining
        {
            get
            {
                if (!ShouldShowVivianFieldAnalysisRequest)
                {
                    return 0;
                }

                int currentTick = Find.TickManager?.TicksGame ?? 0;
                return System.Math.Max(
                    0,
                    vivianFieldAnalysisReadyTick - currentTick);
            }
        }

        internal bool CanRequestVivianFieldAnalysis =>
            ShouldShowVivianFieldAnalysisRequest
            && VivianFieldAnalysisTicksRemaining <= 0;

        private void ExposeVivianFieldAnalysis()
        {
            Scribe_Values.Look(
                ref vivianFieldAnalysisReadyTick,
                "maidnoidVivianFieldAnalysisReadyTick",
                0);
            Scribe_Values.Look(
                ref vivianFieldAnalysisReadyNotified,
                "maidnoidVivianFieldAnalysisReadyNotified",
                false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit
                && ShouldShowVivianFieldAnalysisRequest
                && vivianFieldAnalysisReadyTick <= 0)
            {
                BeginVivianFieldAnalysisPreparation();
            }
        }

        internal void BeginVivianFieldAnalysisPreparation()
        {
            if (!ShouldShowVivianFieldAnalysisRequest
                || vivianFieldAnalysisReadyTick > 0)
            {
                return;
            }

            int currentTick = Find.TickManager?.TicksGame ?? 0;
            vivianFieldAnalysisReadyTick =
                currentTick + VivianFieldAnalysisPreparationTicks;
            vivianFieldAnalysisReadyNotified = false;
        }

        internal bool TryRequestVivianFieldAnalysis()
        {
            if (!CanRequestVivianFieldAnalysis)
            {
                return false;
            }

            bool requested = TryCompleteMilestone(
                MaidnoidMilestone.VivianFieldAnalysisRequested);
            if (requested)
            {
                MaidnoidFieldAnalysisUtility.TrySchedule();
            }

            return requested;
        }

        internal void DebugMakeVivianFieldAnalysisReady()
        {
            if (ShouldShowVivianFieldAnalysisRequest)
            {
                vivianFieldAnalysisReadyTick =
                    Find.TickManager?.TicksGame ?? 0;
                vivianFieldAnalysisReadyNotified = false;
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            TickOriginalBackups();
            TickChapterZeroNegotiation();
            TickVivianDirectLinkReview();
            TickOrbitalReturnEnding();

            if (vivianFieldAnalysisReadyNotified
                || !ShouldShowVivianFieldAnalysisRequest
                || VivianFieldAnalysisTicksRemaining > 0
                || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            vivianFieldAnalysisReadyNotified = true;
            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_FieldAnalysis_ReadyLetterLabel"
                    .Translate(),
                "MaidnoidAdventures_FieldAnalysis_ReadyLetterText"
                    .Translate(),
                LetterDefOf.NeutralEvent);
        }
    }

    internal static class MaidnoidFieldAnalysisUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianFieldAnalysis";

        private const string RequestJobDefName =
            "MaidnoidAdventures_RequestVivianFieldAnalysis";

        private static JobDef requestJobDef;

        public static bool IsActive => FindActiveQuest() != null;

        public static JobDef RequestJobDef =>
            requestJobDef ??=
                DefDatabase<JobDef>.GetNamedSilentFail(
                    RequestJobDefName);

        public static bool IsVivianRequestEndpoint(Thing endpoint)
        {
            Pawn vivian = endpoint as Pawn;
            return vivian?.Faction == Faction.OfPlayer
                && VivianResearchUtility.IsSupportedVivian(vivian)
                && vivian.Spawned
                && !vivian.Dead
                && !vivian.Downed;
        }

        public static bool IsUsableRequestEndpoint(Thing endpoint)
        {
            return MaidnoidDossierTrialUtility.IsPoweredComms(endpoint)
                || IsVivianRequestEndpoint(endpoint);
        }

        public static FloatMenuOption CreateRequestOption(
            Pawn worker,
            Thing endpoint,
            string label)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (endpoint?.def?.defName == "CommsConsole"
                && !MaidnoidDossierTrialUtility.IsPoweredComms(endpoint))
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_FieldAnalysis_NoPower"
                            .Translate()
                        + ")",
                    null);
            }

            int remaining = progress?.VivianFieldAnalysisTicksRemaining ?? 0;
            if (remaining > 0)
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_FieldAnalysis_Preparing"
                            .Translate(
                                GenDate.ToStringTicksToPeriodVerbose(
                                    remaining))
                        + ")",
                    null);
            }

            if (!worker.CanReserveAndReach(
                    endpoint,
                    PathEndMode.Touch,
                    Danger.Deadly))
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "CannotReach".Translate()
                        + ")",
                    null);
            }

            return new FloatMenuOption(
                label,
                delegate
                {
                    JobDef jobDef = RequestJobDef;
                    if (jobDef == null
                        || progress?.CanRequestVivianFieldAnalysis != true
                        || !IsUsableRequestEndpoint(endpoint))
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(jobDef, endpoint);
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                endpoint);
        }

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisRequested)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted))
            {
                return false;
            }

            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    QuestDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }

        public static Quest FindActiveQuest()
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    QuestDefName);
            List<Quest> quests =
                Find.QuestManager?.QuestsListForReading;
            if (questDef == null || quests == null)
            {
                return null;
            }

            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest?.root == questDef
                    && quest.State == QuestState.Ongoing)
                {
                    return quest;
                }
            }

            return null;
        }

        public static void NotifyDossiersSubmitted(int count)
        {
            Quest quest = FindActiveQuest();
            if (quest == null)
            {
                return;
            }

            IReadOnlyList<QuestPart> parts =
                quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index]
                    is QuestPart_MaidnoidVivianFieldAnalysis part)
                {
                    part.NotifyDossiersSubmitted(count);
                    return;
                }
            }
        }
    }

    public sealed class QuestPart_MaidnoidVivianFieldAnalysis
        : QuestPartActivable
    {
        public int requiredDossiers = 10;

        private int submittedDossiers;
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_FieldAnalysis_Complete".Translate()
                : "MaidnoidAdventures_FieldAnalysis_Progress".Translate(
                    submittedDossiers,
                    requiredDossiers);

        public void NotifyDossiersSubmitted(int count)
        {
            if (completed || count <= 0)
            {
                return;
            }

            submittedDossiers = System.Math.Min(
                requiredDossiers,
                submittedDossiers + count);
            if (submittedDossiers >= requiredDossiers)
            {
                CompleteAnalysis();
                return;
            }

            Messages.Message(
                "MaidnoidAdventures_FieldAnalysis_Submitted".Translate(
                    submittedDossiers,
                    requiredDossiers),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        public void CompleteAnalysis()
        {
            if (completed)
            {
                return;
            }

            submittedDossiers = requiredDossiers;
            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref requiredDossiers,
                "requiredDossiers",
                10);
            Scribe_Values.Look(
                ref submittedDossiers,
                "submittedDossiers",
                0);
            Scribe_Values.Look(
                ref completed,
                "completed",
                false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            requiredDossiers = 1;
        }
    }

    public sealed class QuestNode_MaidnoidVivianFieldAnalysis
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int requiredDossiers = 10;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisRequested)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidVivianFieldAnalysis
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                requiredDossiers = requiredDossiers
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class FloatMenuOptionProvider_RequestVivianFieldAnalysis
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
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            Pawn worker = context.FirstSelectedPawn;
            if (progress?.ShouldShowVivianFieldAnalysisRequest != true
                || clickedThing?.def?.defName != "CommsConsole"
                || clickedThing.Faction != Faction.OfPlayer
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            string label =
                "MaidnoidAdventures_FieldAnalysis_Request".Translate();
            yield return MaidnoidFieldAnalysisUtility.CreateRequestOption(
                worker,
                clickedThing,
                label);
        }
    }

    public sealed class
        FloatMenuOptionProvider_RequestVivianFieldAnalysisFromVivian
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            Pawn worker = context.FirstSelectedPawn;
            if (progress?.ShouldShowVivianFieldAnalysisRequest != true
                || !MaidnoidFieldAnalysisUtility
                    .IsVivianRequestEndpoint(clickedPawn)
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            string label =
                "MaidnoidAdventures_FieldAnalysis_RequestVivian"
                    .Translate(clickedPawn.LabelShort);
            yield return MaidnoidFieldAnalysisUtility.CreateRequestOption(
                worker,
                clickedPawn,
                label);
        }
    }

    public sealed class JobDriver_RequestVivianFieldAnalysis : JobDriver
    {
        private const int RequestTicks = 180;

        private Thing RequestEndpoint =>
            job.GetTarget(TargetIndex.A).Thing;

        private Pawn VivianEndpoint =>
            RequestEndpoint as Pawn;

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            return pawn.Reserve(
                RequestEndpoint,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(
                () => !MaidnoidFieldAnalysisUtility
                        .IsUsableRequestEndpoint(RequestEndpoint)
                    || MaidnoidCampaignUtility.Progress
                        ?.CanRequestVivianFieldAnalysis != true);

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            if (VivianEndpoint != null)
            {
                yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                    pawn,
                    () => VivianEndpoint);
            }

            Toil request = Toils_General.Wait(
                RequestTicks,
                TargetIndex.A);
            request.WithProgressBarToilDelay(TargetIndex.A);
            request.handlingFacing = true;
            request.tickAction = delegate
            {
                if (RequestEndpoint != null)
                {
                    pawn.rotationTracker.FaceTarget(RequestEndpoint);
                    VivianEndpoint?.rotationTracker.FaceTarget(pawn);
                }
            };
            if (VivianEndpoint != null)
            {
                MaidnoidDeliveryUtility.AttachRelease(
                    request,
                    pawn,
                    () => VivianEndpoint);
            }
            yield return request;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                if (MaidnoidCampaignUtility.Progress
                    ?.TryRequestVivianFieldAnalysis() != true)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Pawn vivian = VivianEndpoint;
                Messages.Message(
                    vivian != null
                        ? "MaidnoidAdventures_FieldAnalysis_RequestedVivian"
                            .Translate(
                                pawn.LabelShort,
                                vivian.LabelShort)
                        : "MaidnoidAdventures_FieldAnalysis_Requested"
                            .Translate(pawn.LabelShort),
                    new LookTargets(pawn, RequestEndpoint),
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public static class MaidnoidVivianFieldAnalysisDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 4편: 현장 분석 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            progress?.DebugMakeVivianFieldAnalysisReady();
            bool requested =
                progress?.TryRequestVivianFieldAnalysis() == true;
            Messages.Message(
                requested
                    ? "MaidnoidAdventures_FieldAnalysis_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_FieldAnalysis_DebugIssueFailed"
                        .Translate(),
                requested
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 4편: 현장 분석 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest = MaidnoidFieldAnalysisUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidVivianFieldAnalysis part)
                    {
                        part.CompleteAnalysis();
                        Messages.Message(
                            "MaidnoidAdventures_FieldAnalysis_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_FieldAnalysis_DebugNoQuest"
                    .Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
