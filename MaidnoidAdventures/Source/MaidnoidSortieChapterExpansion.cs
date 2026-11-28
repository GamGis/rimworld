using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidSortieChapterQuestUtility
    {
        public const string AftermathQuestDefName =
            "MaidnoidAdventures_SortieAftermath";
        public const string FrontReportQuestDefName =
            "MaidnoidAdventures_SortieFrontReport";

        public static Quest FindActiveQuest(string defName)
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(defName);
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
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

        public static T FindActivePart<T>(string questDefName)
            where T : QuestPart
        {
            Quest quest = FindActiveQuest(questDefName);
            if (quest == null)
            {
                return null;
            }

            IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index] is T part)
                {
                    return part;
                }
            }

            return null;
        }

        public static bool HasMechlink(Pawn pawn)
        {
            return pawn?.Faction == Faction.OfPlayer
                && pawn.health?.hediffSet?.HasHediff(
                    HediffDefOf.MechlinkImplant) == true;
        }
    }

    public sealed class QuestNode_MaidnoidGetFaction : QuestNode
    {
        public string factionDefName;
        public string storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            return TryStoreFaction(slate);
        }

        protected override void RunInt()
        {
            if (!TryStoreFaction(RimWorld.QuestGen.QuestGen.slate))
            {
                Log.Error(
                    "[MaidnoidAdventures] Could not resolve required faction "
                    + factionDefName + ".");
            }
        }

        private bool TryStoreFaction(Slate slate)
        {
            if (slate == null
                || factionDefName.NullOrEmpty()
                || storeAs.NullOrEmpty())
            {
                return false;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    factionDefName);
            if (faction == null)
            {
                return false;
            }

            // Dependent quest nodes also run during TestRun. Store the resolved
            // faction there as well so site-part selection cannot fall back to
            // an unrelated hostile faction from another active race mod.
            slate.Set(storeAs, faction);
            return true;
        }
    }

    public sealed class QuestPart_MaidnoidTimedInterlude
        : QuestPartActivable
    {
        private const int CheckIntervalTicks = 60;

        public int durationTicks = 30000;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        // 비어 있으면 종전처럼 시작 시각부터 durationTicks가 지나면 끝난다.
        // 정해 두면 그 기체가 플레이어 거주지 지도에 있는 동안에만 시간이 쌓이고,
        // 자리를 비우면 멈춘다. 쌓인 진행은 남는다.
        public string requiredPawnDefName;
        public string waitingDescriptionKey;

        private int completionTick = -1;
        private int progressTicks;
        private bool completed;
        private bool waiting;

        private bool RequiresPawn => !requiredPawnDefName.NullOrEmpty();

        public override string DescriptionPart
        {
            get
            {
                string key = completed
                    ? completedDescriptionKey
                    : waiting && !waitingDescriptionKey.NullOrEmpty()
                        ? waitingDescriptionKey
                        : activeDescriptionKey;
                return key.NullOrEmpty() ? null : key.Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % CheckIntervalTicks
                    != quest.id % CheckIntervalTicks)
            {
                return;
            }

            if (RequiresPawn)
            {
                waiting = !RequiredPawnAtHome();
                if (waiting)
                {
                    return;
                }

                progressTicks += CheckIntervalTicks;
                if (progressTicks >= durationTicks)
                {
                    completed = true;
                    waiting = false;
                    Complete();
                }
                return;
            }

            if (completionTick < 0)
            {
                completionTick =
                    Find.TickManager.TicksGame + durationTicks;
            }

            if (Find.TickManager.TicksGame >= completionTick)
            {
                completed = true;
                Complete();
            }
        }

        private bool RequiredPawnAtHome()
        {
            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true || map.IsPocketMap)
                {
                    continue;
                }

                IReadOnlyList<Pawn> pawns = map.mapPawns?.AllPawnsSpawned;
                if (pawns == null)
                {
                    continue;
                }

                for (int pawnIndex = 0; pawnIndex < pawns.Count; pawnIndex++)
                {
                    Pawn pawn = pawns[pawnIndex];
                    if (pawn != null
                        && !pawn.Dead
                        && pawn.Faction == Faction.OfPlayer
                        && pawn.def?.defName == requiredPawnDefName)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref durationTicks, "durationTicks", 30000);
            Scribe_Values.Look(
                ref activeDescriptionKey,
                "activeDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_Values.Look(ref completionTick, "completionTick", -1);
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(ref requiredPawnDefName, "requiredPawnDefName");
            Scribe_Values.Look(ref waitingDescriptionKey, "waitingDescriptionKey");
            Scribe_Values.Look(ref progressTicks, "progressTicks", 0);
            Scribe_Values.Look(ref waiting, "waiting", false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            durationTicks = 60;
        }
    }

    public sealed class QuestNode_MaidnoidTimedInterlude : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int durationTicks = 30000;
        public string activeDescriptionKey;
        public string completedDescriptionKey;
        public string requiredPawnDefName;
        public string waitingDescriptionKey;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidTimedInterlude
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                durationTicks = durationTicks,
                activeDescriptionKey = activeDescriptionKey,
                completedDescriptionKey = completedDescriptionKey,
                requiredPawnDefName = requiredPawnDefName,
                waitingDescriptionKey = waitingDescriptionKey
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidSortieAftermath
        : QuestPartActivable
    {
        public int analysisTicks = 60000;

        private int completionTick = -1;
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_SortieAftermath_Complete".Translate()
                : "MaidnoidAdventures_SortieAftermath_Progress".Translate();

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            if (completionTick < 0)
            {
                completionTick =
                    Find.TickManager.TicksGame + analysisTicks;
            }

            if (Find.TickManager.TicksGame < completionTick)
            {
                return;
            }

            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_SortieAftermath_WreckageLabel".Translate(),
                "MaidnoidAdventures_SortieAftermath_WreckageText".Translate(),
                LetterDefOf.PositiveEvent);

            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref analysisTicks, "analysisTicks", 60000);
            Scribe_Values.Look(ref completionTick, "completionTick", -1);
            Scribe_Values.Look(ref completed, "completed", false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            analysisTicks = 60;
        }
    }

    public sealed class QuestNode_MaidnoidSortieAftermath : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int analysisTicks = 60000;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieRecoveryTeamDefeated)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieAftermathAnalyzed);
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSortieAftermath
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                analysisTicks = analysisTicks
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidSortieFrontReport
        : QuestPartActivable
    {
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_SortieFrontReport_Complete".Translate()
                : "MaidnoidAdventures_SortieFrontReport_Awaiting".Translate();

        public bool TryMarkReady(Map map)
        {
            if (completed || map?.IsPlayerHome != true)
            {
                return false;
            }

            completed = true;
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.SortieFrontReportReady);
            Messages.Message(
                "MaidnoidAdventures_SortieFrontReport_Ready".Translate(),
                MessageTypeDefOf.PositiveEvent,
                false);
            Complete();
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidSortieFrontReport : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieAftermathAnalyzed)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieFrontReportReady)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSortieFrontReport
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

    public sealed class FloatMenuOptionProvider_MaidnoidSortieFrontReport
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || clickedPawn?.Faction != Faction.OfPlayer
                || clickedPawn.Map?.IsPlayerHome != true)
            {
                yield break;
            }

            bool sortieEndpoint =
                SortieCoreUtility.IsSupportedSortie(clickedPawn);
            bool mechlinkEndpoint =
                MaidnoidSortieChapterQuestUtility.HasMechlink(clickedPawn);
            if (!sortieEndpoint && !mechlinkEndpoint)
            {
                yield break;
            }

            QuestPart_MaidnoidSortieFrontReport part =
                MaidnoidSortieChapterQuestUtility.FindActivePart<
                    QuestPart_MaidnoidSortieFrontReport>(
                    MaidnoidSortieChapterQuestUtility
                        .FrontReportQuestDefName);
            if (part == null)
            {
                yield break;
            }

            FloatMenuOption option =
                MaidnoidOperationApprovalUtility.CreateOption(
                    worker,
                    clickedPawn);
            if (option != null)
            {
                yield return option;
            }
        }
    }
}
