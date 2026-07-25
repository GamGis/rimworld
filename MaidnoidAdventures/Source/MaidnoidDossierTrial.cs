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
    internal enum MaidnoidDossierTrialState
    {
        NeedStandardMechtech,
        NeedDesk,
        NeedDossier,
        Ready,
        Complete
    }

    internal static class MaidnoidDossierTrialUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianDossierTrial";

        private const string DossierDefName =
            "MaidnoidAdventures_ResearchDossier";
        private const string DeskDefName =
            "MaidnoidAdventures_ResearchDossierDesk";
        private const string TransmitJobDefName =
            "MaidnoidAdventures_TransmitVivianResearchDossier";
        private const string StandardMechtechDefName =
            "StandardMechtech";
        private const string CommsConsoleDefName =
            "CommsConsole";

        private static ThingDef dossierDef;
        private static ThingDef deskDef;
        private static JobDef transmitJobDef;
        private static ResearchProjectDef standardMechtechDef;

        public static ThingDef DossierDef =>
            dossierDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    DossierDefName);

        public static JobDef TransmitJobDef =>
            transmitJobDef ??=
                DefDatabase<JobDef>.GetNamedSilentFail(
                    TransmitJobDefName);

        public static bool IsActive =>
            FindActiveQuest() != null;

        public static MaidnoidDossierTrialState CurrentState()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.HasMilestone(
                    MaidnoidMilestone.VivianDossierTrialCompleted)
                == true)
            {
                return MaidnoidDossierTrialState.Complete;
            }

            ResearchProjectDef research =
                standardMechtechDef ??=
                    DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                        StandardMechtechDefName);
            if (research?.IsFinished != true)
            {
                return MaidnoidDossierTrialState.NeedStandardMechtech;
            }

            if (!AnyHomeMapHas(DeskDef))
            {
                return MaidnoidDossierTrialState.NeedDesk;
            }

            if (!AnyHomeMapHas(DossierDef))
            {
                return MaidnoidDossierTrialState.NeedDossier;
            }

            return MaidnoidDossierTrialState.Ready;
        }

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianProductionUnlocked)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianDossierTrialCompleted))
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

        public static bool IsPoweredComms(Thing thing)
        {
            return thing?.def?.defName == CommsConsoleDefName
                && thing.TryGetComp<CompPowerTrader>()?.PowerOn == true;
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
                if (parts[index] is QuestPart_MaidnoidDossierTrial part)
                {
                    part.CompleteTrial();
                    return;
                }
            }
        }

        private static ThingDef DeskDef =>
            deskDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    DeskDefName);

        private static bool AnyHomeMapHas(ThingDef thingDef)
        {
            List<Map> maps = Find.Maps;
            if (thingDef == null || maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome == true
                    && map.listerThings.ThingsOfDef(thingDef).Count > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed class QuestPart_MaidnoidDossierTrial
        : QuestPartActivable
    {
        private bool completed;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_DossierTrial_Complete"
                        .Translate();
                }

                switch (MaidnoidDossierTrialUtility.CurrentState())
                {
                    case MaidnoidDossierTrialState.NeedStandardMechtech:
                        return "MaidnoidAdventures_DossierTrial_NeedResearch"
                            .Translate();
                    case MaidnoidDossierTrialState.NeedDesk:
                        return "MaidnoidAdventures_DossierTrial_NeedDesk"
                            .Translate();
                    case MaidnoidDossierTrialState.NeedDossier:
                        return "MaidnoidAdventures_DossierTrial_NeedDossier"
                            .Translate();
                    case MaidnoidDossierTrialState.Ready:
                        return "MaidnoidAdventures_DossierTrial_Ready"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_DossierTrial_Complete"
                            .Translate();
                }
            }
        }

        public void CompleteTrial()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref completed,
                "completed",
                false);
        }
    }

    public sealed class QuestNode_MaidnoidDossierTrial : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianProductionUnlocked)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianDossierTrialCompleted)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidDossierTrial
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class FloatMenuOptionProvider_TransmitVivianDossier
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
            Pawn worker = context.FirstSelectedPawn;
            if (!MaidnoidDossierTrialUtility.IsActive
                || clickedThing?.def?.defName != "CommsConsole"
                || clickedThing.Faction != Faction.OfPlayer
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            string label =
                "MaidnoidAdventures_DossierTrial_Transmit".Translate();
            if (!MaidnoidDossierTrialUtility.IsPoweredComms(clickedThing))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_DossierTrial_NoPower"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            Thing dossier =
                VivianResearchUtility.FindReachableDossier(worker);
            if (dossier == null)
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_VivianResearch_NoDossier"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            if (!worker.CanReserveAndReach(
                    clickedThing,
                    PathEndMode.Touch,
                    Danger.Deadly))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "CannotReach".Translate()
                        + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    Thing reachableDossier =
                        VivianResearchUtility.FindReachableDossier(
                            worker);
                    JobDef jobDef =
                        MaidnoidDossierTrialUtility.TransmitJobDef;
                    if (reachableDossier == null || jobDef == null)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        jobDef,
                        reachableDossier,
                        clickedThing);
                    job.count = 1;
                    worker.jobs.TryTakeOrderedJob(
                        job,
                        JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedThing);
        }
    }

    public sealed class JobDriver_TransmitVivianResearchDossier
        : JobDriver
    {
        private const int TransmissionTicks = 360;

        private Thing Dossier =>
            job.GetTarget(TargetIndex.A).Thing;

        private Thing CommsConsole =>
            job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            return pawn.Reserve(
                    Dossier,
                    job,
                    1,
                    1,
                    null,
                    errorOnFailed)
                && pawn.Reserve(
                    CommsConsole,
                    job,
                    1,
                    -1,
                    null,
                    errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(
                () => !MaidnoidDossierTrialUtility.IsActive
                    || !MaidnoidDossierTrialUtility.IsPoweredComms(
                        CommsConsole));

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(
                TargetIndex.A,
                false,
                false,
                false);
            yield return Toils_Goto.GotoThing(
                TargetIndex.B,
                PathEndMode.Touch);

            Toil transmit = Toils_General.Wait(
                TransmissionTicks,
                TargetIndex.B);
            transmit.WithProgressBarToilDelay(TargetIndex.B);
            transmit.handlingFacing = true;
            transmit.tickAction = delegate
            {
                if (CommsConsole != null)
                {
                    pawn.rotationTracker.FaceTarget(CommsConsole);
                }
            };
            yield return transmit;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried == null
                    || carried.Destroyed
                    || !MaidnoidDossierTrialUtility.IsActive
                    || !MaidnoidDossierTrialUtility.IsPoweredComms(
                        CommsConsole))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Thing consumed = carried.SplitOff(1);
                consumed.Destroy(DestroyMode.Vanish);
                MaidnoidDossierTrialUtility.NotifyDossierSubmitted();
                FleckMaker.ThrowMetaIcon(
                    CommsConsole.Position,
                    CommsConsole.Map,
                    FleckDefOf.Heart);
                Messages.Message(
                    "MaidnoidAdventures_DossierTrial_Transmitted"
                        .Translate(pawn.LabelShort),
                    new LookTargets(pawn, CommsConsole),
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public static class MaidnoidDossierTrialDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 후속: 연구 협력 시험 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled =
                MaidnoidDossierTrialUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_DossierTrial_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_DossierTrial_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 후속: 연구 협력 시험 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            if (MaidnoidDossierTrialUtility.IsActive)
            {
                MaidnoidDossierTrialUtility.NotifyDossierSubmitted();
                Messages.Message(
                    "MaidnoidAdventures_DossierTrial_DebugCompleted"
                        .Translate(),
                    MessageTypeDefOf.PositiveEvent,
                    false);
                return;
            }

            Messages.Message(
                "MaidnoidAdventures_DossierTrial_DebugNoQuest"
                    .Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
