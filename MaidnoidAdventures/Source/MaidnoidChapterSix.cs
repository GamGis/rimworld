using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MaidnoidAdventures
{
    internal enum MaidnoidChapterSixStage
    {
        WaitingForArrival,
        BetrayalPending,
        BattleActive,
        CoreReleased,
        Restored,
        // 기존 세이브의 enum 정수값을 보존해야 하므로 새 단계는 끝에만 추가한다.
        ReinforcementsIncoming
    }

    // 원본 코어 자체에는 즉시 복원 기즈모를 두지 않는다. 대형 배양기의
    // 전용 레시피가 이 코어를 서브코어 대신 소비하고 바닐라 배양 절차를
    // 끝까지 소유한다.
    public sealed class Thing_ShepherdiOriginalCore : ThingWithComps
    {
    }

    public sealed class PlaceWorker_OnlyOneShepherdiChassis : PlaceWorker
    {
        public override bool IsBuildDesignatorVisible(BuildableDef def)
        {
            return false;
        }

        public override AcceptanceReport AllowsPlacing(
            BuildableDef checkingDef,
            IntVec3 loc,
            Rot4 rot,
            Map map,
            Thing thingToIgnore = null,
            Thing thing = null)
        {
            if (!MaidnoidChapterSixUtility.CanPlaceChassisOn(map))
            {
                return "MaidnoidAdventures_Chapter6_AssembleChassis_Inactive"
                    .Translate();
            }

            IReadOnlyList<Thing> things = map?.listerThings?.AllThings;
            if (things == null)
            {
                return false;
            }

            for (int index = 0; index < things.Count; index++)
            {
                Thing existing = things[index];
                if (existing == thingToIgnore)
                {
                    continue;
                }

                if (existing?.def == checkingDef
                    || existing?.def?.entityDefToBuild == checkingDef)
                {
                    return "MaidnoidAdventures_Chapter6_AssembleChassis_Exists"
                        .Translate();
                }
            }

            return AcceptanceReport.WasAccepted;
        }
    }

    public sealed class Building_ShepherdiDormantChassis : Building
    {
        public override string GetInspectString()
        {
            string baseText = base.GetInspectString();
            string status = "MaidnoidAdventures_Chapter6_Chassis_Inspect"
                .Translate();
            return baseText.NullOrEmpty()
                ? status
                : baseText + "\n" + status;
        }
    }

    public sealed class QuestPart_MaidnoidChapterSixFinale
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const float UnicaRetreatLossFraction = 0.35f;
        private const int MinimumUnicaLosses = 3;
        private const int BattleArrivalGraceTicks = 1800;
        private const int RetryTicks = 2500;

        public WorldObject targetSite;
        public string chassisDefName;
        public string coreDefName;
        public string shepherdiKindDefName;
        public string awaitingBattleDescriptionKey;
        public string engagementDescriptionKey;
        public string battleDescriptionKey;
        public string coreReleasedDescriptionKey;
        public string restoredDescriptionKey;
        public string betrayalLetterLabelKey;
        public string betrayalLetterTextKey;
        public string coreLetterLabelKey;
        public string coreLetterTextKey;

        private MaidnoidChapterSixStage stage;
        private Map homeMap;
        private Thing chassis;
        private Thing core;
        private Pawn gestatedShepherdi;
        private Pawn shenlongRepresentative;
        private int initialUnicaCombatants = -1;
        private int nextActionTick = -1;
        private int battleCanClearTick = -1;
        private Faction unicaFaction;
        private Faction shenlongFaction;
        private bool relationChanged;
        private FactionRelationKind previousRelationKind =
            FactionRelationKind.Neutral;
        private int previousUnicaGoodwill;
        private int previousShenlongGoodwill;
        public bool requiresPlayerChassisAssembly;
        public int restorationFlowVersion;

        public override string DescriptionPart
        {
            get
            {
                string key = stage switch
                {
                    MaidnoidChapterSixStage.WaitingForArrival =>
                        awaitingBattleDescriptionKey,
                    MaidnoidChapterSixStage.BetrayalPending =>
                        engagementDescriptionKey,
                    MaidnoidChapterSixStage.ReinforcementsIncoming =>
                        engagementDescriptionKey,
                    MaidnoidChapterSixStage.BattleActive =>
                        battleDescriptionKey,
                    MaidnoidChapterSixStage.CoreReleased =>
                        coreReleasedDescriptionKey,
                    MaidnoidChapterSixStage.Restored =>
                        restoredDescriptionKey,
                    _ => awaitingBattleDescriptionKey
                };
                return key.NullOrEmpty() ? null : key.Translate();
            }
        }

        // The original-core gestation recipe is offered only between the seal opening and the restoration.
        internal bool AwaitsOriginalGestation =>
            State == QuestPartState.Enabled
            && stage == MaidnoidChapterSixStage.CoreReleased;

        internal bool IsRestorationTarget(Thing thing)
        {
            return State == QuestPartState.Enabled
                && stage == MaidnoidChapterSixStage.CoreReleased
                && thing != null
                && thing == chassis
                && !thing.Destroyed;
        }

        internal Thing CoreOnMap(Map map)
        {
            if (stage != MaidnoidChapterSixStage.CoreReleased
                || core == null
                || core.Destroyed
                || core.MapHeld != map
                || !core.Spawned)
            {
                return null;
            }

            return core;
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled
                || stage == MaidnoidChapterSixStage.Restored
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            MigrateLegacyAutomaticChassis();
            if (TryFinalizeGestatedShepherdi())
            {
                return;
            }

            Map battleMap = (targetSite as MapParent)?.Map;
            if (battleMap == null)
            {
                return;
            }

            EnsureEnemyLeaderCommandImplants();
            bool playerPresent = PlayerPresent(battleMap);
            if ((stage == MaidnoidChapterSixStage.WaitingForArrival
                    || stage == MaidnoidChapterSixStage.BetrayalPending)
                && !playerPresent)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (stage == MaidnoidChapterSixStage.WaitingForArrival)
            {
                if (!TryRecordInitialUnicaForce(battleMap)
                    || !TryEstablishJointGarrison(battleMap))
                {
                    return;
                }

                stage = MaidnoidChapterSixStage.BetrayalPending;
                return;
            }

            if (stage == MaidnoidChapterSixStage.BetrayalPending)
            {
                if (!TryRecordInitialUnicaForce(battleMap)
                    || !UnicaRetreatThresholdReached(battleMap)
                    || !ShenlongRepresentativeArrived(battleMap)
                    || !MakeFactionsHostile())
                {
                    return;
                }

                RallyFactionSurvivors(battleMap, unicaFaction);
                RallyFactionSurvivors(battleMap, shenlongFaction);
                stage = MaidnoidChapterSixStage.BattleActive;
                battleCanClearTick = now + BattleArrivalGraceTicks;
                Find.LetterStack?.ReceiveLetter(
                    betrayalLetterLabelKey.Translate(),
                    betrayalLetterTextKey.Translate(),
                    LetterDefOf.ThreatBig,
                    new TargetInfo(
                        shenlongRepresentative.Position,
                        battleMap));
                return;
            }

            if (stage == MaidnoidChapterSixStage.ReinforcementsIncoming)
            {
                if (!ShenlongRepresentativeArrived(battleMap)
                    || !MakeFactionsHostile())
                {
                    return;
                }

                RallyFactionSurvivors(battleMap, unicaFaction);
                RallyFactionSurvivors(battleMap, shenlongFaction);
                stage = MaidnoidChapterSixStage.BattleActive;
                battleCanClearTick = now + BattleArrivalGraceTicks;
                Find.LetterStack?.ReceiveLetter(
                    betrayalLetterLabelKey.Translate(),
                    betrayalLetterTextKey.Translate(),
                    LetterDefOf.ThreatBig,
                    new TargetInfo(
                        shenlongRepresentative.Position,
                        battleMap));
                return;
            }

            if (stage == MaidnoidChapterSixStage.BattleActive
                && !MakeFactionsHostile())
            {
                return;
            }

            if (stage == MaidnoidChapterSixStage.BattleActive
                && now >= battleCanClearTick
                && !HasActiveOpposition(battleMap))
            {
                TryReleaseCore(battleMap);
            }
        }

        private bool TryRecordInitialUnicaForce(Map map)
        {
            if (initialUnicaCombatants >= 0)
            {
                return initialUnicaCombatants > 0;
            }

            ResolveFactions();
            initialUnicaCombatants = CountActiveCombatants(
                map,
                unicaFaction);
            return initialUnicaCombatants > 0;
        }

        private bool UnicaRetreatThresholdReached(Map map)
        {
            if (initialUnicaCombatants <= 0)
            {
                return false;
            }

            int active = CountActiveCombatants(map, unicaFaction);
            int requiredLosses = Mathf.Min(
                initialUnicaCombatants,
                Mathf.Max(
                    MinimumUnicaLosses,
                    Mathf.CeilToInt(
                        initialUnicaCombatants
                        * UnicaRetreatLossFraction)));
            return initialUnicaCombatants - active >= requiredLosses;
        }

        private static int CountActiveCombatants(Map map, Faction faction)
        {
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null || faction == null)
            {
                return 0;
            }

            int count = 0;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == faction
                    && !pawn.Dead
                    && !pawn.Downed
                    && pawn.RaceProps?.Animal != true)
                {
                    count++;
                }
            }

            return count;
        }

        private void RallyFactionSurvivors(Map map, Faction faction)
        {
            ResolveFactions();
            IReadOnlyList<Pawn> allPawns = map?.mapPawns?.AllPawnsSpawned;
            if (allPawns == null || faction == null)
            {
                return;
            }

            var survivors = new List<Pawn>();
            var previousLords = new HashSet<Lord>();
            for (int index = 0; index < allPawns.Count; index++)
            {
                Pawn pawn = allPawns[index];
                if (pawn?.Faction != faction
                    || pawn.Dead
                    || pawn.Downed
                    || pawn.RaceProps?.Animal == true)
                {
                    continue;
                }

                Lord previousLord = pawn.GetLord();
                if (previousLord != null)
                {
                    previousLords.Add(previousLord);
                    previousLord.RemovePawn(pawn);
                }

                survivors.Add(pawn);
            }

            if (survivors.Count == 0)
            {
                return;
            }

            foreach (Lord previousLord in previousLords)
            {
                if (previousLord.ownedPawns.Count == 0
                    && map.lordManager.lords.Contains(previousLord))
                {
                    map.lordManager.RemoveLord(previousLord);
                }
            }

            LordMaker.MakeNewLord(
                faction,
                new LordJob_AssaultColony(
                    faction,
                    canKidnap: false,
                    canTimeoutOrFlee: false,
                    canSteal: false),
                map,
                survivors);
        }

        private void EnsureDormantChassis()
        {
            if (chassis != null && !chassis.Destroyed)
            {
                return;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(
                chassisDefName);
            if (def == null)
            {
                return;
            }

            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true)
                {
                    continue;
                }

                List<Thing> candidates = map.listerThings.ThingsOfDef(def);
                for (int index = 0; index < candidates.Count; index++)
                {
                    Thing candidate = candidates[index];
                    if (candidate?.Spawned == true
                        && !candidate.Destroyed
                        && candidate.Faction == Faction.OfPlayer)
                    {
                        chassis = candidate;
                        homeMap = map;
                        return;
                    }
                }
            }
        }

        private void MigrateLegacyAutomaticChassis()
        {
            if (restorationFlowVersion >= 2)
            {
                return;
            }

            EnsureDormantChassis();
            bool refundPlayerBuild = requiresPlayerChassisAssembly;
            requiresPlayerChassisAssembly = true;
            restorationFlowVersion = 2;
            if (stage == MaidnoidChapterSixStage.Restored
                || chassis?.Destroyed != false)
            {
                return;
            }

            Thing removed = chassis;
            chassis = null;
            if (refundPlayerBuild)
            {
                RefundLegacyChassis(removed);
            }
            DestroyQuestThing(removed);
            Messages.Message(
                "MaidnoidAdventures_Chapter6_Gestation_Migrated"
                    .Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        private static void RefundLegacyChassis(Thing legacyChassis)
        {
            Map map = legacyChassis?.MapHeld;
            IntVec3 position = legacyChassis?.PositionHeld
                ?? IntVec3.Invalid;
            List<ThingDefCountClass> costs = legacyChassis?.def?.CostList;
            if (map == null || !position.IsValid || costs.NullOrEmpty())
            {
                return;
            }

            for (int index = 0; index < costs.Count; index++)
            {
                ThingDefCountClass cost = costs[index];
                int remaining = cost?.count ?? 0;
                while (remaining > 0 && cost?.thingDef != null)
                {
                    Thing refund = ThingMaker.MakeThing(cost.thingDef);
                    refund.stackCount = Mathf.Min(
                        remaining,
                        cost.thingDef.stackLimit);
                    remaining -= refund.stackCount;
                    if (!GenPlace.TryPlaceThing(
                            refund,
                            position,
                            map,
                            ThingPlaceMode.Near))
                    {
                        refund.Destroy(DestroyMode.Vanish);
                    }
                }
            }
        }

        internal bool CanAssembleChassis(
            Thing suppliedCore,
            out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (State != QuestPartState.Enabled
                || stage != MaidnoidChapterSixStage.CoreReleased
                || suppliedCore != core
                || suppliedCore?.Spawned != true
                || suppliedCore.Map?.IsPlayerHome != true)
            {
                rejection =
                    "MaidnoidAdventures_Chapter6_AssembleChassis_Home"
                        .Translate();
                return false;
            }

            EnsureDormantChassis();
            if (chassis != null && !chassis.Destroyed)
            {
                rejection =
                    "MaidnoidAdventures_Chapter6_AssembleChassis_Exists"
                        .Translate();
                return false;
            }

            return true;
        }

        internal bool CanAssembleChassisOn(Map map)
        {
            return State == QuestPartState.Enabled
                && stage == MaidnoidChapterSixStage.CoreReleased
                && core?.Spawned == true
                && core.Map == map
                && map?.IsPlayerHome == true;
        }

        private bool TryScheduleBetrayalAssault(Map map)
        {
            ResolveFactions();
            Pawn guildmaster = shenlongFaction?.leader;
            if (shenlongFaction == null
                || guildmaster == null
                || guildmaster.Dead
                || guildmaster.Destroyed
                || guildmaster.Spawned)
            {
                nextActionTick = Find.TickManager.TicksGame + RetryTicks;
                return false;
            }

            IncidentParms budget = StorytellerUtility.DefaultParmsNow(
                IncidentCategoryDefOf.ThreatBig,
                map);
            float points = MaidnoidCampaignThreatUtility.ApplyChapterBudget(
                budget.points,
                2.325f,
                2250f,
                3900f);

            if (!MaidnoidFixedRaidUtility
                .TrySpawnBudgetedAssaultWithExistingPawn(
                    map,
                    shenlongFaction,
                    guildmaster,
                    points,
                    MaidnoidRaidArrivalPolicy.EdgeDropGroups,
                    out _))
            {
                nextActionTick = Find.TickManager.TicksGame + RetryTicks;
                return false;
            }

            shenlongRepresentative = guildmaster;
            return true;
        }

        private bool TryEstablishJointGarrison(Map map)
        {
            ResolveFactions();
            Pawn guildmaster = shenlongFaction?.leader;
            if (guildmaster?.Spawned == true && guildmaster.Map == map)
            {
                shenlongRepresentative = guildmaster;
                return true;
            }

            if (shenlongFaction == null
                || guildmaster == null
                || guildmaster.Dead
                || guildmaster.Destroyed
                || guildmaster.Spawned)
            {
                nextActionTick = Find.TickManager.TicksGame + RetryTicks;
                return false;
            }

            Pawn unicaLeader = unicaFaction?.leader;
            IntVec3 center = unicaLeader?.Spawned == true
                && unicaLeader.Map == map
                ? unicaLeader.Position
                : FindFactionCenter(map, unicaFaction);
            if (!center.IsValid)
            {
                nextActionTick = Find.TickManager.TicksGame + RetryTicks;
                return false;
            }

            IncidentParms budget = StorytellerUtility.DefaultParmsNow(
                IncidentCategoryDefOf.ThreatBig,
                map);
            float points = MaidnoidCampaignThreatUtility.ApplyChapterBudget(
                budget.points,
                2.325f,
                2250f,
                3900f);
            if (!MaidnoidFixedRaidUtility
                .TrySpawnBudgetedDefendersWithExistingPawn(
                    map,
                    shenlongFaction,
                    guildmaster,
                    points,
                    center,
                    out _))
            {
                nextActionTick = Find.TickManager.TicksGame + RetryTicks;
                return false;
            }

            shenlongRepresentative = guildmaster;
            nextActionTick = -1;
            return true;
        }

        private static IntVec3 FindFactionCenter(Map map, Faction faction)
        {
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null || faction == null)
            {
                return IntVec3.Invalid;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == faction && !pawn.Dead)
                {
                    return pawn.Position;
                }
            }

            return IntVec3.Invalid;
        }

        private bool ShenlongRepresentativeArrived(Map map)
        {
            ResolveFactions();
            shenlongRepresentative ??= shenlongFaction?.leader;
            return shenlongRepresentative?.Spawned == true
                && shenlongRepresentative.Map == map;
        }

        private void ResolveFactions()
        {
            unicaFaction ??= MaidnoidChapterOneUtility.FindLivingFaction(
                UnicaFactionDefName);
            shenlongFaction ??= MaidnoidChapterOneUtility.FindLivingFaction(
                ShenlongFactionDefName);
        }

        private void EnsureEnemyLeaderCommandImplants()
        {
            ResolveFactions();
            MaidnoidEnemyCommandUtility.EnsureEnemyCommandImplant(
                unicaFaction?.leader);
            MaidnoidEnemyCommandUtility.EnsureEnemyCommandImplant(
                shenlongFaction?.leader);
        }

        private bool MakeFactionsHostile()
        {
            ResolveFactions();
            if (unicaFaction == null || shenlongFaction == null)
            {
                return false;
            }

            if (unicaFaction.HostileTo(shenlongFaction)
                && shenlongFaction.HostileTo(unicaFaction))
            {
                return true;
            }

            FactionRelation left = unicaFaction.RelationWith(
                shenlongFaction);
            FactionRelation right = shenlongFaction.RelationWith(
                unicaFaction);
            if (!relationChanged)
            {
                previousRelationKind = left.kind;
                previousUnicaGoodwill = left.baseGoodwill;
                previousShenlongGoodwill = right.baseGoodwill;
            }

            if (unicaFaction.HasGoodwill && shenlongFaction.HasGoodwill)
            {
                int goodwillChange =
                    unicaFaction.GoodwillToMakeHostile(shenlongFaction);
                if (goodwillChange != 0
                    && !unicaFaction.TryAffectGoodwillWith(
                        shenlongFaction,
                        goodwillChange,
                        false,
                        false))
                {
                    return false;
                }
            }
            else
            {
                unicaFaction.SetRelationDirect(
                    shenlongFaction,
                    FactionRelationKind.Hostile,
                    false);
            }

            bool hostile = unicaFaction.HostileTo(shenlongFaction)
                && shenlongFaction.HostileTo(unicaFaction);
            if (hostile)
            {
                relationChanged = true;
            }

            return hostile;
        }

        private void RestoreFactionRelation()
        {
            if (!relationChanged)
            {
                return;
            }

            ResolveFactions();
            if (unicaFaction != null && shenlongFaction != null)
            {
                if (unicaFaction.HasGoodwill
                    && shenlongFaction.HasGoodwill)
                {
                    unicaFaction.RelationWith(shenlongFaction)
                        .baseGoodwill = previousUnicaGoodwill;
                    shenlongFaction.RelationWith(unicaFaction)
                        .baseGoodwill = previousShenlongGoodwill;
                    unicaFaction.Notify_GoodwillSituationsChanged(
                        shenlongFaction,
                        false,
                        null,
                        null);
                }
                else
                {
                    unicaFaction.SetRelationDirect(
                        shenlongFaction,
                        previousRelationKind,
                        false);
                }
            }

            relationChanged = false;
        }

        private void TryReleaseCore(Map map)
        {
            if (core != null && !core.Destroyed)
            {
                stage = MaidnoidChapterSixStage.CoreReleased;
                return;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(
                coreDefName);
            Pawn receiver = FindPlayerPawn(map);
            if (def == null || receiver == null)
            {
                return;
            }

            Thing created = ThingMaker.MakeThing(def);
            if (!GenPlace.TryPlaceThing(
                    created,
                    receiver.Position,
                    map,
                    ThingPlaceMode.Near))
            {
                created.Destroy(DestroyMode.Vanish);
                return;
            }

            core = created;
            stage = MaidnoidChapterSixStage.CoreReleased;
            Find.LetterStack?.ReceiveLetter(
                coreLetterLabelKey.Translate(),
                coreLetterTextKey.Translate(),
                LetterDefOf.PositiveEvent,
                core);
        }

        internal bool NotifyOriginalGestationCompleted(
            Building_MechGestator gestator,
            Pawn shepherdi)
        {
            if (State != QuestPartState.Enabled
                || stage != MaidnoidChapterSixStage.CoreReleased
                || gestator?.Map?.IsPlayerHome != true
                || shepherdi?.kindDef?.defName != shepherdiKindDefName)
            {
                return false;
            }

            gestatedShepherdi = shepherdi;
            homeMap = gestator.Map;
            core = null;
            return true;
        }

        private bool TryFinalizeGestatedShepherdi()
        {
            if (stage != MaidnoidChapterSixStage.CoreReleased
                || gestatedShepherdi == null
                || gestatedShepherdi.Destroyed
                || !gestatedShepherdi.Spawned
                || gestatedShepherdi.Faction != Faction.OfPlayer
                || gestatedShepherdi.GetOverseer() == null)
            {
                return false;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            progress?.TryCompleteMilestone(
                MaidnoidMilestone.ShepherdiOriginalRestored);
            progress?.TryCompleteMilestone(
                MaidnoidMilestone.ShepherdiRecovered);
            progress?.TryCompleteMilestone(
                MaidnoidMilestone.DaggerRavenUnlocked);
            progress?.TryRegisterOriginal(gestatedShepherdi);

            stage = MaidnoidChapterSixStage.Restored;
            Complete();
            return true;
        }

        internal bool TryRestore(
            Thing targetChassis,
            Thing suppliedCore,
            Pawn worker,
            out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (!IsRestorationTarget(targetChassis)
                || suppliedCore != core
                || suppliedCore?.Destroyed != false
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || targetChassis.Map?.IsPlayerHome != true)
            {
                rejection = "MaidnoidAdventures_Chapter6_Restore_Invalid"
                    .Translate();
                return false;
            }

            if (!CanRestoreWith(worker, out rejection))
            {
                return false;
            }

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(
                shepherdiKindDefName);
            if (kind?.RaceProps?.IsMechanoid != true)
            {
                rejection = "MaidnoidAdventures_Chapter6_Restore_NoKind"
                    .Translate();
                return false;
            }

            Map map = targetChassis.Map;
            IntVec3 spawnCell = CellFinder.FindNoWipeSpawnLocNear(
                targetChassis.Position,
                map,
                kind.race,
                Rot4.South,
                6);
            if (!spawnCell.IsValid)
            {
                rejection = "MaidnoidAdventures_Chapter6_Restore_NoSpace"
                    .Translate();
                return false;
            }

            Pawn shepherdi = null;
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            try
            {
                shepherdi = PawnGenerator.GeneratePawn(
                    new PawnGenerationRequest(
                        kind,
                        Faction.OfPlayer,
                        PawnGenerationContext.NonPlayer,
                        forceGenerateNewPawn: true,
                        canGeneratePawnRelations: false,
                        colonistRelationChanceFactor: 0f));
                if (shepherdi == null)
                {
                    rejection =
                        "MaidnoidAdventures_Chapter6_Restore_Failed"
                            .Translate();
                    return false;
                }

                if (shepherdi.ageTracker != null)
                {
                    shepherdi.ageTracker.AgeBiologicalTicks = 0L;
                    shepherdi.ageTracker.AgeChronologicalTicks = 0L;
                }

                progress?.TryCompleteMilestone(
                    MaidnoidMilestone.ShepherdiOriginalRestored);
                progress?.TryCompleteMilestone(
                    MaidnoidMilestone.ShepherdiRecovered);
                progress?.TryCompleteMilestone(
                    MaidnoidMilestone.DaggerRavenUnlocked);

                GenSpawn.Spawn(
                    shepherdi,
                    spawnCell,
                    map,
                    Rot4.South,
                    WipeMode.Vanish);
                worker.relations.AddDirectRelation(
                    PawnRelationDefOf.Overseer,
                    shepherdi);
                worker.mechanitor.AssignPawnControlGroup(shepherdi);
                progress?.TryRegisterOriginal(shepherdi);
            }
            catch (Exception exception)
            {
                if (shepherdi != null && !shepherdi.Destroyed)
                {
                    shepherdi.Destroy(DestroyMode.Vanish);
                }

                progress?.RollbackShepherdiRestoration();
                Log.Error(
                    "[Maidnoid Adventures] Shepherdi restoration failed: "
                    + exception);
                rejection = "MaidnoidAdventures_Chapter6_Restore_Failed"
                    .Translate();
                return false;
            }

            suppliedCore.holdingOwner?.Remove(suppliedCore);
            suppliedCore.Destroy(DestroyMode.Vanish);
            targetChassis.Destroy(DestroyMode.Vanish);
            core = null;
            chassis = null;
            stage = MaidnoidChapterSixStage.Restored;
            Complete();
            return true;
        }

        internal bool CanRestoreWith(
            Pawn worker,
            out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || worker.mechanitor == null)
            {
                rejection =
                    "MaidnoidAdventures_Chapter6_Restore_NeedMechanitor"
                        .Translate();
                return false;
            }

            AcceptanceReport control = worker.mechanitor.CanControlMechs;
            if (!control.Accepted)
            {
                rejection = control.Reason;
                return false;
            }

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(
                shepherdiKindDefName);
            float bandwidth = kind?.race?.GetStatValueAbstract(
                StatDefOf.BandwidthCost) ?? float.MaxValue;
            int available = worker.mechanitor.TotalBandwidth
                - worker.mechanitor.UsedBandwidth;
            if (available < Mathf.CeilToInt(bandwidth))
            {
                rejection =
                    "MaidnoidAdventures_Chapter6_Restore_Bandwidth"
                        .Translate(Mathf.CeilToInt(bandwidth));
                return false;
            }

            return true;
        }

        private static bool PlayerPresent(Map map)
        {
            return FindPlayerPawn(map) != null;
        }

        private static Pawn FindPlayerPawn(Map map)
        {
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null)
            {
                return null;
            }

            Building_GravEngine gravEngine = ModsConfig.OdysseyActive
                ? GravshipUtility.GetPlayerGravEngine_NewTemp(map)
                : null;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && !pawn.Dead
                    && pawn.RaceProps?.Humanlike == true
                    && (gravEngine == null
                        || !gravEngine.ValidSubstructureAt(pawn.Position)))
                {
                    return pawn;
                }
            }

            return null;
        }

        private bool HasActiveOpposition(Map map)
        {
            ResolveFactions();
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn == null
                    || pawn.Dead
                    || pawn.Downed
                    || (pawn.Faction != unicaFaction
                        && pawn.Faction != shenlongFaction))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        public override void Cleanup()
        {
            if (stage != MaidnoidChapterSixStage.Restored)
            {
                RestoreFactionRelation();
                DestroyQuestThing(core);
                DestroyQuestThing(chassis);
            }

            base.Cleanup();
        }

        private static void DestroyQuestThing(Thing thing)
        {
            if (thing?.Destroyed != false)
            {
                return;
            }

            thing.holdingOwner?.Remove(thing);
            thing.Destroy(DestroyMode.Vanish);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref targetSite, "targetSite");
            Scribe_Values.Look(ref chassisDefName, "chassisDefName");
            Scribe_Values.Look(ref coreDefName, "coreDefName");
            Scribe_Values.Look(
                ref shepherdiKindDefName,
                "shepherdiKindDefName");
            Scribe_Values.Look(
                ref awaitingBattleDescriptionKey,
                "awaitingBattleDescriptionKey");
            Scribe_Values.Look(
                ref engagementDescriptionKey,
                "engagementDescriptionKey");
            Scribe_Values.Look(
                ref battleDescriptionKey,
                "battleDescriptionKey");
            Scribe_Values.Look(
                ref coreReleasedDescriptionKey,
                "coreReleasedDescriptionKey");
            Scribe_Values.Look(
                ref restoredDescriptionKey,
                "restoredDescriptionKey");
            Scribe_Values.Look(
                ref betrayalLetterLabelKey,
                "betrayalLetterLabelKey");
            Scribe_Values.Look(
                ref betrayalLetterTextKey,
                "betrayalLetterTextKey");
            Scribe_Values.Look(
                ref coreLetterLabelKey,
                "coreLetterLabelKey");
            Scribe_Values.Look(
                ref coreLetterTextKey,
                "coreLetterTextKey");
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidChapterSixStage.WaitingForArrival);
            Scribe_References.Look(ref homeMap, "homeMap");
            Scribe_References.Look(ref chassis, "chassis");
            Scribe_References.Look(ref core, "core");
            Scribe_References.Look(
                ref gestatedShepherdi,
                "gestatedShepherdi");
            Scribe_References.Look(
                ref shenlongRepresentative,
                "shenlongRepresentative");
            Scribe_Values.Look(
                ref initialUnicaCombatants,
                "initialUnicaCombatants",
                -1);
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Values.Look(
                ref battleCanClearTick,
                "battleCanClearTick",
                -1);
            Scribe_References.Look(ref unicaFaction, "unicaFaction");
            Scribe_References.Look(
                ref shenlongFaction,
                "shenlongFaction");
            Scribe_Values.Look(
                ref relationChanged,
                "relationChanged",
                false);
            Scribe_Values.Look(
                ref previousRelationKind,
                "previousRelationKind",
                FactionRelationKind.Neutral);
            Scribe_Values.Look(
                ref previousUnicaGoodwill,
                "previousUnicaGoodwill",
                0);
            Scribe_Values.Look(
                ref previousShenlongGoodwill,
                "previousShenlongGoodwill",
                0);
            Scribe_Values.Look(
                ref requiresPlayerChassisAssembly,
                "requiresPlayerChassisAssembly",
                false);
            Scribe_Values.Look(
                ref restorationFlowVersion,
                "restorationFlowVersion",
                0);
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            nextActionTick = (Find.TickManager?.TicksGame ?? 0) + 60;
        }
    }

    public sealed class QuestNode_MaidnoidChapterSixFinale : QuestNode
    {
        public SlateRef<WorldObject> site;
        public SlateRef<string> outSignalComplete;
        public string chassisDefName;
        public string coreDefName;
        public string shepherdiKindDefName;
        public string awaitingBattleDescriptionKey;
        public string engagementDescriptionKey;
        public string battleDescriptionKey;
        public string coreReleasedDescriptionKey;
        public string restoredDescriptionKey;
        public string betrayalLetterLabelKey;
        public string betrayalLetterTextKey;
        public string coreLetterLabelKey;
        public string coreLetterTextKey;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && site.GetValue(slate) != null
                && !outSignalComplete.GetValue(slate).NullOrEmpty()
                && DefDatabase<ThingDef>.GetNamedSilentFail(
                    coreDefName) != null
                && DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    shepherdiKindDefName) != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_MaidnoidChapterSixFinale
            {
                targetSite = site.GetValue(slate),
                inSignalEnable = QuestGen.quest.InitiateSignal,
                chassisDefName = chassisDefName,
                coreDefName = coreDefName,
                shepherdiKindDefName = shepherdiKindDefName,
                awaitingBattleDescriptionKey =
                    awaitingBattleDescriptionKey,
                engagementDescriptionKey = engagementDescriptionKey,
                battleDescriptionKey = battleDescriptionKey,
                coreReleasedDescriptionKey =
                    coreReleasedDescriptionKey,
                restoredDescriptionKey = restoredDescriptionKey,
                betrayalLetterLabelKey = betrayalLetterLabelKey,
                betrayalLetterTextKey = betrayalLetterTextKey,
                coreLetterLabelKey = coreLetterLabelKey,
                coreLetterTextKey = coreLetterTextKey,
                requiresPlayerChassisAssembly = true,
                restorationFlowVersion = 2
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }

    internal static class MaidnoidChapterSixUtility
    {
        internal const string ChassisDefName =
            "MaidnoidAdventures_DormantShepherdiChassis";
        private const string RestorationJobDefName =
            "MaidnoidAdventures_RestoreShepherdi";

        private static JobDef restorationJobDef;

        internal const string OriginalGestationRecipeDefName =
            "MaidnoidAdventures_GestateOriginalShepherdi";

        // dontShowIfAnyIngredientMissing only hides the recipe in the vanilla bill menu.
        // Bill UI mods that list AllRecipes (Nice Bill Tab) still honour AvailableOnNow,
        // so the production gate asks this instead of relying on the missing core.
        internal static bool OriginalGestationOpen()
        {
            foreach (QuestPart_MaidnoidChapterSixFinale finale
                in ActiveFinales())
            {
                if (finale.AwaitsOriginalGestation)
                {
                    return true;
                }
            }

            return false;
        }

        internal static QuestPart_MaidnoidChapterSixFinale ActiveFinaleFor(
            Thing chassis)
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return null;
            }

            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                Quest quest = quests[questIndex];
                if (quest?.State != QuestState.Ongoing)
                {
                    continue;
                }

                IReadOnlyList<QuestPart> parts =
                    quest.PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidChapterSixFinale finale
                        && finale.IsRestorationTarget(chassis))
                    {
                        return finale;
                    }
                }
            }

            return null;
        }

        internal static QuestPart_MaidnoidChapterSixFinale ActiveFinaleForCore(
            Thing core)
        {
            foreach (QuestPart_MaidnoidChapterSixFinale finale
                in ActiveFinales())
            {
                if (finale.CoreOnMap(core?.Map) == core)
                {
                    return finale;
                }
            }

            return null;
        }

        internal static bool CanPlaceChassisOn(Map map)
        {
            foreach (QuestPart_MaidnoidChapterSixFinale finale
                in ActiveFinales())
            {
                if (finale.CanAssembleChassisOn(map))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<QuestPart_MaidnoidChapterSixFinale>
            ActiveFinales()
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                yield break;
            }

            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                Quest quest = quests[questIndex];
                if (quest?.State != QuestState.Ongoing)
                {
                    continue;
                }

                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                        is QuestPart_MaidnoidChapterSixFinale finale)
                    {
                        yield return finale;
                    }
                }
            }
        }

        internal static void NotifyOriginalGestationCompleted(
            Building_MechGestator gestator,
            Pawn shepherdi)
        {
            foreach (QuestPart_MaidnoidChapterSixFinale finale
                in ActiveFinales())
            {
                if (finale.NotifyOriginalGestationCompleted(
                        gestator,
                        shepherdi))
                {
                    return;
                }
            }
        }

        internal static JobDef RestorationJobDef =>
            restorationJobDef ??= DefDatabase<JobDef>.GetNamedSilentFail(
                RestorationJobDefName);
    }

    public sealed class FloatMenuOptionProvider_RestoreShepherdi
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
            if (clickedThing?.def?.defName
                    != MaidnoidChapterSixUtility.ChassisDefName)
            {
                yield break;
            }

            Pawn worker = context.FirstSelectedPawn;
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            string label = "MaidnoidAdventures_Chapter6_Restore_Option"
                .Translate();
            QuestPart_MaidnoidChapterSixFinale finale =
                MaidnoidChapterSixUtility.ActiveFinaleFor(clickedThing);
            Thing core = finale?.CoreOnMap(clickedThing.Map);
            if (finale == null || core == null)
            {
                yield return new FloatMenuOption(
                    label + " ("
                    + "MaidnoidAdventures_Chapter6_Restore_NeedCore"
                        .Translate()
                    + ")",
                    null);
                yield break;
            }

            if (!finale.CanRestoreWith(worker, out TaggedString rejection))
            {
                yield return new FloatMenuOption(
                    label + " (" + rejection + ")",
                    null);
                yield break;
            }

            if (!worker.CanReserveAndReach(
                    core,
                    PathEndMode.ClosestTouch,
                    Danger.Deadly)
                || !worker.CanReserveAndReach(
                    clickedThing,
                    PathEndMode.Touch,
                    Danger.Deadly))
            {
                yield return new FloatMenuOption(
                    label + " (" + "CannotReach".Translate() + ")",
                    null);
                yield break;
            }

            JobDef jobDef = MaidnoidChapterSixUtility.RestorationJobDef;
            if (jobDef == null)
            {
                yield return new FloatMenuOption(label, null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    Job job = JobMaker.MakeJob(
                        jobDef,
                        clickedThing,
                        core);
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedThing);
        }
    }

    public sealed class JobDriver_RestoreShepherdi : JobDriver
    {
        private const int InstallationTicks = 600;

        private Thing Chassis => job.GetTarget(TargetIndex.A).Thing;
        private Thing Core => job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                    Chassis,
                    job,
                    1,
                    -1,
                    null,
                    errorOnFailed)
                && pawn.Reserve(
                    Core,
                    job,
                    1,
                    -1,
                    null,
                    errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
            this.FailOnDestroyedNullOrForbidden(TargetIndex.B);

            yield return Toils_Goto.GotoThing(
                TargetIndex.B,
                PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil install = Toils_General.Wait(
                InstallationTicks,
                TargetIndex.A);
            install.WithProgressBarToilDelay(TargetIndex.A);
            install.handlingFacing = true;
            yield return install;

            Toil finish = ToilMaker.MakeToil("RestoreOriginalShepherdi");
            finish.initAction = delegate
            {
                QuestPart_MaidnoidChapterSixFinale finale =
                    MaidnoidChapterSixUtility.ActiveFinaleFor(Chassis);
                if (finale != null
                    && finale.TryRestore(
                        Chassis,
                        Core,
                        pawn,
                        out TaggedString rejection))
                {
                    return;
                }

                if (!rejection.NullOrEmpty())
                {
                    Messages.Message(
                        rejection,
                        MessageTypeDefOf.RejectInput,
                        false);
                }
                EndJobWith(JobCondition.Incompletable);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    internal static class MaidnoidCampaignEndingUtility
    {
        internal static void DefeatLegacyFactions()
        {
            string[] defNames =
            {
                "MaidnoidAdventures_UnicaReclamation",
                "MaidnoidAdventures_NeoShenlong"
            };
            for (int index = 0; index < defNames.Length; index++)
            {
                Faction faction = MaidnoidChapterOneUtility
                    .FindLivingFaction(defNames[index]);
                if (faction != null)
                {
                    faction.defeated = true;
                }
            }
        }
    }
}
