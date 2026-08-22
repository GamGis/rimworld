using System;
using System.Collections.Generic;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MaidnoidAdventures
{
    public sealed class Hediff_BioAuthCommandImplant : Hediff_Implant
    {
        public override void PostAdd(DamageInfo? dinfo)
        {
            if (Part == null)
            {
                Part = pawn?.health?.hediffSet?.GetBrain();
            }

            base.PostAdd(dinfo);
        }
    }

    internal static class MaidnoidEnemyCommandUtility
    {
        public const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        public const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        public const string CommandImplantDefName =
            "MaidnoidAdventures_BioAuthCommandImplant";

        private static HediffDef commandImplant;

        public static HediffDef CommandImplantDef =>
            commandImplant
            ?? (commandImplant = DefDatabase<HediffDef>
                .GetNamedSilentFail(CommandImplantDefName));

        public static bool IsEnemyFaction(Faction faction)
        {
            string defName = faction?.def?.defName;
            return defName == UnicaFactionDefName
                || defName == ShenlongFactionDefName;
        }

        public static bool IsCommandPawn(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null
                || !IsEnemyFaction(pawn.Faction)
                || pawn.RaceProps?.Humanlike != true)
            {
                return false;
            }

            return (CommandImplantDef != null
                    && pawn.health.hediffSet.HasHediff(CommandImplantDef))
                || pawn.health.hediffSet.HasHediff(
                    HediffDefOf.MechlinkImplant);
        }

        public static bool IsCommandedMech(Pawn pawn)
        {
            return pawn?.RaceProps?.IsMechanoid == true
                && IsEnemyFaction(pawn.Faction);
        }

        public static bool CanCommand(Pawn pawn, Map map)
        {
            return IsCommandPawn(pawn)
                && pawn.Spawned
                && pawn.Map == map
                && !pawn.Dead
                && !pawn.Downed
                && !pawn.IsPrisonerOfColony;
        }

        public static void NotifyPawnSpawned(Pawn pawn)
        {
            RemoveRedundantCommandImplant(pawn);
            EnsureRequiredCommandImplant(pawn);
            if (pawn?.Map == null
                || (!IsCommandPawn(pawn) && !IsCommandedMech(pawn)))
            {
                return;
            }

            pawn.Map.GetComponent<MapComponent_MaidnoidEnemyCommandNetwork>()
                ?.RequestReconcile();
        }

        public static void RemoveRedundantCommandImplant(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            HediffDef implant = CommandImplantDef;
            if (hediffSet == null
                || implant == null
                || !hediffSet.HasHediff(HediffDefOf.MechlinkImplant))
            {
                return;
            }

            Hediff redundant = hediffSet.GetFirstHediffOfDef(implant);
            if (redundant != null)
            {
                // 진짜 메크링크는 폐쇄형 지휘 키를 완전히 대체한다. 이 정리는
                // 잘못 생성된 구세이브 개체에 보상 아이템을 추가로 만들지 않는다.
                pawn.health.RemoveHediff(redundant);
            }
        }

        private static void EnsureRequiredCommandImplant(Pawn pawn)
        {
            HediffDef implant = CommandImplantDef;
            List<StartingHediff> startingHediffs =
                pawn?.kindDef?.startingHediffs;
            if (implant == null
                || pawn?.health?.hediffSet == null
                || startingHediffs.NullOrEmpty()
                || pawn.health.hediffSet.HasHediff(implant))
            {
                return;
            }

            bool requiresImplant = false;
            for (int index = 0; index < startingHediffs.Count; index++)
            {
                if (startingHediffs[index]?.def == implant)
                {
                    requiresImplant = true;
                    break;
                }
            }

            BodyPartRecord brain = pawn.health.hediffSet.GetBrain();
            if (requiresImplant && brain != null)
            {
                pawn.health.AddHediff(implant, brain);
            }
        }
    }

    internal static class MaidnoidEnemyCommandPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            var spawnSetup = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.SpawnSetup),
                new[] { typeof(Map), typeof(bool) });
            if (spawnSetup == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Pawn.SpawnSetup was not found; "
                    + "enemy command networks will rely on load reconciliation.");
                return;
            }

            harmony.Patch(
                spawnSetup,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidEnemyCommandPatches),
                    nameof(SpawnSetupPostfix)));

            var exposeData = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.ExposeData));
            if (exposeData == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Pawn.ExposeData was not found; "
                    + "legacy dual command implants will be normalized "
                    + "when their pawn next spawns.");
                return;
            }

            harmony.Patch(
                exposeData,
                postfix: new HarmonyMethod(
                    typeof(MaidnoidEnemyCommandPatches),
                    nameof(ExposeDataPostfix)));
        }

        private static void SpawnSetupPostfix(Pawn __instance)
        {
            MaidnoidSortieForemanIdentity.RepairLegacyName(__instance);
            MaidnoidEnemyCommandUtility.NotifyPawnSpawned(__instance);
        }

        private static void ExposeDataPostfix(Pawn __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                MaidnoidEnemyCommandUtility
                    .RemoveRedundantCommandImplant(__instance);
            }
        }
    }

    public sealed class MaidnoidEnemyCommandLink : IExposable
    {
        private Pawn commander;
        private List<Pawn> mechs = new List<Pawn>();
        private int signalLostTick = -1;
        private int retreatOrderTick = -1;
        private bool retreatOrdered;

        public MaidnoidEnemyCommandLink()
        {
        }

        public MaidnoidEnemyCommandLink(Pawn commander)
        {
            this.commander = commander;
        }

        public Pawn Commander => commander;
        public IReadOnlyList<Pawn> Mechs => mechs;
        public bool IsDisrupted => signalLostTick >= 0;

        public bool IsFinished(Map map)
        {
            if (!retreatOrdered)
            {
                return false;
            }

            for (int index = 0; index < mechs.Count; index++)
            {
                Pawn mech = mechs[index];
                if (mech != null
                    && !mech.Destroyed
                    && !mech.Dead
                    && mech.Spawned
                    && mech.Map == map)
                {
                    return false;
                }
            }

            return true;
        }

        public void AddMech(Pawn mech)
        {
            if (mech != null && !mechs.Contains(mech))
            {
                mechs.Add(mech);
            }
        }

        public void Tick(Map map, int now)
        {
            RemoveInvalidMechs(map);
            if (mechs.Count == 0)
            {
                return;
            }

            if (!IsDisrupted && CommandHasBeenLost(map))
            {
                LoseSignal(map, now);
            }

            if (IsDisrupted
                && !retreatOrdered
                && now >= retreatOrderTick)
            {
                OrderRetreat(map);
            }
        }

        private bool CommandHasBeenLost(Map map)
        {
            bool commanderLost = commander == null
                || commander.Destroyed
                || commander.Dead
                || commander.Downed
                || commander.IsPrisonerOfColony
                || commander.Faction == Faction.OfPlayer
                || !commander.Spawned
                || commander.Map != map;
            return commanderLost
                && !MaidnoidEnemyCommandRelayUtility
                    .HasActiveRelay(map, commander?.Faction);
        }

        private void LoseSignal(Map map, int now)
        {
            int disruptionTicks = Rand.RangeInclusive(1, 2) * 60;
            signalLostTick = now;
            retreatOrderTick = now + disruptionTicks;

            int affected = 0;
            LookTargets targets = new LookTargets();
            for (int index = 0; index < mechs.Count; index++)
            {
                Pawn mech = mechs[index];
                if (!IsLiveMechOnMap(mech, map))
                {
                    continue;
                }

                affected++;
                targets.targets.Add(new GlobalTargetInfo(mech));
                mech.stances?.stunner?.StunFor(
                    disruptionTicks,
                    null,
                    addBattleLog: false,
                    showMote: true);
            }

            if (affected > 0 && map.mapPawns.FreeColonistsSpawnedCount > 0)
            {
                string commanderName = commander?.LabelShortCap
                    ?? "MaidnoidAdventures_EnemyCommand_Unknown"
                        .Translate();
                Messages.Message(
                    "MaidnoidAdventures_EnemyCommand_SignalLost"
                        .Translate(commanderName, affected),
                    targets,
                    MessageTypeDefOf.NeutralEvent,
                    historical: true);
            }
        }

        private void OrderRetreat(Map map)
        {
            retreatOrdered = true;
            var retreating = new List<Pawn>();
            Faction faction = null;
            for (int index = 0; index < mechs.Count; index++)
            {
                Pawn mech = mechs[index];
                if (!IsLiveMechOnMap(mech, map))
                {
                    continue;
                }

                faction ??= mech.Faction;
                Lord oldLord = mech.GetLord();
                oldLord?.RemovePawn(mech);
                retreating.Add(mech);
            }

            if (retreating.Count == 0 || faction == null)
            {
                return;
            }

            LordMaker.MakeNewLord(
                faction,
                new LordJob_MaidnoidCommandRetreat(),
                map,
                retreating);

            if (map.mapPawns.FreeColonistsSpawnedCount > 0)
            {
                Messages.Message(
                    "MaidnoidAdventures_EnemyCommand_Retreat"
                        .Translate(retreating.Count),
                    new LookTargets(retreating),
                    MessageTypeDefOf.PositiveEvent,
                    historical: true);
            }
        }

        private void RemoveInvalidMechs(Map map)
        {
            for (int index = mechs.Count - 1; index >= 0; index--)
            {
                Pawn mech = mechs[index];
                if (mech == null
                    || mech.Destroyed
                    || mech.Dead
                    || mech.Faction == Faction.OfPlayer
                    || (mech.Spawned && mech.Map != map))
                {
                    mechs.RemoveAt(index);
                }
            }
        }

        private static bool IsLiveMechOnMap(Pawn mech, Map map)
        {
            return mech != null
                && !mech.Destroyed
                && !mech.Dead
                && !mech.Downed
                && mech.Spawned
                && mech.Map == map
                && MaidnoidEnemyCommandUtility.IsCommandedMech(mech);
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref commander, "commander");
            Scribe_Collections.Look(
                ref mechs,
                "mechs",
                LookMode.Reference);
            Scribe_Values.Look(ref signalLostTick, "signalLostTick", -1);
            Scribe_Values.Look(ref retreatOrderTick, "retreatOrderTick", -1);
            Scribe_Values.Look(ref retreatOrdered, "retreatOrdered", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                mechs ??= new List<Pawn>();
            }
        }
    }

    internal static class MaidnoidEnemyCommandRelayUtility
    {
        private const string RelayDefName =
            "MaidnoidAdventures_CommandRelay";

        public static bool HasActiveRelay(Map map, Faction faction)
        {
            if (map == null)
            {
                return false;
            }

            ThingDef relayDef = DefDatabase<ThingDef>
                .GetNamedSilentFail(RelayDefName);
            if (relayDef == null)
            {
                return false;
            }

            List<Thing> relays = map.listerThings.ThingsOfDef(relayDef);
            for (int index = 0; index < relays.Count; index++)
            {
                Thing relay = relays[index];
                if (relay == null
                    || relay.Destroyed
                    || (faction != null && relay.Faction != faction))
                {
                    continue;
                }

                CompHackable hackable = relay.TryGetComp<CompHackable>();
                if (hackable?.IsHacked != true)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed class LordJob_MaidnoidCommandRetreat : LordJob
    {
        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            var exit = new LordToil_ExitMap(
                LocomotionUrgency.Jog,
                canDig: false,
                interruptCurrentJob: true)
            {
                useAvoidGrid = true
            };
            graph.AddToil(exit);
            return graph;
        }
    }

    public sealed class MapComponent_MaidnoidEnemyCommandNetwork
        : MapComponent
    {
        private const int NetworkCheckInterval = 60;

        private List<MaidnoidEnemyCommandLink> links =
            new List<MaidnoidEnemyCommandLink>();
        private int reconcileAtTick = -1;

        public MapComponent_MaidnoidEnemyCommandNetwork(Map map)
            : base(map)
        {
        }

        public void RequestReconcile(int delayTicks = 1)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            int requested = now + Mathf.Max(1, delayTicks);
            if (reconcileAtTick < 0 || requested < reconcileAtTick)
            {
                reconcileAtTick = requested;
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            int now = Find.TickManager?.TicksGame ?? 0;

            if (reconcileAtTick >= 0 && now >= reconcileAtTick)
            {
                reconcileAtTick = -1;
                Reconcile();
            }

            if (links.Count == 0 || now % NetworkCheckInterval != 0)
            {
                return;
            }

            for (int index = links.Count - 1; index >= 0; index--)
            {
                MaidnoidEnemyCommandLink link = links[index];
                if (link == null)
                {
                    links.RemoveAt(index);
                    continue;
                }

                link.Tick(map, now);
                if (link.IsFinished(map))
                {
                    links.RemoveAt(index);
                }
            }
        }

        private void Reconcile()
        {
            var commanders = new List<Pawn>();
            var mechs = new List<Pawn>();
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (MaidnoidEnemyCommandUtility.CanCommand(pawn, map))
                {
                    commanders.Add(pawn);
                }
                else if (MaidnoidEnemyCommandUtility.IsCommandedMech(pawn)
                         && !pawn.Dead
                         && !pawn.Downed)
                {
                    mechs.Add(pawn);
                }
            }

            if (commanders.Count == 0 || mechs.Count == 0)
            {
                return;
            }

            var byCommander =
                new Dictionary<Pawn, MaidnoidEnemyCommandLink>();
            var alreadyLinked = new HashSet<Pawn>();
            for (int index = 0; index < links.Count; index++)
            {
                MaidnoidEnemyCommandLink link = links[index];
                if (link?.Commander != null && !link.IsDisrupted)
                {
                    byCommander[link.Commander] = link;
                }

                if (link?.Mechs == null)
                {
                    continue;
                }

                for (int mechIndex = 0;
                    mechIndex < link.Mechs.Count;
                    mechIndex++)
                {
                    Pawn linked = link.Mechs[mechIndex];
                    if (linked != null)
                    {
                        alreadyLinked.Add(linked);
                    }
                }
            }

            for (int index = 0; index < mechs.Count; index++)
            {
                Pawn mech = mechs[index];
                if (alreadyLinked.Contains(mech))
                {
                    continue;
                }

                Pawn commander = PickCommander(
                    mech,
                    commanders,
                    byCommander);
                if (commander == null)
                {
                    continue;
                }

                if (!byCommander.TryGetValue(
                        commander,
                        out MaidnoidEnemyCommandLink link))
                {
                    link = new MaidnoidEnemyCommandLink(commander);
                    byCommander.Add(commander, link);
                    links.Add(link);
                }

                link.AddMech(mech);
                alreadyLinked.Add(mech);
            }
        }

        private static Pawn PickCommander(
            Pawn mech,
            List<Pawn> commanders,
            Dictionary<Pawn, MaidnoidEnemyCommandLink> linksByCommander)
        {
            Pawn best = null;
            float bestScore = float.MaxValue;
            Lord mechLord = mech.GetLord();
            for (int index = 0; index < commanders.Count; index++)
            {
                Pawn commander = commanders[index];
                if (commander.Faction != mech.Faction)
                {
                    continue;
                }

                linksByCommander.TryGetValue(
                    commander,
                    out MaidnoidEnemyCommandLink existing);
                int assigned = existing?.Mechs?.Count ?? 0;
                float score = assigned * 1000f
                    + commander.Position.DistanceToSquared(mech.Position);
                if (mechLord != null && commander.GetLord() == mechLord)
                {
                    score -= 100000f;
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    best = commander;
                }
            }

            return best;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref links, "links", LookMode.Deep);
            Scribe_Values.Look(ref reconcileAtTick, "reconcileAtTick", -1);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                links ??= new List<MaidnoidEnemyCommandLink>();
                RequestReconcile(1);
            }
        }
    }

    public sealed class MaidnoidEnemyMechanitorMissionWorldComponent
        : WorldComponent
    {
        private const string QuestDefName =
            "MaidnoidAdventures_EnemyMechanitorStronghold";
        private const int OfferMinimumTicks = 1500000;
        private const int OfferMaximumTicks = 2700000;
        private const int RetryMinimumTicks = 900000;
        private const int RetryMaximumTicks = 1500000;

        private int nextOfferTick = -1;
        private int activeQuestId = -1;
        private bool completed;

        public MaidnoidEnemyMechanitorMissionWorldComponent(World world)
            : base(world)
        {
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now % 250 != 0 || completed)
            {
                return;
            }

            if (activeQuestId >= 0)
            {
                CheckActiveQuest(now);
                return;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true
                || !campaign.HasMilestone(
                    MaidnoidMilestone.AzurChapterTwoCompleted))
            {
                return;
            }

            if (nextOfferTick < 0)
            {
                nextOfferTick = now + Rand.RangeInclusive(
                    OfferMinimumTicks,
                    OfferMaximumTicks);
                return;
            }

            if (now >= nextOfferTick && !TryLaunchMission())
            {
                nextOfferTick = now + 60000;
            }
        }

        internal bool TryLaunchMission(bool ignoreDelay = false)
        {
            if (activeQuestId >= 0 || completed)
            {
                return false;
            }

            QuestScriptDef script = DefDatabase<QuestScriptDef>
                .GetNamedSilentFail(QuestDefName);
            Map homeMap = Find.AnyPlayerHomeMap;
            if (script == null || homeMap == null)
            {
                return false;
            }

            if (!TryPickSite(
                    out Faction faction,
                    out SitePartDef sitePart))
            {
                return false;
            }

            float points = MaidnoidCampaignThreatUtility
                .ApplyChapterBudget(
                    StorytellerUtility.DefaultThreatPointsNow(Find.World),
                    1.25f,
                    500f,
                    1800f);
            var slate = new Slate();
            slate.Set("points", points);
            slate.Set("map", homeMap);
            slate.Set("siteFaction", faction);
            slate.Set(
                "sitePartDefs",
                new List<SitePartDef> { sitePart });

            bool canRun;
            try
            {
                canRun = script.CanRun(slate, homeMap);
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Enemy mechanitor mission "
                    + "CanRun failed: "
                    + exception.Message);
                return false;
            }

            if (!canRun)
            {
                return false;
            }

            try
            {
                Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(
                    script,
                    slate);
                if (quest == null
                    || quest.State == QuestState.EndedInvalid)
                {
                    return false;
                }

                activeQuestId = quest.id;
                nextOfferTick = -1;
                QuestUtility.SendLetterQuestAvailable(quest);
                return true;
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[MaidnoidAdventures] Enemy mechanitor mission "
                    + "generation failed: "
                    + exception);
                return false;
            }
        }

        private static bool TryPickSite(
            out Faction faction,
            out SitePartDef sitePart)
        {
            var candidates = new List<(Faction, SitePartDef)>();
            AddCandidate(
                candidates,
                MaidnoidEnemyCommandUtility.UnicaFactionDefName,
                "MaidnoidAdventures_UnicaMechanitorStronghold");
            AddCandidate(
                candidates,
                MaidnoidEnemyCommandUtility.ShenlongFactionDefName,
                "MaidnoidAdventures_ShenlongMechanitorStronghold");

            if (candidates.Count == 0)
            {
                faction = null;
                sitePart = null;
                return false;
            }

            (faction, sitePart) =
                candidates[Rand.Range(0, candidates.Count)];
            return true;
        }

        private static void AddCandidate(
            List<(Faction, SitePartDef)> candidates,
            string factionDefName,
            string sitePartDefName)
        {
            FactionDef factionDef = DefDatabase<FactionDef>
                .GetNamedSilentFail(factionDefName);
            Faction faction = factionDef == null
                ? null
                : Find.FactionManager?.FirstFactionOfDef(factionDef);
            SitePartDef sitePart = DefDatabase<SitePartDef>
                .GetNamedSilentFail(sitePartDefName);
            if (faction != null && !faction.defeated && sitePart != null)
            {
                candidates.Add((faction, sitePart));
            }
        }

        private void CheckActiveQuest(int now)
        {
            Quest quest = FindQuest(activeQuestId);
            if (quest == null)
            {
                activeQuestId = -1;
                nextOfferTick = now + Rand.RangeInclusive(
                    RetryMinimumTicks,
                    RetryMaximumTicks);
                return;
            }

            if (quest.State == QuestState.Ongoing
                || quest.State == QuestState.NotYetAccepted)
            {
                return;
            }

            completed = quest.State == QuestState.EndedSuccess;
            activeQuestId = -1;
            if (!completed)
            {
                nextOfferTick = now + Rand.RangeInclusive(
                    RetryMinimumTicks,
                    RetryMaximumTicks);
            }
        }

        private static Quest FindQuest(int id)
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return null;
            }

            for (int index = 0; index < quests.Count; index++)
            {
                if (quests[index].id == id)
                {
                    return quests[index];
                }
            }

            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextOfferTick, "nextOfferTick", -1);
            Scribe_Values.Look(ref activeQuestId, "activeQuestId", -1);
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public static class MaidnoidEnemyCommandDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "적 지휘 편대 재검색",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ReconcileCommandNetwork()
        {
            Find.CurrentMap
                ?.GetComponent<MapComponent_MaidnoidEnemyCommandNetwork>()
                ?.RequestReconcile();
            Messages.Message(
                "적 지휘 편대 재검색을 예약했습니다.",
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "적 메카나이터 기지 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LaunchMechanitorMission()
        {
            bool launched = Find.World
                ?.GetComponent<
                    MaidnoidEnemyMechanitorMissionWorldComponent>()
                ?.TryLaunchMission(ignoreDelay: true)
                == true;
            Messages.Message(
                launched
                    ? "적 메카나이터 기지 임무를 발행했습니다."
                    : "적 메카나이터 기지 임무를 발행할 수 없습니다.",
                launched
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
