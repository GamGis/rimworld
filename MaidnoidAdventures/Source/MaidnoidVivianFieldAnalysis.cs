using System.Collections.Generic;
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

        // 진행 중인 스토리 제출 임무가 아직 받아야 하는 기록 수. 없으면 0.
        // 0-3은 1권, 0-4는 3권, 재심사는 10권으로 요구량이 달라서, 궤도 전송과
        // 직접 전달이 일반 10권 묶음 대신 이 값에 맞춰 필요한 만큼만 소비한다.
        public static int RemainingStoryDossiers
        {
            get
            {
                int remaining = MaidnoidDossierTrialUtility.RemainingDossiers();
                if (remaining > 0)
                {
                    return remaining;
                }

                remaining = MaidnoidFieldAnalysisUtility.RemainingDossiers();
                if (remaining > 0)
                {
                    return remaining;
                }

                return MaidnoidVivianDirectLinkReviewUtility.RemainingDossiers();
            }
        }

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
                MaidnoidCampaignQuestScheduler.EnsureScheduled(
                    MaidnoidFieldAnalysisUtility.QuestDefName);
            }

            return requested;
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            TickOriginalBackups();
            TickChapterZeroNegotiation();
            TickVivianDirectLinkReview();
            TickOrbitalReturnEnding();
            TickLoreDocumentRewards();
            TickCampaignQuestScheduling();
            TickSortieHoundEscape();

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

        private void TickCampaignQuestScheduling()
        {
            // 정상 완료 직후 예약이 성공하면 아무 변화도 없다. 예약이 통째로
            // 빠진 저장만 반나절에 한 번 다시 VEF 체인에 넣는다.
            const int reconciliationIntervalTicks = 30000;
            // 도착 지연은 최소 15,000틱이라 250틱마다 맞추면 먼저 도착하는
            // 쪽보다 항상 앞선다.
            if (IsScenario && Find.TickManager.TicksGame % 250 == 0)
            {
                MaidnoidCampaignQuestScheduler.AlignGroupedArrivals();
            }

            if (Find.TickManager.TicksGame % reconciliationIntervalTicks != 0
                || !IsScenario)
            {
                return;
            }

            MaidnoidCampaignQuestScheduler
                .ReconcileEligibleCampaignQuests();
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
            FindActivePart()?.NotifyDossiersSubmitted(count);
        }

        public static int RemainingDossiers()
        {
            return FindActivePart()?.RemainingDossiers ?? 0;
        }

        private static QuestPart_MaidnoidVivianFieldAnalysis FindActivePart()
        {
            Quest quest = FindActiveQuest();
            if (quest == null)
            {
                return null;
            }

            IReadOnlyList<QuestPart> parts =
                quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index]
                    is QuestPart_MaidnoidVivianFieldAnalysis part)
                {
                    return part;
                }
            }

            return null;
        }
    }

    public sealed class QuestPart_MaidnoidVivianFieldAnalysis
        : QuestPartActivable
    {
        // 0-4는 손상된 전투 로그의 세 모순(센서 기록, 지휘 명령 시각, 처분 내역)을
        // 한 권씩 재구성하는 임무다. 0-3의 1권, 재심사의 10권과 규모를 구분한다.
        public const int DefaultRequiredDossiers = 3;

        public int requiredDossiers = DefaultRequiredDossiers;

        private int submittedDossiers;
        private bool completed;

        public int RemainingDossiers =>
            completed || State != QuestPartState.Enabled
                ? 0
                : System.Math.Max(0, requiredDossiers - submittedDossiers);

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

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            // 10권 기준으로 저장된 진행 중 퀘스트를 3권으로 낮추면 이미 3권 이상
            // 제출한 상태일 수 있다. 제출 신호를 기다리지 않고 여기서 마무리한다.
            if (!completed
                && State == QuestPartState.Enabled
                && submittedDossiers >= requiredDossiers
                && Find.TickManager.TicksGame % 250 == quest.id % 250)
            {
                CompleteAnalysis();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref requiredDossiers,
                "requiredDossiers",
                DefaultRequiredDossiers);
            Scribe_Values.Look(
                ref submittedDossiers,
                "submittedDossiers",
                0);
            Scribe_Values.Look(
                ref completed,
                "completed",
                false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit
                && requiredDossiers > DefaultRequiredDossiers)
            {
                requiredDossiers = DefaultRequiredDossiers;
                submittedDossiers = System.Math.Min(
                    submittedDossiers,
                    requiredDossiers);
            }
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
        public int requiredDossiers =
            QuestPart_MaidnoidVivianFieldAnalysis.DefaultRequiredDossiers;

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
}
