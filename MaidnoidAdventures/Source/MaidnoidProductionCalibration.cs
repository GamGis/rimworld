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
    internal enum MaidnoidProductionCalibrationState
    {
        Ready,
        NeedMechanitor,
        NeedComms,
        NeedGestator,
        NeedSameMap
    }

    internal static class MaidnoidProductionCalibrationUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianProductionCalibration";

        private const string CommsConsoleDefName = "CommsConsole";
        private const string MechGestatorDefName = "MechGestator";

        private static ThingDef commsConsoleDef;
        private static ThingDef mechGestatorDef;

        public static MaidnoidProductionCalibrationState CurrentState()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return MaidnoidProductionCalibrationState.NeedMechanitor;
            }

            bool hasMechanitor = false;
            bool hasComms = false;
            bool hasGestator = false;

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map == null || !map.IsPlayerHome)
                {
                    continue;
                }

                bool mapHasMechanitor = HasMechanitor(map);
                bool mapHasComms = HasPoweredBuilding(
                    map,
                    CommsConsoleDef);
                bool mapHasGestator = HasPoweredBuilding(
                    map,
                    MechGestatorDef);

                if (mapHasMechanitor
                    && mapHasComms
                    && mapHasGestator)
                {
                    return MaidnoidProductionCalibrationState.Ready;
                }

                hasMechanitor |= mapHasMechanitor;
                hasComms |= mapHasComms;
                hasGestator |= mapHasGestator;
            }

            if (!hasMechanitor)
            {
                return MaidnoidProductionCalibrationState.NeedMechanitor;
            }

            if (!hasComms)
            {
                return MaidnoidProductionCalibrationState.NeedComms;
            }

            if (!hasGestator)
            {
                return MaidnoidProductionCalibrationState.NeedGestator;
            }

            // 세 조건이 서로 다른 지도에 흩어져 있으면 한 공정을 검증할 수 없다.
            return MaidnoidProductionCalibrationState.NeedSameMap;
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

        private static ThingDef CommsConsoleDef =>
            commsConsoleDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    CommsConsoleDefName);

        private static ThingDef MechGestatorDef =>
            mechGestatorDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    MechGestatorDefName);

        private static bool HasMechanitor(Map map)
        {
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return false;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn pawn = colonists[index];
                if (pawn?.health?.hediffSet?.HasHediff(
                    HediffDefOf.MechlinkImplant) == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasPoweredBuilding(
            Map map,
            ThingDef buildingDef)
        {
            if (map?.listerThings == null || buildingDef == null)
            {
                return false;
            }

            List<Thing> buildings =
                map.listerThings.ThingsOfDef(buildingDef);
            for (int index = 0; index < buildings.Count; index++)
            {
                CompPowerTrader power =
                    buildings[index]?.TryGetComp<CompPowerTrader>();
                if (power?.PowerOn == true)
                {
                    return true;
                }
            }

            return false;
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

    public static class MaidnoidProductionCalibrationDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 후속: 생산 인증 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled =
                MaidnoidProductionCalibrationUtility.TryScheduleIfReady();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_ProductionCalibration_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_ProductionCalibration_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 후속: 생산 검증 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest =
                MaidnoidProductionCalibrationUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidProductionCalibration part)
                    {
                        part.CompleteCalibration();
                        Messages.Message(
                            "MaidnoidAdventures_ProductionCalibration_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_ProductionCalibration_DebugNoQuest"
                    .Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
