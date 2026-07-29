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
        NeedTradeBeacon,
        NeedDossierInBeaconRange,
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

            if (AnyHomeMapHasSubmissionRoute())
            {
                return MaidnoidDossierTrialState.Ready;
            }

            if (!AnyHomeMapHasPoweredTradeBeacon())
            {
                return MaidnoidDossierTrialState.NeedTradeBeacon;
            }

            return MaidnoidDossierTrialState.NeedDossierInBeaconRange;
        }

        public static Thing FindTransmitDossier(Map map)
        {
            if (map == null || DossierDef == null)
            {
                return null;
            }

            foreach (Building_OrbitalTradeBeacon beacon
                in Building_OrbitalTradeBeacon.AllPowered(map))
            {
                foreach (IntVec3 cell in beacon.TradeableCells)
                {
                    List<Thing> things = cell.GetThingList(map);
                    for (int index = 0; index < things.Count; index++)
                    {
                        Thing thing = things[index];
                        if (thing?.def == DossierDef
                            && !thing.Destroyed)
                        {
                            return thing;
                        }
                    }
                }
            }

            return null;
        }

        public static bool HasPoweredTradeBeacon(Map map)
        {
            if (map == null)
            {
                return false;
            }

            foreach (Building_OrbitalTradeBeacon unused
                in Building_OrbitalTradeBeacon.AllPowered(map))
            {
                return true;
            }

            return false;
        }

        private static bool AnyHomeMapHasSubmissionRoute()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                if (FindTransmitDossier(map) != null
                    || HasLocalSteelVivianAndDossier(map))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AnyHomeMapHasPoweredTradeBeacon()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome == true
                    && HasPoweredTradeBeacon(map))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasLocalSteelVivianAndDossier(Map map)
        {
            if (map?.mapPawns?.AllPawnsSpawned == null
                || DossierDef == null
                || map.listerThings.ThingsOfDef(DossierDef).Count == 0)
            {
                return false;
            }

            IReadOnlyList<Pawn> pawns =
                map.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && VivianResearchUtility.IsSupportedVivian(pawn))
                {
                    return true;
                }
            }

            return false;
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
                    case MaidnoidDossierTrialState.NeedTradeBeacon:
                        return "MaidnoidAdventures_DossierTrial_NeedTradeBeacon"
                            .Translate();
                    case MaidnoidDossierTrialState.NeedDossierInBeaconRange:
                        return "MaidnoidAdventures_DossierTrial_NeedBeaconRange"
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
            if (!MaidnoidResearchSubmissionRouter.IsSubmissionQuestActive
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

            if (!MaidnoidDossierTrialUtility.HasPoweredTradeBeacon(
                    worker.Map))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_DossierTrial_NoTradeBeacon"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            if (MaidnoidDossierTrialUtility.FindTransmitDossier(
                    worker.Map) == null)
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_DossierTrial_NoBeaconDossier"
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
                    JobDef jobDef =
                        MaidnoidDossierTrialUtility.TransmitJobDef;
                    if (jobDef == null
                        || MaidnoidDossierTrialUtility
                            .FindTransmitDossier(worker.Map) == null)
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        jobDef,
                        clickedThing);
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
                () => !MaidnoidResearchSubmissionRouter
                    .IsSubmissionQuestActive
                    || !MaidnoidDossierTrialUtility.IsPoweredComms(
                        CommsConsole));

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil transmit = Toils_General.Wait(
                TransmissionTicks,
                TargetIndex.A);
            transmit.WithProgressBarToilDelay(TargetIndex.A);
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
                Thing dossier =
                    MaidnoidDossierTrialUtility.FindTransmitDossier(
                        CommsConsole?.Map);
                if (dossier == null
                    || !MaidnoidResearchSubmissionRouter
                        .IsSubmissionQuestActive
                    || !MaidnoidDossierTrialUtility.IsPoweredComms(
                        CommsConsole))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Thing consumed = dossier.SplitOff(1);
                consumed.Destroy(DestroyMode.Vanish);
                bool credited =
                    VivianResearchUtility.TrySubmitOrbitalDossier(
                        CommsConsole.Map,
                        out Pawn creditedVivian,
                        out Comp_VivianResearchProgress creditedProgress);
                Messages.Message(
                    credited
                        ? "MaidnoidAdventures_DossierTrial_TransmittedCredited"
                            .Translate(
                                pawn.LabelShort,
                                creditedVivian.LabelShort,
                                creditedProgress.SubmittedDossiers,
                                Comp_VivianResearchProgress
                                    .MaxSubmittedDossiers)
                        : "MaidnoidAdventures_DossierTrial_Transmitted"
                            .Translate(pawn.LabelShort),
                    credited
                        ? new LookTargets(
                            pawn,
                            CommsConsole,
                            creditedVivian)
                        : new LookTargets(pawn, CommsConsole),
                    MessageTypeDefOf.PositiveEvent,
                    false);
                if (credited)
                {
                    VivianResearchUtility.NotifySubmissionMilestone(
                        creditedVivian,
                        creditedProgress);
                }
                else
                {
                    // 현지 스틸비비안이 없는 0장 분기도 ST-00 궤도 회선에
                    // 기록을 제출할 수 있어야 한다. 현지 수령자가 있으면
                    // Comp가 이미 라우터에 알리므로 여기서는 실패 시에만
                    // 퀘스트 제출로 계산해 중복 증가를 막는다.
                    MaidnoidResearchSubmissionRouter
                        .NotifyDossierSubmitted();
                }
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public static class MaidnoidDossierTrialDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 3편: 연구 협력 시험 발행",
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
            "0장 3편: 연구 협력 시험 즉시 완료",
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
