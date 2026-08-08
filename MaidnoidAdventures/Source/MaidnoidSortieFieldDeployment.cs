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
    internal enum MaidnoidSortieFieldDeploymentStage
    {
        RaidPending,
        RaidActive,
        AwaitingCapture,
        Completed
    }

    internal static class MaidnoidSortieForemanIdentity
    {
        private const string ForemanKindDefName =
            "MaidnoidAdventures_UnicaRecoveryForeman";

        public static void Assign(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            pawn.Name = new NameTriple(
                "MaidnoidAdventures_SortieField_ForemanFirst"
                    .Translate()
                    .ToString(),
                "MaidnoidAdventures_SortieField_ForemanNick"
                    .Translate()
                    .ToString(),
                "MaidnoidAdventures_SortieField_ForemanLast"
                    .Translate()
                    .ToString());
        }

        public static void RepairLegacyName(Pawn pawn)
        {
            if (pawn?.kindDef?.defName != ForemanKindDefName
                || !(pawn.Name is NameSingle legacyName))
            {
                return;
            }

            string fullName = legacyName.Name;
            if (fullName == "세르게이 ‘하운드’ 수리코프"
                || fullName == "Sergei “Hound” Surikov"
                || fullName == "유니카 회수대 반장"
                || fullName == "Unica recovery foreman")
            {
                Assign(pawn);
            }
        }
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
                    MaidnoidMilestone.SortieLocalFrontDeclared)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieRecoveryTeamDefeated))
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

        // 1장 회수대는 일반 로스터 추첨에 맡기지 않고 총 습격 포인트 안에서
        // 이 종류 한 명을 먼저 예약한다. Def가 사라진 비정상 환경에서는
        // 일반 인간형을 지휘관으로 고르는 구세이브용 예비 경로만 사용한다.
        private const string ForemanKindDefName =
            "MaidnoidAdventures_UnicaRecoveryForeman";
        private const int BriefingToRaidDelayTicks = 120000;
        private const int CaptureWindowTicks = 60000;
        private const int RaidRetryTicks = 2500;

        public float raidPointsFactor = 0.75f;
        public float raidMinPoints = 300f;

        private MaidnoidSortieFieldDeploymentStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private Pawn recoveryForeman;
        private Thing recoveredCore;
        private bool briefingSent;
        private bool rewardDelivered;
        private bool corePlacementValidated;
        private int captureDeadlineTick = -1;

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
                    case MaidnoidSortieFieldDeploymentStage.AwaitingCapture:
                        return "MaidnoidAdventures_SortieField_AwaitingCapture"
                            .Translate();
                    case MaidnoidSortieFieldDeploymentStage.Completed:
                        return "MaidnoidAdventures_SortieField_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_SortieField_RaidPending"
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
            MaidnoidSortieForemanIdentity.RepairLegacyName(
                recoveryForeman);
            switch (stage)
            {
                case MaidnoidSortieFieldDeploymentStage.RaidPending:
                    PrepareAndStartRaid();
                    break;
                case MaidnoidSortieFieldDeploymentStage.RaidActive:
                    if (WaveDefeated())
                    {
                        BeginAftermath();
                    }
                    break;
                case MaidnoidSortieFieldDeploymentStage.AwaitingCapture:
                    CheckCaptureOutcome();
                    break;
            }
        }

        private void PrepareAndStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            }
            else
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            if (!briefingSent)
            {
                briefingSent = true;
                nextActionTick = now + BriefingToRaidDelayTicks;
                Find.LetterStack?.ReceiveLetter(
                    "MaidnoidAdventures_SortieField_BriefingLabel"
                        .Translate(),
                    "MaidnoidAdventures_SortieField_BriefingText"
                        .Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
            }

            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            TryStartRaid();
        }

        private void TryStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                MaidnoidCampaignThreatUtility.Release(
                    targetMap,
                    quest.id);
                targetMap = Find.AnyPlayerHomeMap;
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

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            float totalPoints = Mathf.Max(
                raidMinPoints,
                parms.points * raidPointsFactor);
            PawnKindDef foremanKind =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    ForemanKindDefName);
            if (!MaidnoidFixedRaidUtility.TrySpawnBudgetedEdgeAssault(
                    targetMap,
                    faction,
                    foremanKind,
                    totalPoints,
                    "MaidnoidAdventures_SortieField_RaidLabel"
                        .Translate(),
                    "MaidnoidAdventures_SortieField_RaidText"
                        .Translate(faction.Name),
                    MaidnoidRaidRosterPolicy.UnicaRecoveryTeam,
                    out List<Pawn> spawnedRaiders,
                    out Pawn spawnedForeman))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            trackedRaiders.Clear();
            trackedRaiders.AddRange(spawnedRaiders);
            recoveryForeman = spawnedForeman;
            if (recoveryForeman == null)
            {
                for (int index = 0;
                     index < trackedRaiders.Count;
                     index++)
                {
                    Pawn pawn = trackedRaiders[index];
                    if (pawn?.RaceProps?.Humanlike == true)
                    {
                        recoveryForeman = pawn;
                        break;
                    }
                }
            }

            if (recoveryForeman != null)
            {
                MaidnoidSortieForemanIdentity.Assign(recoveryForeman);
                Messages.Message(
                    "MaidnoidAdventures_SortieField_ForemanIdentified"
                        .Translate(recoveryForeman.Name.ToStringFull),
                    recoveryForeman,
                    MessageTypeDefOf.CautionInput,
                    false);
            }

            TryGiveCoreToForeman();
            stage = MaidnoidSortieFieldDeploymentStage.RaidActive;
            nextActionTick = -1;
        }

        private void TryGiveCoreToForeman()
        {
            if (recoveryForeman?.inventory?.innerContainer == null)
            {
                return;
            }

            ThingDef coreDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    LionheartCoreDefName);
            if (coreDef == null)
            {
                return;
            }

            Thing core = ThingMaker.MakeThing(coreDef);
            if (recoveryForeman.inventory.innerContainer.TryAdd(core))
            {
                recoveredCore = core;
            }
            else
            {
                core.Destroy(DestroyMode.Vanish);
            }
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
                    || pawn.IsPrisonerOfColony
                    || !pawn.Spawned
                    || pawn.Map != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        private void BeginAftermath()
        {
            if (!rewardDelivered)
            {
                rewardDelivered = TryDeliverRecoveredCore();
                if (!rewardDelivered)
                {
                    return;
                }
            }

            trackedRaiders.Clear();
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            stage = MaidnoidSortieFieldDeploymentStage.AwaitingCapture;
            captureDeadlineTick =
                Find.TickManager.TicksGame + CaptureWindowTicks;
            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_SortieField_AftermathLabel"
                    .Translate(),
                "MaidnoidAdventures_SortieField_AftermathText"
                    .Translate(),
                LetterDefOf.NeutralEvent,
                targetMap == null
                    ? null
                    : new TargetInfo(targetMap.Center, targetMap));
        }

        private void CheckCaptureOutcome()
        {
            bool captured =
                recoveryForeman?.IsPrisonerOfColony == true;
            if (!captured
                && Find.TickManager.TicksGame < captureDeadlineTick)
            {
                return;
            }

            if (captured)
            {
                MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                    MaidnoidMilestone.SortieForemanCaptured);
            }

            stage = MaidnoidSortieFieldDeploymentStage.Completed;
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
                || !MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                Log.Warning(
                    "[MaidnoidAdventures] The recovered Lionheart "
                    + "subcore could not be delivered; retrying.");
                return false;
            }

            Thing core = recoveredCore;
            if (core != null && !core.Destroyed)
            {
                if (core.Spawned && core.Map == targetMap)
                {
                    corePlacementValidated =
                        IsReachableByPlayerPawn(core.Position);
                    if (corePlacementValidated)
                    {
                        return true;
                    }

                    return TryRelocateSpawnedCore(core);
                }

                core.holdingOwner?.Remove(core);
            }
            else
            {
                core = ThingMaker.MakeThing(coreDef);
                recoveredCore = core;
            }

            if (!TryPlaceRecoveredCore(core))
            {
                core.Destroy(DestroyMode.Vanish);
                return false;
            }

            corePlacementValidated = true;
            return true;
        }

        private bool TryPlaceRecoveredCore(Thing core)
        {
            return core != null
                && GenPlace.TryPlaceThing(
                    core,
                    RecoveredCoreDropAnchor(),
                    targetMap,
                    ThingPlaceMode.Near);
        }

        private bool TryRelocateSpawnedCore(Thing core)
        {
            if (core?.Spawned != true || core.Map != targetMap)
            {
                return false;
            }

            IntVec3 previousPosition = core.Position;
            Map previousMap = core.Map;
            core.DeSpawn();
            if (TryPlaceRecoveredCore(core))
            {
                corePlacementValidated = true;
                return true;
            }

            GenSpawn.Spawn(
                core,
                previousPosition,
                previousMap,
                WipeMode.Vanish);
            return false;
        }

        private IntVec3 RecoveredCoreDropAnchor()
        {
            if (recoveryForeman?.Spawned == true
                && recoveryForeman.Map == targetMap)
            {
                return recoveryForeman.Position;
            }

            Corpse corpse = recoveryForeman?.Corpse;
            if (corpse?.Spawned == true && corpse.Map == targetMap)
            {
                return corpse.Position;
            }

            IReadOnlyList<Pawn> pawns = targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer && !pawn.Dead)
                {
                    return pawn.Position;
                }
            }

            return targetMap.Center;
        }

        private bool IsReachableByPlayerPawn(IntVec3 cell)
        {
            if (targetMap == null || !cell.InBounds(targetMap))
            {
                return false;
            }

            IReadOnlyList<Pawn> pawns = targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && !pawn.Dead
                    && !pawn.Downed
                    && pawn.CanReach(
                        cell,
                        PathEndMode.OnCell,
                        Danger.Deadly))
                {
                    return true;
                }
            }

            return false;
        }

        private void RepairLegacyCorePlacement()
        {
            if (corePlacementValidated
                || !rewardDelivered
                || recoveredCore?.Spawned != true
                || recoveredCore.Map != targetMap)
            {
                return;
            }

            if (IsReachableByPlayerPawn(recoveredCore.Position))
            {
                corePlacementValidated = true;
                return;
            }

            TryRelocateSpawnedCore(recoveredCore);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidSortieFieldDeploymentStage.RaidPending);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_References.Look(
                ref recoveryForeman,
                "recoveryForeman");
            Scribe_References.Look(ref recoveredCore, "recoveredCore");
            Scribe_Values.Look(ref briefingSent, "briefingSent", false);
            Scribe_Values.Look(ref rewardDelivered, "rewardDelivered", false);
            Scribe_Values.Look(
                ref corePlacementValidated,
                "corePlacementValidated",
                false);
            Scribe_Values.Look(
                ref captureDeadlineTick,
                "captureDeadlineTick",
                -1);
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
                LongEventHandler.ExecuteWhenFinished(
                    RepairLegacyCorePlacement);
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
                    MaidnoidMilestone.SortieLocalFrontDeclared)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieRecoveryTeamDefeated)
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
            "1장 6편: 회수대 격퇴 임무 발행",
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
