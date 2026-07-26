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

        private void ExposeChapterZero()
        {
            Scribe_Values.Look(
                ref chapterZeroNegotiationPending,
                "maidnoidChapterZeroNegotiationPending",
                false);
        }

        internal void BeginChapterZeroNegotiation()
        {
            if (!IsScenario
                || HasMilestone(MaidnoidMilestone.VivianCorpsUnlocked))
            {
                return;
            }

            chapterZeroNegotiationPending = true;
            TryResumeChapterZeroNegotiation();
        }

        internal void TryResumeChapterZeroNegotiation()
        {
            if (!IsScenario
                || !chapterZeroNegotiationPending
                || chapterZeroNegotiationQueued)
            {
                return;
            }

            chapterZeroNegotiationQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                chapterZeroNegotiationQueued = false;

                if (!chapterZeroNegotiationPending
                    || !ReferenceEquals(
                        MaidnoidCampaignUtility.Progress,
                        this))
                {
                    return;
                }

                SteelVivianArrivalAdapter
                    .TryOpenScenarioNegotiation();
            });
        }

        internal void ResolveChapterZeroNegotiation()
        {
            if (!IsScenario)
            {
                return;
            }

            chapterZeroNegotiationPending = false;
            chapterZeroNegotiationQueued = false;
            MaidnoidChapterZeroUtility
                .NotifyVivianNegotiationResolved();
        }
    }

    public sealed class QuestPart_MaidnoidSignalAlignment
        : QuestPartActivable
    {
        public int requiredTicks = 15000;
        private int alignedTicks;
        private bool completed;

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
