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
    internal enum MaidnoidSortieFieldDeploymentStage
    {
        AwaitingFormation,
        RaidPending,
        RaidActive,
        Completed
    }

    internal static class MaidnoidSortieFieldDeploymentUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_SortieFieldDeployment";

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.SortieProductionUnlocked)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted))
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

        public static Map FindReadyMap()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return null;
            }

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                bool hasSortie = false;
                int dandylionCount = 0;
                IReadOnlyList<Pawn> pawns =
                    map.mapPawns.AllPawnsSpawned;
                for (int pawnIndex = 0;
                    pawnIndex < pawns.Count;
                    pawnIndex++)
                {
                    Pawn pawn = pawns[pawnIndex];
                    if (pawn?.Faction != Faction.OfPlayer
                        || pawn.Dead
                        || pawn.Downed)
                    {
                        continue;
                    }

                    if (SortieCoreUtility.IsSupportedSortie(pawn))
                    {
                        hasSortie = true;
                    }
                    else if (pawn.def?.defName == "Mech_LionSpawn")
                    {
                        dandylionCount++;
                    }
                }

                if (hasSortie && dandylionCount >= 2)
                {
                    return map;
                }
            }

            return null;
        }
    }

    public sealed class QuestPart_MaidnoidSortieFieldDeployment
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string LionheartCoreDefName = "Subcorelion";
        private const int BriefingToRaidDelayTicks = 60000;
        private const int RaidRetryTicks = 2500;

        public float raidPointsFactor = 0.75f;
        public float raidMinPoints = 300f;

        private MaidnoidSortieFieldDeploymentStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private bool briefingSent;
        private bool rewardDelivered;

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidSortieFieldDeploymentStage.RaidPending:
                        return "MaidnoidAdventures_SortieField_RaidPending"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.RaidActive:
                        return "MaidnoidAdventures_SortieField_RaidActive"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.Completed:
                        return "MaidnoidAdventures_SortieField_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_SortieField_Awaiting"
                            .Translate();
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            MaintainThreatReservation();
            switch (stage)
            {
                case MaidnoidSortieFieldDeploymentStage.AwaitingFormation:
                    TryConfirmFormation();
                    break;
                case MaidnoidSortieFieldDeploymentStage.RaidPending:
                    TryStartRaid();
                    break;
                case MaidnoidSortieFieldDeploymentStage.RaidActive:
                    if (WaveDefeated())
                    {
                        FinishDeployment();
                    }
                    break;
            }
        }

        private void TryConfirmFormation()
        {
            targetMap = MaidnoidSortieFieldDeploymentUtility.FindReadyMap();
            if (targetMap == null)
            {
                return;
            }

            stage = MaidnoidSortieFieldDeploymentStage.RaidPending;
            nextActionTick =
                Find.TickManager.TicksGame + BriefingToRaidDelayTicks;
            MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            if (!briefingSent)
            {
                briefingSent = true;
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_SortieField_BriefingLabel"
                        .Translate(),
                    "MaidnoidAdventures_SortieField_BriefingText"
                        .Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
            }
        }

        private void TryStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            if (targetMap == null || !targetMap.IsPlayerHome)
            {
                MaidnoidCampaignThreatUtility.Release(
                    targetMap,
                    quest.id);
                stage =
                    MaidnoidSortieFieldDeploymentStage.AwaitingFormation;
                nextActionTick = -1;
                return;
            }

            if (!MaidnoidCampaignThreatUtility.CanLaunch(
                targetMap,
                quest.id))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    UnicaFactionDefName);
            if (faction == null)
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            var existingPawnIds = new HashSet<int>();
            IReadOnlyList<Pawn> before =
                targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < before.Count; index++)
            {
                existingPawnIds.Add(before[index].thingIDNumber);
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.points = Mathf.Max(
                raidMinPoints,
                parms.points * raidPointsFactor);
            parms.customLetterLabel =
                "MaidnoidAdventures_SortieField_RaidLabel".Translate();
            parms.customLetterText =
                "MaidnoidAdventures_SortieField_RaidText"
                    .Translate(faction.Name);

            if (!RimWorld.IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            trackedRaiders.Clear();
            IReadOnlyList<Pawn> after =
                targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < after.Count; index++)
            {
                Pawn pawn = after[index];
                if (pawn?.Faction == faction
                    && !existingPawnIds.Contains(pawn.thingIDNumber))
                {
                    trackedRaiders.Add(pawn);
                }
            }

            stage = MaidnoidSortieFieldDeploymentStage.RaidActive;
            nextActionTick = -1;
        }

        private bool WaveDefeated()
        {
            if (trackedRaiders == null || trackedRaiders.Count == 0)
            {
                return true;
            }

            for (int index = trackedRaiders.Count - 1; index >= 0; index--)
            {
                Pawn pawn = trackedRaiders[index];
                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || !pawn.Spawned
                    || pawn.Map != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        private void FinishDeployment()
        {
            if (!rewardDelivered)
            {
                rewardDelivered = TryDeliverRecoveredCore();
                if (!rewardDelivered)
                {
                    return;
                }
            }

            stage = MaidnoidSortieFieldDeploymentStage.Completed;
            trackedRaiders.Clear();
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            Complete();
        }

        private void MaintainThreatReservation()
        {
            if ((stage
                    == MaidnoidSortieFieldDeploymentStage.RaidPending
                 || stage
                    == MaidnoidSortieFieldDeploymentStage.RaidActive)
                && targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(
                    targetMap,
                    quest.id);
            }
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        private bool TryDeliverRecoveredCore()
        {
            ThingDef coreDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    LionheartCoreDefName);
            if (coreDef == null
                || targetMap == null
                || !targetMap.IsPlayerHome)
            {
                Log.Warning(
                    "[MaidnoidAdventures] The recovered Lionheart "
                    + "subcore could not be delivered; retrying.");
                return false;
            }

            Thing core = ThingMaker.MakeThing(coreDef);
            if (!GenPlace.TryPlaceThing(
                core,
                targetMap.Center,
                targetMap,
                ThingPlaceMode.Near))
            {
                core.Destroy(DestroyMode.Vanish);
                return false;
            }

            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidSortieFieldDeploymentStage.AwaitingFormation);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_Values.Look(ref briefingSent, "briefingSent", false);
            Scribe_Values.Look(ref rewardDelivered, "rewardDelivered", false);
            Scribe_Values.Look(
                ref raidPointsFactor,
                "raidPointsFactor",
                0.75f);
            Scribe_Values.Look(
                ref raidMinPoints,
                "raidMinPoints",
                300f);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
            }
        }
    }

    public sealed class QuestNode_MaidnoidSortieFieldDeployment
        : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public float raidPointsFactor = 0.75f;
        public float raidMinPoints = 300f;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieProductionUnlocked)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidSortieFieldDeployment
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                raidPointsFactor = raidPointsFactor,
                raidMinPoints = raidMinPoints
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public static class MaidnoidSortieFieldDeploymentDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "1장 3편: 첫 현지 전선 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled =
                MaidnoidSortieFieldDeploymentUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_SortieField_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_SortieField_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
