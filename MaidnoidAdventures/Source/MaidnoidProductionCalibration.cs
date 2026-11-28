using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal enum MaidnoidProductionCalibrationState
    {
        Ready,
        NeedMechanitor,
        NeedCommander,
        NeedComms,
        NeedGestator,
        NeedSameMap
    }

    internal static class MaidnoidProductionCalibrationUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianProductionCalibration";

        public static MaidnoidProductionCalibrationState CurrentState()
        {
            return MaidnoidProductionEnvironment.Evaluate(
                null,
                requireComms: true);
        }

        public static bool TryScheduleIfReady()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianProductionUnlocked))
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

    public sealed class QuestPart_MaidnoidProductionCalibration
        : QuestPartActivable
    {
        public int requiredTicks = 30000;

        private int calibratedTicks;
        private bool completed;

        public override string DescriptionPart
        {
            get
            {
                if (completed)
                {
                    return "MaidnoidAdventures_ProductionCalibration_Complete"
                        .Translate();
                }

                switch (MaidnoidProductionCalibrationUtility.CurrentState())
                {
                    case MaidnoidProductionCalibrationState.NeedMechanitor:
                        return "MaidnoidAdventures_ProductionCalibration_NeedMechanitor"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedComms:
                        return "MaidnoidAdventures_ProductionCalibration_NeedComms"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedGestator:
                        return "MaidnoidAdventures_ProductionCalibration_NeedGestator"
                            .Translate();
                    case MaidnoidProductionCalibrationState.NeedSameMap:
                        return "MaidnoidAdventures_ProductionCalibration_NeedSameMap"
                            .Translate();
                }

                int percentage = requiredTicks <= 0
                    ? 100
                    : Mathf.Clamp(
                        Mathf.FloorToInt(
                            calibratedTicks * 100f / requiredTicks),
                        0,
                        100);
                return "MaidnoidAdventures_ProductionCalibration_Progress"
                    .Translate(percentage);
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager.TicksGame % 60 != quest.id % 60
                || MaidnoidProductionCalibrationUtility.CurrentState()
                    != MaidnoidProductionCalibrationState.Ready)
            {
                return;
            }

            calibratedTicks += 60;
            if (calibratedTicks >= requiredTicks)
            {
                CompleteCalibration();
            }
        }

        public void CompleteCalibration()
        {
            if (completed)
            {
                return;
            }

            calibratedTicks = requiredTicks;
            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref requiredTicks,
                "requiredTicks",
                30000);
            Scribe_Values.Look(
                ref calibratedTicks,
                "calibratedTicks",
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

    public sealed class QuestNode_MaidnoidProductionCalibration
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int requiredTicks = 30000;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianProductionUnlocked)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidProductionCalibration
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
}
