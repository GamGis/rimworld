using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal enum MaidnoidVivianArrivalChoice
    {
        SteelVivianAndSpawn = 1,
        SpawnAndSubcore = 2,
        SpawnOnly = 3
    }

    internal static class MaidnoidChapterZeroUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_ChapterZero_SilvertechLink";
        public const string LinkAlignedSignal = "LinkAligned";
        public const string VivianResolvedSignal = "VivianResolved";

        private static ThingDef commsConsoleDef;

        public static bool HasPlayerMechlink()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map == null || !map.IsPlayerHome)
                {
                    continue;
                }

                List<Pawn> colonists =
                    map.mapPawns?.FreeColonistsSpawned;
                if (colonists == null)
                {
                    continue;
                }

                for (int pawnIndex = 0;
                    pawnIndex < colonists.Count;
                    pawnIndex++)
                {
                    Pawn pawn = colonists[pawnIndex];
                    if (pawn?.health?.hediffSet?.HasHediff(
                        HediffDefOf.MechlinkImplant) == true)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool HasPlayerCommandEndpoint()
        {
            return MaidnoidMechlinkRelayUtility.HasAnyCommandEndpoint();
        }

        public static bool HasPoweredCommsConsole()
        {
            commsConsoleDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail("CommsConsole");
            if (commsConsoleDef == null)
            {
                return false;
            }

            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map == null || !map.IsPlayerHome)
                {
                    continue;
                }

                List<Thing> consoles =
                    map.listerThings?.ThingsOfDef(commsConsoleDef);
                if (consoles == null)
                {
                    continue;
                }

                for (int consoleIndex = 0;
                    consoleIndex < consoles.Count;
                    consoleIndex++)
                {
                    CompPowerTrader power =
                        consoles[consoleIndex]?.TryGetComp<CompPowerTrader>();
                    if (power?.PowerOn == true)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool TryScheduleIfReady()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                || !HasPlayerMechlink())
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

        public static void NotifyVivianNegotiationResolved()
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    QuestDefName);
            List<Quest> quests =
                Find.QuestManager?.QuestsListForReading;

            if (questDef != null && quests != null)
            {
                for (int index = 0; index < quests.Count; index++)
                {
                    Quest quest = quests[index];
                    if (quest?.root == questDef
                        && quest.State == QuestState.Ongoing)
                    {
                        Find.SignalManager.SendSignal(
                            new Signal(
                                "Quest"
                                + quest.id
                                + "."
                                + VivianResolvedSignal));
                        return;
                    }
                }
            }

            // 비정상 종료된 구버전 퀘스트가 있더라도 원본 선택까지 끝낸
            // 플레이어를 막지 않는 저장 안전 폴백이다.
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.VivianCorpsUnlocked);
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
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private bool chapterZeroNegotiationPending;
        private bool chapterZeroNegotiationQueued;
        private bool chapterZeroPostponeUsed;
        private int chapterZeroNegotiationResumeTick = -1;

        private void ExposeChapterZero()
        {
            Scribe_Values.Look(
                ref chapterZeroNegotiationPending,
                "maidnoidChapterZeroNegotiationPending",
                false);
            Scribe_Values.Look(
                ref chapterZeroPostponeUsed,
                "maidnoidChapterZeroPostponeUsed",
                false);
            Scribe_Values.Look(
                ref chapterZeroNegotiationResumeTick,
                "maidnoidChapterZeroNegotiationResumeTick",
                -1);
        }

        internal void BeginChapterZeroNegotiation()
        {
            if (!IsScenario
                || HasMilestone(MaidnoidMilestone.VivianCorpsUnlocked))
            {
                return;
            }

            chapterZeroNegotiationPending = true;
            chapterZeroNegotiationResumeTick = -1;
            TryResumeChapterZeroNegotiation();
        }

        internal void TryResumeChapterZeroNegotiation()
        {
            if (!IsScenario
                || !chapterZeroNegotiationPending
                || chapterZeroNegotiationQueued
                || (chapterZeroNegotiationResumeTick >= 0
                    && (Find.TickManager?.TicksGame ?? 0)
                        < chapterZeroNegotiationResumeTick)
                || Find.WindowStack
                    ?.IsOpen<Dialog_MaidnoidChoiceDialogue>() == true)
            {
                return;
            }

            chapterZeroNegotiationQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (!chapterZeroNegotiationPending
                    || !ReferenceEquals(
                        MaidnoidCampaignUtility.Progress,
                        this))
                {
                    chapterZeroNegotiationQueued = false;
                    return;
                }

                if (!SteelVivianArrivalAdapter
                    .TryOpenScenarioNegotiation())
                {
                    chapterZeroNegotiationQueued = false;
                }
            });
        }

        internal bool TryOpenChapterZeroVivianDialogue()
        {
            Map homeMap = FirstPlayerHomeMap();
            if (!IsScenario
                || !chapterZeroNegotiationPending
                || homeMap == null
                || Find.WindowStack == null)
            {
                return false;
            }

            Pawn negotiator = FindBestNegotiator(
                homeMap,
                out int socialLevel);
            string negotiatorName = negotiator?.LabelShortCap
                ?? "MaidnoidAdventures_ChapterZero_NoNegotiator"
                    .Translate();
            var choices = new List<MaidnoidDialogueChoice>
            {
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterZero_VivianChoice1"
                        .Translate(),
                    "MaidnoidAdventures_ChapterZero_VivianReply1"
                        .Translate(negotiatorName),
                    MaidnoidDialogueTone.Direct,
                    socialLevel >= 12,
                    "MaidnoidAdventures_ChapterZero_SocialLocked"
                        .Translate(12, socialLevel)),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterZero_VivianChoice2"
                        .Translate(),
                    "MaidnoidAdventures_ChapterZero_VivianReply2"
                        .Translate(negotiatorName),
                    MaidnoidDialogueTone.Playful,
                    socialLevel >= 5,
                    "MaidnoidAdventures_ChapterZero_SocialLocked"
                        .Translate(5, socialLevel)),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterZero_VivianChoice3"
                        .Translate(),
                    "MaidnoidAdventures_ChapterZero_VivianReply3"
                        .Translate(),
                    MaidnoidDialogueTone.Warm,
                    replyPortraitPath:
                        "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    replyPortraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette),
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterZero_VivianChoice4"
                        .Translate(),
                    "MaidnoidAdventures_ChapterZero_VivianReply4"
                        .Translate(),
                    MaidnoidDialogueTone.Neutral,
                    !chapterZeroPostponeUsed,
                    "MaidnoidAdventures_ChapterZero_PostponeLocked"
                        .Translate(),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    replyPortraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette)
            };

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    chapterZeroPostponeUsed
                        ? "chapter0.vivian.negotiation.return"
                        : "chapter0.vivian.negotiation.initial",
                    "Mech_Steelvivian",
                    "MaidnoidAdventures_ChapterZero_VivianTitle"
                        .Translate(),
                    "MaidnoidAdventures_ChapterZero_VivianIntro"
                        .Translate(negotiatorName, socialLevel),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    choices,
                    selected =>
                    {
                        if (selected == 3)
                        {
                            PostponeChapterZeroNegotiation();
                            return;
                        }

                        bool resolved = SteelVivianArrivalAdapter
                            .TryResolveScenarioChoice(
                                (MaidnoidVivianArrivalChoice)
                                    (selected + 1));
                        if (!resolved)
                        {
                            chapterZeroNegotiationQueued = false;
                            chapterZeroNegotiationResumeTick =
                                (Find.TickManager?.TicksGame ?? 0)
                                + 2500;
                            Messages.Message(
                                "MaidnoidAdventures_ChapterZero_GrantFailed"
                                    .Translate(),
                                MessageTypeDefOf.RejectInput,
                                false);
                        }
                    },
                    "MaidnoidAdventures_ChapterZero_VivianConfirm"
                        .Translate(),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    portraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette));
            return true;
        }

        private void TickChapterZeroNegotiation()
        {
            if (!IsScenario
                || !chapterZeroNegotiationPending
                || chapterZeroNegotiationQueued
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            TryResumeChapterZeroNegotiation();
        }

        private void PostponeChapterZeroNegotiation()
        {
            chapterZeroPostponeUsed = true;
            chapterZeroNegotiationQueued = false;
            chapterZeroNegotiationResumeTick =
                (Find.TickManager?.TicksGame ?? 0) + 180000;
            Messages.Message(
                "MaidnoidAdventures_ChapterZero_Postponed".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        internal void ResolveChapterZeroNegotiation()
        {
            if (!IsScenario)
            {
                return;
            }

            chapterZeroNegotiationPending = false;
            chapterZeroNegotiationQueued = false;
            chapterZeroNegotiationResumeTick = -1;
            MaidnoidChapterZeroUtility
                .NotifyVivianNegotiationResolved();
        }

        private static Map FirstPlayerHomeMap()
        {
            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                if (maps[index]?.IsPlayerHome == true)
                {
                    return maps[index];
                }
            }

            return null;
        }

        private static Pawn FindBestNegotiator(
            Map map,
            out int socialLevel)
        {
            Pawn bestPawn = null;
            socialLevel = 0;
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return null;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn pawn = colonists[index];
                SkillRecord social =
                    pawn?.skills?.GetSkill(SkillDefOf.Social);
                if (social == null
                    || (bestPawn != null
                        && social.Level <= socialLevel))
                {
                    continue;
                }

                bestPawn = pawn;
                socialLevel = social.Level;
            }

            return bestPawn;
        }
    }

    public sealed class QuestPart_MaidnoidSignalAlignment
        : QuestPartActivable
    {
        public int requiredTicks = 15000;
        private int alignedTicks;
        private bool completed;
        private bool discoverySongPlayed;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_ChapterZero_AwaitingResponse"
                        .Translate();
                }

                if (!MaidnoidChapterZeroUtility.HasPlayerMechlink())
                {
                    return "MaidnoidAdventures_ChapterZero_NeedMechlink"
                        .Translate();
                }

                if (!MaidnoidChapterZeroUtility.HasPoweredCommsConsole())
                {
                    return "MaidnoidAdventures_ChapterZero_NeedConsole"
                        .Translate();
                }

                int percentage = requiredTicks <= 0
                    ? 100
                    : Mathf.Clamp(
                        Mathf.FloorToInt(
                            alignedTicks * 100f / requiredTicks),
                        0,
                        100);
                return "MaidnoidAdventures_ChapterZero_Progress"
                    .Translate(percentage);
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (!discoverySongPlayed
                && State == QuestPartState.Enabled)
            {
                discoverySongPlayed = true;
                MaidnoidCampaignMusicUtility.PlayDiscovery();
            }

            if (completed
                || Find.TickManager.TicksGame % 60
                    != quest.id % 60)
            {
                return;
            }

            if (!MaidnoidChapterZeroUtility.HasPlayerMechlink()
                || !MaidnoidChapterZeroUtility.HasPoweredCommsConsole())
            {
                return;
            }

            alignedTicks += 60;
            if (alignedTicks >= requiredTicks)
            {
                CompleteAlignment();
            }
        }

        public void CompleteAlignment()
        {
            if (completed)
            {
                return;
            }

            alignedTicks = requiredTicks;
            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref requiredTicks,
                "requiredTicks",
                15000);
            Scribe_Values.Look(
                ref alignedTicks,
                "alignedTicks",
                0);
            Scribe_Values.Look(
                ref completed,
                "completed",
                false);
            Scribe_Values.Look(
                ref discoverySongPlayed,
                "discoverySongPlayed",
                false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            requiredTicks = 60;
        }
    }

    public sealed class QuestNode_MaidnoidSignalAlignment : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int requiredTicks = 15000;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && MaidnoidChapterZeroUtility.HasPlayerMechlink()
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSignalAlignment
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                requiredTicks = requiredTicks
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidBeginVivianNegotiation : QuestPart
    {
        public string inSignal;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);

            if (signal.tag == inSignal)
            {
                MaidnoidCampaignUtility.Progress
                    ?.BeginChapterZeroNegotiation();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
        }
    }

    public sealed class QuestNode_MaidnoidBeginVivianNegotiation
        : QuestNode
    {
        public SlateRef<string> inSignal;

        protected override bool TestRunInt(Slate slate)
        {
            return !inSignal.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part =
                new QuestPart_MaidnoidBeginVivianNegotiation
                {
                    inSignal =
                        QuestGenUtility.HardcodedSignalWithQuestID(
                            inSignal.GetValue(slate))
                };
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public static class MaidnoidChapterZeroDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 1편: 실버테크 회선 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueChapterZero()
        {
            bool scheduled =
                MaidnoidChapterZeroUtility.TryScheduleIfReady();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_ChapterZero_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_ChapterZero_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 1편: 회선 동기화 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteAlignment()
        {
            Quest quest = MaidnoidChapterZeroUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidSignalAlignment alignment)
                    {
                        alignment.CompleteAlignment();
                        Messages.Message(
                            "MaidnoidAdventures_ChapterZero_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_ChapterZero_DebugNoQuest".Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
