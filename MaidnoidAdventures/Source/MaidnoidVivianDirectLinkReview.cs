using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.AI;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal enum MaidnoidVivianReviewChannelState
    {
        Ready,
        NeedMechanitor,
        NeedComms,
        NeedLargeGestator,
        NeedSameMap
    }

    internal static class MaidnoidVivianDirectLinkReviewUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianDirectLinkReview";

        private const string RequestJobDefName =
            "MaidnoidAdventures_RequestVivianDirectLinkReview";
        private const string HighMechtechDefName = "HighMechtech";
        private const string CommsConsoleDefName = "CommsConsole";
        private const string LargeGestatorDefName = "LargeMechGestator";
        private const string VivianspawnDefName = "Mech_Vivianspawn";
        private const string SteelVivianDefName = "Mech_Steelvivian";
        private const string VivianSubcoreDefName = "Subcorevivian";

        private static JobDef requestJobDef;
        private static ResearchProjectDef highMechtechDef;
        private static ThingDef vivianSubcoreDef;

        public static bool IsActive => FindActiveQuest() != null;

        public static JobDef RequestJobDef =>
            requestJobDef ??=
                DefDatabase<JobDef>.GetNamedSilentFail(
                    RequestJobDefName);

        public static bool HighMechtechFinished
        {
            get
            {
                highMechtechDef ??=
                    DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                        HighMechtechDefName);
                return highMechtechDef?.IsFinished == true;
            }
        }

        public static bool IsVivianspawnEndpoint(Pawn pawn)
        {
            return pawn?.Faction == Faction.OfPlayer
                && pawn.def?.defName == VivianspawnDefName
                && pawn.Spawned
                && !pawn.Dead
                && !pawn.Downed;
        }

        public static bool IsUsableRequestEndpoint(Thing endpoint)
        {
            return MaidnoidDossierTrialUtility.IsPoweredComms(endpoint)
                || IsVivianspawnEndpoint(endpoint as Pawn);
        }

        public static MaidnoidVivianReviewChannelState
            EvaluateChannelEnvironment()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return MaidnoidVivianReviewChannelState.NeedMechanitor;
            }

            bool hasMechanitor = false;
            bool hasComms = false;
            bool hasLargeGestator = false;

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                bool mapHasMechanitor = HasMechanitor(map);
                bool mapHasComms =
                    HasPoweredBuilding(map, CommsConsoleDefName);
                bool mapHasLargeGestator =
                    HasPoweredBuilding(map, LargeGestatorDefName);
                if (mapHasMechanitor
                    && mapHasComms
                    && mapHasLargeGestator)
                {
                    return MaidnoidVivianReviewChannelState.Ready;
                }

                hasMechanitor |= mapHasMechanitor;
                hasComms |= mapHasComms;
                hasLargeGestator |= mapHasLargeGestator;
            }

            if (!hasMechanitor)
            {
                return MaidnoidVivianReviewChannelState.NeedMechanitor;
            }

            if (!hasComms)
            {
                return MaidnoidVivianReviewChannelState.NeedComms;
            }

            if (!hasLargeGestator)
            {
                return MaidnoidVivianReviewChannelState.NeedLargeGestator;
            }

            return MaidnoidVivianReviewChannelState.NeedSameMap;
        }

        public static bool PlayerHasSteelVivianOrSubcore()
        {
            foreach (Pawn pawn in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == SteelVivianDefName)
                {
                    return true;
                }
            }

            ThingDef subcoreDef = VivianSubcoreDef;
            if (subcoreDef == null)
            {
                return false;
            }

            var found = new List<Thing>();
            List<Map> maps = Find.Maps;
            if (maps != null)
            {
                for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
                {
                    Map map = maps[mapIndex];
                    if (map?.IsPlayerHome != true)
                    {
                        continue;
                    }

                    found.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively(
                        map,
                        ThingRequest.ForDef(subcoreDef),
                        found,
                        false,
                        null,
                        true);
                    if (found.Count > 0)
                    {
                        return true;
                    }
                }
            }

            foreach (Pawn pawn in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                found.Clear();
                ThingOwnerUtility.GetAllThingsRecursively(
                    pawn,
                    found,
                    false,
                    null);
                for (int index = 0; index < found.Count; index++)
                {
                    if (found[index]?.def == subcoreDef)
                    {
                        return true;
                    }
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
                    MaidnoidMilestone.VivianDirectLinkReviewRequested)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewCompleted))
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
                    is QuestPart_MaidnoidVivianDirectLinkReview part)
                {
                    part.NotifyDossierSubmitted();
                    return;
                }
            }
        }

        public static bool TryResolveReward(out bool rewardGranted)
        {
            rewardGranted = false;
            if (PlayerHasSteelVivianOrSubcore())
            {
                return true;
            }

            ThingDef subcoreDef = VivianSubcoreDef;
            Map targetMap = Find.AnyPlayerHomeMap;
            if (subcoreDef == null || targetMap == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Vivian review reward could "
                    + "not be delivered; waiting for a player home map.");
                return false;
            }

            Thing subcore = ThingMaker.MakeThing(subcoreDef);
            if (!GenPlace.TryPlaceThing(
                    subcore,
                    targetMap.Center,
                    targetMap,
                    ThingPlaceMode.Near))
            {
                subcore.Destroy(DestroyMode.Vanish);
                Log.Warning(
                    "[MaidnoidAdventures] Vivian review reward placement "
                    + "failed; delivery will be retried.");
                return false;
            }

            rewardGranted = true;
            return true;
        }

        public static FloatMenuOption CreateRequestOption(
            Pawn worker,
            Thing endpoint,
            string label)
        {
            if (endpoint?.def?.defName == CommsConsoleDefName
                && !MaidnoidDossierTrialUtility.IsPoweredComms(endpoint))
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_VivianReview_NoPower"
                            .Translate()
                        + ")",
                    null);
            }

            if (!worker.CanReserveAndReach(
                    endpoint,
                    PathEndMode.Touch,
                    Danger.Deadly))
            {
                return new FloatMenuOption(
                    label + " (" + "CannotReach".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(
                label,
                delegate
                {
                    JobDef jobDef = RequestJobDef;
                    if (jobDef == null
                        || MaidnoidCampaignUtility.Progress
                            ?.CanRequestVivianDirectLinkReview != true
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

        public static void OpenRequestDialogue(Pawn worker)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.CanRequestVivianDirectLinkReview != true
                || Find.WindowStack == null)
            {
                return;
            }

            string workerName = worker?.LabelShortCap
                ?? "MaidnoidAdventures_ChapterZero_NoNegotiator"
                    .Translate();
            var choices = new List<MaidnoidDialogueChoice>
            {
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_VivianReview_ChoiceAccept"
                        .Translate(),
                    "MaidnoidAdventures_VivianReview_ReplyAccept"
                        .Translate(workerName),
                    MaidnoidDialogueTone.Direct),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_VivianReview_ChoiceLater"
                        .Translate(),
                    "MaidnoidAdventures_VivianReview_ReplyLater"
                        .Translate(),
                    MaidnoidDialogueTone.Neutral)
            };

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapter0.vivian.directlink.review.request",
                    SteelVivianDefName,
                    "MaidnoidAdventures_VivianReview_Title".Translate(),
                    "MaidnoidAdventures_VivianReview_Intro"
                        .Translate(workerName),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    choices,
                    selected =>
                    {
                        if (selected == 0
                            && progress.TryRequestVivianDirectLinkReview())
                        {
                            Messages.Message(
                                "MaidnoidAdventures_VivianReview_Requested"
                                    .Translate(workerName),
                                MessageTypeDefOf.PositiveEvent,
                                false);
                        }
                    },
                    "MaidnoidAdventures_VivianReview_Confirm"
                        .Translate()));
        }

        private static ThingDef VivianSubcoreDef =>
            vivianSubcoreDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    VivianSubcoreDefName);

        private static bool HasMechanitor(Map map)
        {
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return false;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                if (colonists[index]?.health?.hediffSet?.HasHediff(
                        HediffDefOf.MechlinkImplant) == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasPoweredBuilding(
            Map map,
            string defName)
        {
            ThingDef buildingDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (map?.listerThings == null || buildingDef == null)
            {
                return false;
            }

            List<Thing> buildings =
                map.listerThings.ThingsOfDef(buildingDef);
            for (int index = 0; index < buildings.Count; index++)
            {
                if (buildings[index]
                        ?.TryGetComp<CompPowerTrader>()
                        ?.PowerOn == true)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private MaidnoidVivianArrivalChoice vivianArrivalChoice;
        private bool vivianReviewCompletionDialoguePending;
        private bool vivianReviewCompletionRewardGranted;
        private bool vivianReviewCompletionDialogueQueued;

        internal bool CanRequestVivianDirectLinkReview =>
            IsScenario
            && vivianArrivalChoice
                == MaidnoidVivianArrivalChoice.SpawnOnly
            && HasMilestone(
                MaidnoidMilestone.VivianDirectLinkReviewAvailable)
            && !HasMilestone(
                MaidnoidMilestone.VivianDirectLinkReviewRequested)
            && !HasMilestone(
                MaidnoidMilestone.VivianDirectLinkReviewCompleted)
            && !MaidnoidVivianDirectLinkReviewUtility
                .PlayerHasSteelVivianOrSubcore();

        private void ExposeVivianDirectLinkReview()
        {
            Scribe_Values.Look(
                ref vivianArrivalChoice,
                "maidnoidVivianArrivalChoice",
                (MaidnoidVivianArrivalChoice)0);
            Scribe_Values.Look(
                ref vivianReviewCompletionDialoguePending,
                "maidnoidVivianReviewCompletionDialoguePending",
                false);
            Scribe_Values.Look(
                ref vivianReviewCompletionRewardGranted,
                "maidnoidVivianReviewCompletionRewardGranted",
                false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                vivianReviewCompletionDialogueQueued = false;
                TryRestoreVivianArrivalChoiceFromDialogueMemory();
            }
        }

        internal void RecordVivianArrivalChoice(
            MaidnoidVivianArrivalChoice choice)
        {
            if (IsScenario && vivianArrivalChoice == 0)
            {
                vivianArrivalChoice = choice;
            }
        }

        private void TryRestoreVivianArrivalChoiceFromDialogueMemory()
        {
            if (!IsScenario
                || vivianArrivalChoice != 0
                || !HasMilestone(MaidnoidMilestone.VivianCorpsUnlocked))
            {
                return;
            }

            MaidnoidDialogueMemoryWorldComponent memories =
                MaidnoidDialogueMemoryUtility.Progress;
            MaidnoidDialogueMemory memory = null;
            if (memories?.TryGet(
                    "chapter0.vivian.negotiation.return",
                    out memory) != true)
            {
                memories?.TryGet(
                    "chapter0.vivian.negotiation.initial",
                    out memory);
            }

            if (memory?.ChoiceIndex >= 0
                && memory.ChoiceIndex <= 2)
            {
                vivianArrivalChoice =
                    (MaidnoidVivianArrivalChoice)
                        (memory.ChoiceIndex + 1);
            }
        }

        internal bool TryRequestVivianDirectLinkReview()
        {
            if (!CanRequestVivianDirectLinkReview)
            {
                return false;
            }

            bool requested = TryCompleteMilestone(
                MaidnoidMilestone.VivianDirectLinkReviewRequested);
            if (requested)
            {
                MaidnoidVivianDirectLinkReviewUtility.TrySchedule();
            }

            return requested;
        }

        internal void QueueVivianReviewCompletionDialogue(
            bool rewardGranted)
        {
            vivianReviewCompletionRewardGranted = rewardGranted;
            vivianReviewCompletionDialoguePending = true;
            TryOpenVivianReviewCompletionDialogue();
        }

        private void TickVivianDirectLinkReview()
        {
            if (!IsScenario
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            if (ShouldUnlockVivianDirectLinkReview())
            {
                TryCompleteMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewAvailable);
                Find.LetterStack.ReceiveLetter(
                    "MaidnoidAdventures_VivianReview_AvailableLabel"
                        .Translate(),
                    "MaidnoidAdventures_VivianReview_AvailableText"
                        .Translate(),
                    LetterDefOf.NeutralEvent);
            }

            TryOpenVivianReviewCompletionDialogue();
        }

        private bool ShouldUnlockVivianDirectLinkReview()
        {
            return vivianArrivalChoice
                    == MaidnoidVivianArrivalChoice.SpawnOnly
                && HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted)
                && MaidnoidVivianDirectLinkReviewUtility
                    .HighMechtechFinished
                && !HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewAvailable)
                && !HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewRequested)
                && !HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewCompleted)
                && !MaidnoidVivianDirectLinkReviewUtility
                    .PlayerHasSteelVivianOrSubcore();
        }

        private void TryOpenVivianReviewCompletionDialogue()
        {
            if (!vivianReviewCompletionDialoguePending
                || vivianReviewCompletionDialogueQueued
                || Find.WindowStack == null
                || Find.WindowStack
                    .IsOpen<Dialog_MaidnoidChoiceDialogue>())
            {
                return;
            }

            vivianReviewCompletionDialogueQueued = true;
            var choices = new List<MaidnoidDialogueChoice>
            {
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_VivianReview_CompleteChoiceDirect"
                        .Translate(),
                    "MaidnoidAdventures_VivianReview_CompleteReplyDirect"
                        .Translate(),
                    MaidnoidDialogueTone.Direct),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_VivianReview_CompleteChoiceWarm"
                        .Translate(),
                    "MaidnoidAdventures_VivianReview_CompleteReplyWarm"
                        .Translate(),
                    MaidnoidDialogueTone.Warm)
            };

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapter0.vivian.directlink.review.complete",
                    "Mech_Steelvivian",
                    "MaidnoidAdventures_VivianReview_CompleteTitle"
                        .Translate(),
                    (vivianReviewCompletionRewardGranted
                        ? "MaidnoidAdventures_VivianReview_CompleteIntroReward"
                        : "MaidnoidAdventures_VivianReview_CompleteIntroSecured")
                            .Translate(),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    choices,
                    selected =>
                    {
                        vivianReviewCompletionDialoguePending = false;
                        vivianReviewCompletionDialogueQueued = false;
                    },
                    "MaidnoidAdventures_Dialogue_Continue".Translate()));
        }
    }

    public sealed class QuestPart_MaidnoidVivianDirectLinkReview
        : QuestPartActivable
    {
        public int requiredDossiers = 3;
        public int requiredChannelTicks = 30000;
        public string outSignalRewardGranted;
        public string outSignalAlreadySecured;

        private int submittedDossiers;
        private int channelTicks;
        private bool completed;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_VivianReview_StatusComplete"
                        .Translate();
                }

                string channelStatus;
                switch (MaidnoidVivianDirectLinkReviewUtility
                    .EvaluateChannelEnvironment())
                {
                    case MaidnoidVivianReviewChannelState.NeedMechanitor:
                        channelStatus =
                            "MaidnoidAdventures_VivianReview_NeedMechanitor"
                                .Translate();
                        break;
                    case MaidnoidVivianReviewChannelState.NeedComms:
                        channelStatus =
                            "MaidnoidAdventures_VivianReview_NeedComms"
                                .Translate();
                        break;
                    case MaidnoidVivianReviewChannelState.NeedLargeGestator:
                        channelStatus =
                            "MaidnoidAdventures_VivianReview_NeedLargeGestator"
                                .Translate();
                        break;
                    case MaidnoidVivianReviewChannelState.NeedSameMap:
                        channelStatus =
                            "MaidnoidAdventures_VivianReview_NeedSameMap"
                                .Translate();
                        break;
                    default:
                        int percentage = requiredChannelTicks <= 0
                            ? 100
                            : Mathf.Clamp(
                                Mathf.FloorToInt(
                                    channelTicks
                                    * 100f
                                    / requiredChannelTicks),
                                0,
                                100);
                        channelStatus =
                            "MaidnoidAdventures_VivianReview_ChannelProgress"
                                .Translate(percentage);
                        break;
                }

                return "MaidnoidAdventures_VivianReview_Status"
                    .Translate(
                        submittedDossiers,
                        requiredDossiers,
                        channelStatus);
            }
        }

        public void NotifyDossierSubmitted()
        {
            if (completed || submittedDossiers >= requiredDossiers)
            {
                return;
            }

            submittedDossiers++;
            Messages.Message(
                "MaidnoidAdventures_VivianReview_DossierSubmitted"
                    .Translate(submittedDossiers, requiredDossiers),
                MessageTypeDefOf.PositiveEvent,
                false);
            TryCompleteReview();
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (MaidnoidVivianDirectLinkReviewUtility
                    .EvaluateChannelEnvironment()
                == MaidnoidVivianReviewChannelState.Ready)
            {
                channelTicks =
                    System.Math.Min(
                        requiredChannelTicks,
                        channelTicks + 60);
            }

            TryCompleteReview();
        }

        public void DebugCompleteReview()
        {
            submittedDossiers = requiredDossiers;
            channelTicks = requiredChannelTicks;
            TryCompleteReview();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref requiredDossiers,
                "requiredDossiers",
                3);
            Scribe_Values.Look(
                ref requiredChannelTicks,
                "requiredChannelTicks",
                30000);
            Scribe_Values.Look(
                ref outSignalRewardGranted,
                "outSignalRewardGranted");
            Scribe_Values.Look(
                ref outSignalAlreadySecured,
                "outSignalAlreadySecured");
            Scribe_Values.Look(
                ref submittedDossiers,
                "submittedDossiers",
                0);
            Scribe_Values.Look(
                ref channelTicks,
                "channelTicks",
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
            requiredChannelTicks = 60;
        }

        private void TryCompleteReview()
        {
            if (completed
                || submittedDossiers < requiredDossiers
                || channelTicks < requiredChannelTicks
                || !MaidnoidVivianDirectLinkReviewUtility
                    .TryResolveReward(out bool rewardGranted))
            {
                return;
            }

            completed = true;
            MaidnoidCampaignUtility.Progress
                ?.QueueVivianReviewCompletionDialogue(rewardGranted);
            string resultSignal = rewardGranted
                ? outSignalRewardGranted
                : outSignalAlreadySecured;
            if (!resultSignal.NullOrEmpty())
            {
                Find.SignalManager.SendSignal(new Signal(resultSignal));
            }

            Complete();
        }
    }

    public sealed class QuestNode_MaidnoidVivianDirectLinkReview
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public SlateRef<string> outSignalRewardGranted;
        public SlateRef<string> outSignalAlreadySecured;
        public int requiredDossiers = 3;
        public int requiredChannelTicks = 30000;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewRequested)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianDirectLinkReviewCompleted)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part =
                new QuestPart_MaidnoidVivianDirectLinkReview
                {
                    inSignalEnable =
                        RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                    requiredDossiers = requiredDossiers,
                    requiredChannelTicks = requiredChannelTicks,
                    outSignalRewardGranted =
                        QuestGenUtility.HardcodedSignalWithQuestID(
                            outSignalRewardGranted.GetValue(slate)),
                    outSignalAlreadySecured =
                        QuestGenUtility.HardcodedSignalWithQuestID(
                            outSignalAlreadySecured.GetValue(slate))
                };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class
        FloatMenuOptionProvider_RequestVivianDirectLinkReview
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
            if (progress?.CanRequestVivianDirectLinkReview != true
                || clickedThing?.def?.defName != "CommsConsole"
                || clickedThing.Faction != Faction.OfPlayer
                || !IsValidWorker(worker))
            {
                yield break;
            }

            yield return MaidnoidVivianDirectLinkReviewUtility
                .CreateRequestOption(
                    worker,
                    clickedThing,
                    "MaidnoidAdventures_VivianReview_Request"
                        .Translate());
        }

        private static bool IsValidWorker(Pawn worker)
        {
            return worker?.Faction == Faction.OfPlayer
                && worker.RaceProps?.Humanlike == true
                && !worker.RaceProps.IsMechanoid;
        }
    }

    public sealed class
        FloatMenuOptionProvider_RequestVivianDirectLinkReviewFromSpawn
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
            if (progress?.CanRequestVivianDirectLinkReview != true
                || !MaidnoidVivianDirectLinkReviewUtility
                    .IsVivianspawnEndpoint(clickedPawn)
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            yield return MaidnoidVivianDirectLinkReviewUtility
                .CreateRequestOption(
                    worker,
                    clickedPawn,
                    "MaidnoidAdventures_VivianReview_RequestSpawn"
                        .Translate(clickedPawn.LabelShort));
        }
    }

    public sealed class JobDriver_RequestVivianDirectLinkReview
        : JobDriver
    {
        private const int RequestTicks = 180;

        private Thing RequestEndpoint =>
            job.GetTarget(TargetIndex.A).Thing;

        private Pawn SpawnEndpoint =>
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
                () => MaidnoidCampaignUtility.Progress
                        ?.CanRequestVivianDirectLinkReview != true
                    || !MaidnoidVivianDirectLinkReviewUtility
                        .IsUsableRequestEndpoint(RequestEndpoint));

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            if (SpawnEndpoint != null)
            {
                yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                    pawn,
                    () => SpawnEndpoint);
            }

            Toil request = Toils_General.Wait(
                RequestTicks,
                TargetIndex.A);
            request.WithProgressBarToilDelay(TargetIndex.A);
            request.handlingFacing = true;
            request.tickAction = delegate
            {
                pawn.rotationTracker.FaceTarget(RequestEndpoint);
                SpawnEndpoint?.rotationTracker.FaceTarget(pawn);
            };
            if (SpawnEndpoint != null)
            {
                MaidnoidDeliveryUtility.AttachRelease(
                    request,
                    pawn,
                    () => SpawnEndpoint);
            }
            yield return request;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                MaidnoidVivianDirectLinkReviewUtility
                    .OpenRequestDialogue(pawn);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public static class MaidnoidVivianDirectLinkReviewDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 외전: 비비안 재심사 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool requested = MaidnoidCampaignUtility.Progress
                ?.TryRequestVivianDirectLinkReview() == true;
            Messages.Message(
                requested
                    ? "MaidnoidAdventures_VivianReview_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_VivianReview_DebugIssueFailed"
                        .Translate(),
                requested
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 외전: 비비안 재심사 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest =
                MaidnoidVivianDirectLinkReviewUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidVivianDirectLinkReview part)
                    {
                        part.DebugCompleteReview();
                        Messages.Message(
                            "MaidnoidAdventures_VivianReview_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_VivianReview_DebugNoQuest".Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
