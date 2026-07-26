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
            || MaidnoidFieldAnalysisUtility.IsActive;

        public static void NotifyDossierSubmitted()
        {
            MaidnoidDossierTrialUtility.NotifyDossierSubmitted();
            MaidnoidFieldAnalysisUtility.NotifyDossierSubmitted();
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

        public static void NotifyDossierSubmitted()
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
                    part.NotifyDossierSubmitted();
                    return;
                }
            }
        }
    }

    public sealed class QuestPart_MaidnoidVivianFieldAnalysis
        : QuestPartActivable
    {
        public int requiredDossiers = 3;

        private int submittedDossiers;
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_FieldAnalysis_Complete".Translate()
                : "MaidnoidAdventures_FieldAnalysis_Progress".Translate(
                    submittedDossiers,
                    requiredDossiers);

        public void NotifyDossierSubmitted()
        {
            if (completed)
            {
                return;
            }

            submittedDossiers++;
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
                3);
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
        public int requiredDossiers = 3;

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
            if (!MaidnoidDossierTrialUtility.IsPoweredComms(clickedThing))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_FieldAnalysis_NoPower"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            int remaining = progress.VivianFieldAnalysisTicksRemaining;
            if (remaining > 0)
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_FieldAnalysis_Preparing"
                            .Translate(
                                GenDate.ToStringTicksToPeriodVerbose(
                                    remaining))
                        + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    JobDef jobDef =
                        MaidnoidFieldAnalysisUtility.RequestJobDef;
                    if (jobDef == null
                        || !progress.CanRequestVivianFieldAnalysis)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(jobDef, clickedThing);
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedThing);
        }
    }

    public sealed class JobDriver_RequestVivianFieldAnalysis : JobDriver
    {
        private const int RequestTicks = 180;

        private Thing CommsConsole =>
            job.GetTarget(TargetIndex.A).Thing;

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            return pawn.Reserve(
                CommsConsole,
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
                () => !MaidnoidDossierTrialUtility.IsPoweredComms(
                        CommsConsole)
                    || MaidnoidCampaignUtility.Progress
                        ?.CanRequestVivianFieldAnalysis != true);

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil request = Toils_General.Wait(
                RequestTicks,
                TargetIndex.A);
            request.WithProgressBarToilDelay(TargetIndex.A);
            request.handlingFacing = true;
            request.tickAction = delegate
            {
                if (CommsConsole != null)
                {
                    pawn.rotationTracker.FaceTarget(CommsConsole);
                }
            };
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

                Messages.Message(
                    "MaidnoidAdventures_FieldAnalysis_Requested"
                        .Translate(pawn.LabelShort),
                    new LookTargets(pawn, CommsConsole),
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
            "0장 후속: 현장 분석 발행",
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
            "0장 후속: 현장 분석 즉시 완료",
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
