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
    internal static class MaidnoidSortieProductionLineUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_SortieProductionLine";
        private const string SortieDefName = "Mech_Sortie";

        public static MaidnoidProductionCalibrationState CurrentState()
        {
            return MaidnoidProductionEnvironment.Evaluate(
                SortieDefName,
                requireComms: false);
        }

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.SortieCorpsUnlocked)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieProductionUnlocked))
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
    }

    public sealed class QuestPart_MaidnoidSortieProductionLine
        : QuestPartActivable
    {
        public int requiredTicks = 15000;

        private int validatedTicks;
        private bool completed;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_SortieProduction_Complete"
                        .Translate();
                }

                switch (MaidnoidSortieProductionLineUtility.CurrentState())
                {
                    case MaidnoidProductionCalibrationState.NeedMechanitor:
                        return "MaidnoidAdventures_SortieProduction_NeedMechanitor"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedCommander:
                        return "MaidnoidAdventures_SortieProduction_NeedSortie"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedGestator:
                        return "MaidnoidAdventures_SortieProduction_NeedGestator"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedSameMap:
                        return "MaidnoidAdventures_SortieProduction_NeedSameMap"
                            .Translate();
                }

                int percentage = requiredTicks <= 0
                    ? 100
                    : Mathf.Clamp(
                        Mathf.FloorToInt(
                            validatedTicks * 100f / requiredTicks),
                        0,
                        100);
                return "MaidnoidAdventures_SortieProduction_Progress"
                    .Translate(percentage);
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60
                || MaidnoidSortieProductionLineUtility.CurrentState()
                    != MaidnoidProductionCalibrationState.Ready)
            {
                return;
            }

            validatedTicks += 60;
            if (validatedTicks >= requiredTicks)
            {
                CompleteValidation();
            }
        }

        public void CompleteValidation()
        {
            if (completed)
            {
                return;
            }

            validatedTicks = requiredTicks;
            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref requiredTicks, "requiredTicks", 15000);
            Scribe_Values.Look(ref validatedTicks, "validatedTicks", 0);
            Scribe_Values.Look(ref completed, "completed", false);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            requiredTicks = 60;
        }
    }

    public sealed class QuestNode_MaidnoidSortieProductionLine
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int requiredTicks = 15000;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieCorpsUnlocked)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieProductionUnlocked)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSortieProductionLine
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

    public static class MaidnoidSortieProductionLineDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "1장 2편: 라이언하트 생산선 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled =
                MaidnoidSortieProductionLineUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_SortieProduction_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_SortieProduction_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "1장 2편: 라이언하트 생산선 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest =
                MaidnoidSortieProductionLineUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidSortieProductionLine part)
                    {
                        part.CompleteValidation();
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_SortieProduction_DebugNoQuest"
                    .Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
