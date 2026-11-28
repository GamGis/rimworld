using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace MaidnoidWorks
{
    // "The Stopped Mansion": Kaira's recovery mission. One Kaira pawn lives in this game component
    // from first issue to joining, so leaving the site and coming back keeps the same Kaira and the
    // same stage. The mansion map is rebuilt from the stage on every visit.
    //   Discovered -> (read the study ledger) RecordRead -> (show it to Kaira, last tea) TeaServed
    //   -> (regulator: start separation, 45 s defense) Separated -> (a mechanitor with 4 free
    //   bandwidth links her) Joined.
    // While she is tied to the regulator, Kaira is held in time: factionless and unharmable. The
    // defense is about keeping enemies off her: separation only advances while none stand near.
    public enum KairaManorStage
    {
        None = 0,
        Discovered = 1,
        RecordRead = 2,
        TeaServed = 3,
        Separating = 4,
        Separated = 5,
        Joined = 6
    }

    [DefOf]
    public static class MW_KairaDefOf
    {
        public static PawnKindDef MW_Kaira;
        public static QuestScriptDef MW_KairaManor;
        public static ThingDef MW_TimeRegulator;
        public static ThingDef MW_ManorLedger;
        public static ThingDef MW_ManorClockStopped;
        public static ThingDef MW_ManorClockRunning;
        public static ThingDef MW_FrozenSteam;
        public static ThingDef MW_SuspendedTea;
        public static ThingDef MW_TeaPuddle;
        public static ThingDef MW_KairaDagger;
        public static HediffDef MW_HeldInTime;
        public static JobDef MW_ReadManorLedger;
        public static JobDef MW_SpeakWithKaira;
        public static JobDef MW_LinkKaira;

        static MW_KairaDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(MW_KairaDefOf)); }
    }

    public sealed class GameComponent_KairaManor : GameComponent
    {
        public const int SeparationTicks = 2700;
        private const int CheckIntervalTicks = 2500;
        private const int RetryTicks = 5 * GenDate.TicksPerDay;
        private const int CannotRunRetryTicks = GenDate.TicksPerDay;
        private const float GuardRadius = 4.9f;
        private const float DemoFreezeRadius = 8f;

        private KairaManorStage stage;
        private Pawn kaira;
        private int questId = -1;
        private int nextIssueTick = -1;
        private bool done;
        private int separationProgress;
        private bool demoFreezeUsed;
        private IntVec3 parlorSpot = IntVec3.Invalid;
        private Map manorMap;

        public static GameComponent_KairaManor Get => Current.Game?.GetComponent<GameComponent_KairaManor>();

        public GameComponent_KairaManor(Game game) { }

        public KairaManorStage Stage => stage;
        public Pawn Kaira => kaira;
        public int SeparationProgress => separationProgress;

        // ------------------------------------------------------------ issuing
        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 60 == 0) TickManor(now);
            if (done || now % CheckIntervalTicks != 0) return;

            if (questId >= 0)
            {
                Quest quest = Find.QuestManager.QuestsListForReading.Find(q => q.id == questId);
                if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted)) return;
                questId = -1;
                nextIssueTick = now + RetryTicks;
                if (stage == KairaManorStage.Separating) stage = KairaManorStage.TeaServed;
            }
            if (now < nextIssueTick || !ColonyReady()) return;
            TryIssue(now);
        }

        private static bool ColonyReady()
        {
            ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("HighMechtech");
            if (research == null || !research.IsFinished) return false;
            bool mechanitor = false, comms = false;
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome) continue;
                if (!comms && map.listerBuildings.ColonistsHaveBuilding(ThingDefOf.CommsConsole)) comms = true;
                if (!mechanitor && map.mapPawns.FreeColonistsSpawned.Any(p => p.mechanitor != null)) mechanitor = true;
            }
            return mechanitor && comms;
        }

        private void TryIssue(int now)
        {
            Map map = Find.AnyPlayerHomeMap;
            QuestScriptDef script = MW_KairaDefOf.MW_KairaManor;
            if (map == null || script == null) return;
            var slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
            if (!script.CanRun(slate, map)) { nextIssueTick = now + CannotRunRetryTicks; return; }
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            if (quest == null) { nextIssueTick = now + CannotRunRetryTicks; return; }
            QuestUtility.SendLetterQuestAvailable(quest);
            questId = quest.id;
        }

        // ------------------------------------------------------------ Kaira lifetime
        public Pawn EnsureKaira()
        {
            if (kaira != null && !kaira.Destroyed) return kaira;
            if (MW_KairaDefOf.MW_Kaira == null) return null;
            kaira = PawnGenerator.GeneratePawn(new PawnGenerationRequest(MW_KairaDefOf.MW_Kaira, null,
                PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
            Find.WorldPawns.PassToWorld(kaira, PawnDiscardDecideMode.KeepForever);
            return kaira;
        }

        private void KeepKairaAlive()
        {
            if (kaira == null || kaira.Destroyed || kaira.Spawned || kaira.Faction == Faction.OfPlayer) return;
            // Leaving the mansion passes her back to the world with "decide" mode; pin her again.
            if (Find.WorldPawns.Contains(kaira) && !Find.WorldPawns.ForcefullyKeptPawns.Contains(kaira))
                Find.WorldPawns.ForcefullyKeptPawns.Add(kaira);
        }

        // Called by the mansion gen step. Spawns Kaira at her parlor spot and resets an interrupted
        // separation.
        public void OnManorGenerated(Map map, IntVec3 spot)
        {
            manorMap = map;
            parlorSpot = spot;
            if (stage == KairaManorStage.None) stage = KairaManorStage.Discovered;
            if (stage == KairaManorStage.Separating) stage = KairaManorStage.TeaServed;
            separationProgress = 0;
            demoFreezeUsed = false;
            Pawn k = EnsureKaira();
            if (k == null || stage >= KairaManorStage.Joined) return;
            if (k.Spawned) k.DeSpawn();
            if (Find.WorldPawns.Contains(k)) Find.WorldPawns.RemovePawn(k);
            if (k.health?.hediffSet != null && !k.health.hediffSet.HasHediff(MW_KairaDefOf.MW_HeldInTime))
                k.health.AddHediff(MW_KairaDefOf.MW_HeldInTime);
            GenSpawn.Spawn(k, spot, map, Rot4.South);
        }

        // ------------------------------------------------------------ per-second upkeep
        private void TickManor(int now)
        {
            KeepKairaAlive();
            // Repair: an older build could not remove the frozen props when time started again.
            if (stage >= KairaManorStage.Separated && manorMap != null && Find.Maps.Contains(manorMap) && HasFrozenProps(manorMap))
                SettleProps(manorMap, false);
            if (kaira == null || !kaira.Spawned || kaira.Faction == Faction.OfPlayer) return;
            Map map = kaira.Map;
            if (map != manorMap) manorMap = map;

            Building regulator = FindRegulator(map);
            IntVec3 spot = stage == KairaManorStage.Separating && regulator != null ? StandSpot(regulator) : parlorSpot;
            Hold(spot);

            if (stage != KairaManorStage.Separating || regulator == null) return;
            bool atRegulator = kaira.Position.AdjacentTo8WayOrInside(regulator);
            List<Pawn> threats = Threats(map, kaira.Position, Mathf.Max(GuardRadius, DemoFreezeRadius));
            bool contested = threats.Any(p => p.Position.InHorDistOf(kaira.Position, GuardRadius));

            if (!demoFreezeUsed && threats.Count > 0)
            {
                demoFreezeUsed = true;
                DemoFreeze(map, threats);
            }
            if (atRegulator && !contested)
            {
                separationProgress += 60;
                if (separationProgress >= SeparationTicks) FinishSeparation(map);
            }
        }

        private void Hold(IntVec3 spot)
        {
            if (!spot.IsValid || kaira.jobs == null || kaira.Downed) return;
            Job cur = kaira.CurJob;
            if (kaira.Position != spot)
            {
                if (cur?.def == JobDefOf.Goto && cur.targetA.Cell == spot) return;
                Job go = JobMaker.MakeJob(JobDefOf.Goto, spot);
                go.locomotionUrgency = LocomotionUrgency.Walk;
                kaira.jobs.StartJob(go, JobCondition.InterruptForced);
                return;
            }
            if (cur?.def == JobDefOf.Wait) return;
            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 600;
            kaira.jobs.StartJob(wait, JobCondition.InterruptForced);
        }

        private static List<Pawn> Threats(Map map, IntVec3 at, float radius)
        {
            var list = new List<Pawn>();
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                if (!p.Dead && !p.Downed && p.HostileTo(Faction.OfPlayer) && p.Position.InHorDistOf(at, radius)) list.Add(p);
            list.SortBy(p => p.Position.DistanceToSquared(at));
            return list;
        }

        // The one time Kaira stops time during the defense, the same zone her ability uses.
        private void DemoFreeze(Map map, List<Pawn> threats)
        {
            var zone = new FinalRoundZone
            {
                map = map,
                center = kaira.Position,
                radius = DemoFreezeRadius,
                endTick = Find.TickManager.TicksGame + 180,
                caster = kaira,
                daggerDef = MW_KairaDefOf.MW_KairaDagger,
                maxDaggers = 3,
            };
            for (int i = 0; i < threats.Count && zone.daggerTargets.Count < 3; i++) zone.daggerTargets.Add(threats[i]);
            GameComponent_FinalRound.Instance?.Begin(zone);
            FleckMaker.Static(kaira.Position, map, FleckDefOf.PsycastAreaEffect, DemoFreezeRadius);
            MoteMaker.ThrowText(kaira.DrawPos, map, "MW_Kaira_DemoFreezeMote".Translate(), new Color(0.78f, 0.86f, 0.72f));
            Messages.Message("MW_Kaira_DemoFreeze".Translate(), kaira, MessageTypeDefOf.NeutralEvent, false);
        }

        // ------------------------------------------------------------ stage actions
        public void OnLedgerRead()
        {
            if (stage != KairaManorStage.Discovered) return;
            stage = KairaManorStage.RecordRead;
            Find.LetterStack.ReceiveLetter("MW_Kaira_LedgerLabel".Translate(), "MW_Kaira_LedgerText".Translate(),
                LetterDefOf.NeutralEvent, kaira);
        }

        public void OpenDialogue()
        {
            if (kaira == null) return;
            DiaNode root;
            if (stage == KairaManorStage.Discovered)
            {
                root = new DiaNode("MW_Kaira_Greet".Translate());
                root.options.Add(new DiaOption("MW_Kaira_Close".Translate()) { resolveTree = true });
            }
            else if (stage == KairaManorStage.RecordRead)
            {
                root = new DiaNode("MW_Kaira_Record".Translate());
                var tea = new DiaNode("MW_Kaira_LastTea".Translate());
                tea.options.Add(new DiaOption("MW_Kaira_LastTeaDone".Translate())
                {
                    resolveTree = true,
                    action = ServeLastTea,
                });
                root.options.Add(new DiaOption("MW_Kaira_AskLastTea".Translate()) { link = tea });
                root.options.Add(new DiaOption("MW_Kaira_NotYet".Translate()) { resolveTree = true });
            }
            else
            {
                root = new DiaNode(stage == KairaManorStage.Separated ? "MW_Kaira_WaitingLink".Translate() : "MW_Kaira_Ready".Translate());
                root.options.Add(new DiaOption("MW_Kaira_Close".Translate()) { resolveTree = true });
            }
            Find.WindowStack.Add(new Dialog_NodeTree(root, true, false, "MW_Kaira_DialogueTitle".Translate()));
        }

        private void ServeLastTea()
        {
            if (stage != KairaManorStage.RecordRead) return;
            stage = KairaManorStage.TeaServed;
            Map map = kaira?.MapHeld;
            if (map == null) return;
            // The first tick of the second hand in decades.
            foreach (Thing clock in map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_ManorClockStopped))
                MoteMaker.ThrowText(clock.DrawPos, map, "MW_Kaira_Tick".Translate(), Color.white);
            SoundDefOf.Tick_High?.PlayOneShotOnCamera(map);
        }

        public AcceptanceReport CanStartSeparation(Building regulator)
        {
            if (stage != KairaManorStage.TeaServed) return false;
            if (kaira == null || !kaira.Spawned || kaira.Map != regulator.Map) return "MW_Kaira_NotHere".Translate();
            if (FindMechanitor(regulator.Map, true) == null) return "MW_Kaira_NeedBandwidth".Translate();
            return true;
        }

        public void StartSeparation(Building regulator)
        {
            if (!CanStartSeparation(regulator).Accepted) return;
            stage = KairaManorStage.Separating;
            separationProgress = 0;
            demoFreezeUsed = false;
            SpawnGuards(regulator.Map, regulator);
            Find.LetterStack.ReceiveLetter("MW_Kaira_SeparationLabel".Translate(), "MW_Kaira_SeparationText".Translate(),
                LetterDefOf.ThreatBig, kaira);
        }

        // The mansion's own staff wakes with its guards: about 40% work mechs, 60% combat mechs.
        private static readonly string[] WorkerKinds = { "Mech_Paramedic", "Mech_Agrihand", "Mech_Cleansweeper", "Mech_Constructoid", "Mech_Lifter" };
        private static readonly string[] CombatKinds = { "Mech_Militor", "Mech_Scyther", "Mech_Lancer", "Mech_Legionary" };
        private const float WorkerShare = 0.4f;
        private const int MaxGuards = 24;

        private static List<PawnKindDef> Kinds(string[] names)
            => names.Select(n => DefDatabase<PawnKindDef>.GetNamedSilentFail(n)).Where(k => k != null).ToList();

        private static List<Pawn> GenerateGuards(Map map, float points)
        {
            Faction mechs = Faction.OfMechanoids;
            List<PawnKindDef> workers = Kinds(WorkerKinds), combat = Kinds(CombatKinds);
            var pawns = new List<Pawn>();
            if (mechs == null || combat.Count == 0) return pawns;
            int workerCount = 0;
            float cheapest = combat.Concat(workers).Min(k => Mathf.Max(1f, k.combatPower));
            while (points >= cheapest && pawns.Count < MaxGuards)
            {
                // Keep the running mix near the target share, picking the side that is behind.
                bool wantWorker = workers.Count > 0 && workerCount < Mathf.RoundToInt((pawns.Count + 1) * WorkerShare);
                List<PawnKindDef> pool = (wantWorker ? workers : combat).Where(k => k.combatPower <= points).ToList();
                if (pool.Count == 0) pool = combat.Concat(workers).Where(k => k.combatPower <= points).ToList();
                if (pool.Count == 0) break;
                PawnKindDef kind = pool.RandomElement();
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, mechs, PawnGenerationContext.NonPlayer, map.Tile));
                pawns.Add(pawn);
                if (workers.Contains(kind)) workerCount++;
                points -= Mathf.Max(1f, kind.combatPower);
            }
            return pawns;
        }

        private static void SpawnGuards(Map map, Building regulator)
        {
            Faction mechs = Faction.OfMechanoids;
            if (mechs == null) return;
            float points = Mathf.Max(300f, StorytellerUtility.DefaultThreatPointsNow(Find.AnyPlayerHomeMap ?? map) * 0.6f);
            List<Pawn> guards = GenerateGuards(map, points);
            if (guards.Count == 0) return;
            IntVec3 near = regulator.Position;
            foreach (Pawn guard in guards)
            {
                if (!CellFinder.TryFindRandomCellNear(near, map, 34,
                        c => c.Standable(map) && !c.Fogged(map) && !c.InHorDistOf(near, 18f), out IntVec3 cell))
                    cell = CellFinder.RandomClosewalkCellNear(near, map, 24);
                GenSpawn.Spawn(guard, cell, map);
            }
            // They go for the regulator (Kaira stands beside it) instead of raiding the landed
            // gravship. If it falls the mission fails; the survivors then leave the map.
            LordMaker.MakeNewLord(mechs, new LordJob_AssaultThings(mechs, new List<Thing> { regulator }, 1f, false), map, guards);
        }

        private void FinishSeparation(Map map)
        {
            stage = KairaManorStage.Separated;
            SettleProps(map, true);
            Find.LetterStack.ReceiveLetter("MW_Kaira_FlowLabel".Translate(), "MW_Kaira_FlowText".Translate(),
                LetterDefOf.PositiveEvent, kaira);
            TryLink(FindMechanitor(map, true) ?? FindMechanitor(null, true));
        }

        // The mansion fixtures are not destroyable (nothing in play may break them), so Destroy
        // refuses them; they are despawned instead.
        private static void RemoveFixture(Thing t)
        {
            if (t == null || t.Destroyed) return;
            if (t.def.destroyable) t.Destroy(DestroyMode.Vanish);
            else if (t.Spawned) t.DeSpawn(DestroyMode.Vanish);
        }

        // Time flows again: the clocks run (each ticks once) and the frozen props settle.
        // Also repairs maps where an older build failed to swap them.
        private static void SettleProps(Map map, bool tick)
        {
            foreach (Thing clock in map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_ManorClockStopped).ToList())
            {
                IntVec3 pos = clock.Position;
                RemoveFixture(clock);
                Thing running = pos.GetFirstThing(map, MW_KairaDefOf.MW_ManorClockRunning)
                    ?? GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_ManorClockRunning), pos, map, Rot4.North);
                if (tick) MoteMaker.ThrowText(running.DrawPos, map, "MW_Kaira_Tick".Translate(), Color.white);
            }
            // The suspended cup finally lands: its tea pools on the floor beside the table.
            foreach (Thing t in map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_SuspendedTea).ToList())
            {
                IntVec3 floor = t.Position + IntVec3.East;
                RemoveFixture(t);
                if (floor.InBounds(map) && floor.GetFirstThing(map, MW_KairaDefOf.MW_TeaPuddle) == null)
                    GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_TeaPuddle), floor, map, WipeMode.VanishOrMoveAside);
            }
            foreach (Thing t in map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_FrozenSteam).ToList()) RemoveFixture(t);
            if (tick) SoundDefOf.Tick_High?.PlayOneShotOnCamera(map);
        }

        private static bool HasFrozenProps(Map map)
            => map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_ManorClockStopped).Count > 0
               || map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_SuspendedTea).Count > 0
               || map.listerThings.ThingsOfDef(MW_KairaDefOf.MW_FrozenSteam).Count > 0;

        // ------------------------------------------------------------ failure
        // Called when the regulator is destroyed before Kaira is free. All the held decades pass at
        // once: the mansion falls to ruin, Kaira is gone from it, and the mission fails. Nocturne
        // sends a new request later (same Kaira, starting over).
        public void OnRegulatorDestroyed(Map map)
        {
            if (map == null || stage >= KairaManorStage.Separated) return;
            stage = KairaManorStage.None;
            separationProgress = 0;
            demoFreezeUsed = false;
            if (kaira != null && kaira.Spawned)
            {
                kaira.jobs?.StopAll();
                kaira.DeSpawn();
                if (!Find.WorldPawns.Contains(kaira)) Find.WorldPawns.PassToWorld(kaira, PawnDiscardDecideMode.KeepForever);
            }
            if (parlorSpot.IsValid) RuinManor(map, parlorSpot + IntVec3.North);
            Find.LetterStack.ReceiveLetter("MW_Kaira_LostLabel".Translate(), "MW_Kaira_LostText".Translate(),
                LetterDefOf.NegativeEvent, new TargetInfo(parlorSpot, map));
            Quest quest = Find.QuestManager.QuestsListForReading.Find(q => q.id == questId);
            if (quest != null && quest.State == QuestState.Ongoing) quest.End(QuestEndOutcome.Fail, false);
        }

        private static void RuinManor(Map map, IntVec3 c0)
        {
            CellRect house = CellRect.FromLimits(c0.x - 16, c0.z - 10, c0.x + 16, c0.z + 12).ClipInsideMap(map);
            ThingDef rubble = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_RubbleBuilding");
            // Lift the whole roof first. Taking it off this way hurts no one, while knocking walls
            // out from under a roof would make it collapse onto whoever is inside.
            foreach (IntVec3 cell in house)
                if (map.roofGrid.Roofed(cell) && !map.roofGrid.RoofAt(cell).isNatural) map.roofGrid.SetRoof(cell, null);
            foreach (IntVec3 cell in house)
            {
                foreach (Thing t in cell.GetThingList(map).ToList())
                {
                    if (t is Pawn || t is Plant || t.Position != cell) continue;
                    bool fixture = t.def.defName.StartsWith("MW_Manor") || t.def == MW_KairaDefOf.MW_FrozenSteam
                        || t.def == MW_KairaDefOf.MW_SuspendedTea || t.def == MW_KairaDefOf.MW_TeaPuddle;
                    bool wall = t.def == ThingDefOf.Wall;
                    if (fixture || t is Building_Door || (wall && Rand.Chance(0.55f)) || (!wall && t is Building && Rand.Chance(0.7f)))
                    {
                        RemoveFixture(t);
                        if (rubble != null && Rand.Chance(0.5f)) FilthMaker.TryMakeFilth(cell, map, rubble);
                    }
                }
                if (cell.GetEdifice(map) == null && Rand.Chance(0.3f)) map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
            }
        }

        // A mechanitor with room for her bandwidth; on the given map first when one is passed.
        public Pawn FindMechanitor(Map map, bool requireBandwidth)
        {
            float cost = kaira?.GetStatValue(StatDefOf.BandwidthCost) ?? 4f;
            IEnumerable<Pawn> pool = map != null
                ? map.mapPawns.FreeColonistsSpawned
                : PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
            foreach (Pawn p in pool)
            {
                if (p.mechanitor == null || p.Dead || p.Downed) continue;
                if (!requireBandwidth || p.mechanitor.TotalBandwidth - p.mechanitor.UsedBandwidth >= cost) return p;
            }
            return null;
        }

        public bool TryLink(Pawn mechanitor)
        {
            if (kaira == null || kaira.Dead || stage != KairaManorStage.Separated) return false;
            if (mechanitor == null)
            {
                Messages.Message("MW_Kaira_NoLink".Translate(), kaira, MessageTypeDefOf.CautionInput, false);
                return false;
            }
            kaira.jobs?.StopAll();
            kaira.SetFaction(Faction.OfPlayer);
            Hediff held = kaira.health?.hediffSet?.GetFirstHediffOfDef(MW_KairaDefOf.MW_HeldInTime);
            if (held != null) kaira.health.RemoveHediff(held);
            kaira.GetOverseer()?.relations.RemoveDirectRelation(PawnRelationDefOf.Overseer, kaira);
            mechanitor.relations.AddDirectRelation(PawnRelationDefOf.Overseer, kaira);
            stage = KairaManorStage.Joined;
            done = true;
            Find.LetterStack.ReceiveLetter("MW_Kaira_JoinedLabel".Translate(), "MW_Kaira_JoinedText".Translate(mechanitor.Named("MECHANITOR")),
                LetterDefOf.PositiveEvent, kaira);
            QuestPart_KairaManor.NotifyJoined();
            return true;
        }

        public static Building FindRegulator(Map map)
            => map?.listerThings.ThingsOfDef(MW_KairaDefOf.MW_TimeRegulator).FirstOrDefault() as Building;

        public static IntVec3 StandSpot(Building regulator)
        {
            Map map = regulator.Map;
            foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(regulator).OrderBy(c => c.x))
                if (c.InBounds(map) && c.Standable(map)) return c;
            return regulator.Position;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stage, "stage");
            Scribe_References.Look(ref kaira, "kaira", true);
            Scribe_Values.Look(ref questId, "questId", -1);
            Scribe_Values.Look(ref nextIssueTick, "nextIssueTick", -1);
            Scribe_Values.Look(ref done, "done");
            Scribe_Values.Look(ref separationProgress, "separationProgress");
            Scribe_Values.Look(ref demoFreezeUsed, "demoFreezeUsed");
            Scribe_Values.Look(ref parlorSpot, "parlorSpot", IntVec3.Invalid);
            Scribe_References.Look(ref manorMap, "manorMap");
        }

        // ------------------------------------------------------------ dev shortcuts
        [DebugAction("Maidnoid Works", "카이라 저택 임무 바로 발행", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugIssue()
        {
            GameComponent_KairaManor c = Get;
            if (c == null) return;
            c.done = false;
            c.TryIssue(Find.TickManager.TicksGame);
            Messages.Message(c.questId >= 0 ? "저택 임무를 발행했습니다." : "임무 조건이 맞지 않아 발행하지 못했습니다.",
                MessageTypeDefOf.NeutralEvent, false);
        }

        [DebugAction("Maidnoid Works", "카이라 저택: 다음 단계로", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugAdvance()
        {
            GameComponent_KairaManor c = Get;
            if (c == null) return;
            switch (c.stage)
            {
                case KairaManorStage.Discovered: c.OnLedgerRead(); break;
                case KairaManorStage.RecordRead: c.ServeLastTea(); break;
                case KairaManorStage.TeaServed:
                    Building reg = FindRegulator(c.kaira?.Map);
                    if (reg != null) c.StartSeparation(reg);
                    break;
                case KairaManorStage.Separating: c.separationProgress = SeparationTicks - 60; break;
                case KairaManorStage.Separated: c.TryLink(c.FindMechanitor(null, true)); break;
            }
            Messages.Message("카이라 저택 단계: " + c.stage, MessageTypeDefOf.NeutralEvent, false);
        }
    }

    // ---------------------------------------------------------------- interactions
    public sealed class FloatMenuOptionProvider_KairaManor : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool MechanoidCanDo => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing is Pawn || clickedThing?.def != MW_KairaDefOf.MW_ManorLedger) return null;
            Pawn pawn = context.FirstSelectedPawn;
            GameComponent_KairaManor c = GameComponent_KairaManor.Get;
            if (pawn?.Faction != Faction.OfPlayer || c == null || c.Stage != KairaManorStage.Discovered) return null;
            return Order(pawn, clickedThing, "MW_Kaira_ReadLedger".Translate(), MW_KairaDefOf.MW_ReadManorLedger);
        }

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            GameComponent_KairaManor c = GameComponent_KairaManor.Get;
            Pawn pawn = context.FirstSelectedPawn;
            if (c == null || clickedPawn == null || clickedPawn != c.Kaira || pawn?.Faction != Faction.OfPlayer
                || clickedPawn.Faction == Faction.OfPlayer) return null;
            if (c.Stage == KairaManorStage.Separated)
            {
                if (pawn.mechanitor == null) return null;
                float cost = clickedPawn.GetStatValue(StatDefOf.BandwidthCost);
                if (pawn.mechanitor.TotalBandwidth - pawn.mechanitor.UsedBandwidth < cost)
                    return new FloatMenuOption("MW_Kaira_LinkOption".Translate() + " (" + "MW_Kaira_NeedBandwidthShort".Translate() + ")", null);
                return Order(pawn, clickedPawn, "MW_Kaira_LinkOption".Translate(), MW_KairaDefOf.MW_LinkKaira);
            }
            string label = c.Stage == KairaManorStage.RecordRead ? "MW_Kaira_ShowRecord".Translate() : "MW_Kaira_Talk".Translate();
            return Order(pawn, clickedPawn, label, MW_KairaDefOf.MW_SpeakWithKaira);
        }

        private static FloatMenuOption Order(Pawn pawn, Thing target, string label, JobDef def)
        {
            if (!pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(def, target), JobTag.Misc)), pawn, target);
        }
    }

    public abstract class JobDriver_KairaManorTouch : JobDriver
    {
        protected abstract int WorkTicks { get; }
        protected abstract void Finish();

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            if (WorkTicks > 0)
            {
                Toil work = Toils_General.Wait(WorkTicks, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
                work.handlingFacing = true;
                yield return work;
            }
            Toil finish = ToilMaker.MakeToil("KairaManorFinish");
            finish.initAction = Finish;
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public sealed class JobDriver_ReadManorLedger : JobDriver_KairaManorTouch
    {
        protected override int WorkTicks => 240;
        protected override void Finish() => GameComponent_KairaManor.Get?.OnLedgerRead();
    }

    public sealed class JobDriver_SpeakWithKaira : JobDriver_KairaManorTouch
    {
        protected override int WorkTicks => 30;
        protected override void Finish() => GameComponent_KairaManor.Get?.OpenDialogue();
    }

    public sealed class JobDriver_LinkKaira : JobDriver_KairaManorTouch
    {
        protected override int WorkTicks => 120;
        protected override void Finish() => GameComponent_KairaManor.Get?.TryLink(pawn);
    }

    // The regulator's separation command and progress readout.
    public sealed class CompProperties_TimeRegulator : CompProperties
    {
        public CompProperties_TimeRegulator() { compClass = typeof(CompTimeRegulator); }
    }

    public sealed class CompTimeRegulator : ThingComp
    {
        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (mode != DestroyMode.Vanish) GameComponent_KairaManor.Get?.OnRegulatorDestroyed(previousMap);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra()) yield return g;
            GameComponent_KairaManor c = GameComponent_KairaManor.Get;
            if (c == null || !(parent is Building regulator)) yield break;
            if (c.Stage == KairaManorStage.TeaServed)
            {
                var cmd = new Command_Action
                {
                    defaultLabel = "MW_Kaira_StartSeparation".Translate(),
                    defaultDesc = "MW_Kaira_StartSeparationDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/MaidnoidWorks/Talents/FinalRound"),
                    action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "MW_Kaira_StartSeparationConfirm".Translate(), () => c.StartSeparation(regulator), true)),
                };
                AcceptanceReport can = c.CanStartSeparation(regulator);
                if (!can.Accepted) cmd.Disable(can.Reason);
                yield return cmd;
            }
        }

        public override string CompInspectStringExtra()
        {
            GameComponent_KairaManor c = GameComponent_KairaManor.Get;
            if (c == null || c.Stage != KairaManorStage.Separating) return null;
            return "MW_Kaira_SeparationProgress".Translate(
                (c.SeparationProgress / 60).ToString(), (GameComponent_KairaManor.SeparationTicks / 60).ToString());
        }
    }

    // ---------------------------------------------------------------- map
    // A wooden mansion inside a fenced garden. Coordinates are relative to the mansion centre c0
    // (x east, z north). The cross-shaped house fits in x -16..16, z -10..12; the fence is
    // x -20..20, z -14..15.
    //   south:  conservatory (west), foyer with the front door (juts out), pantry (east)
    //   middle: study with the ledger (juts out west), parlor with Kaira, the clock and tea,
    //           regulator room (juts out east)
    //   north:  master bedroom, dining room (juts out), maid's room
    // The garden has a flagstone path from the fence opening, flower beds, hedges and trees.
    // The step runs late (order 1140, after ruins, plants and rock chunks) so nothing else lands
    // inside the house.
    public sealed class GenStep_KairaManor : GenStep
    {
        private static readonly CellRect BuildingRel = CellRect.FromLimits(-16, -10, 16, 12);
        private static readonly CellRect FenceRel = CellRect.FromLimits(-20, -14, 20, 15);

        public override int SeedPart => 730214455;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 40, c => CanPlaceAt(c, map), out IntVec3 c0))
                c0 = map.Center;
            CellRect fence = Shift(FenceRel, c0).ClipInsideMap(map);
            CellRect building = Shift(BuildingRel, c0).ClipInsideMap(map);

            ThingDef log = ThingDefOf.WoodLog;
            TerrainDef wood = Terrain("WoodPlankFloor", TerrainDefOf.Concrete);
            TerrainDef carpetRed = Terrain("CarpetRed", wood);
            TerrainDef carpetGreen = Terrain("CarpetGreen", wood);
            TerrainDef flagstone = Terrain("FlagstoneMarble", Terrain("FlagstoneSandstone", TerrainDefOf.Concrete));
            TerrainDef metal = Terrain("MetalTile", TerrainDefOf.Concrete);
            TerrainDef soil = TerrainDefOf.Soil;

            // Clear the whole site, including any rock, and lay garden soil.
            foreach (IntVec3 cell in fence)
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                    if (!(thing is Pawn)) thing.Destroy(DestroyMode.Vanish);
                map.roofGrid.SetRoof(cell, null);
                TerrainDef here = cell.GetTerrain(map);
                if (here == null || (!here.IsWater && here.passability != Traversability.Impassable)) map.terrainGrid.SetTerrain(cell, soil);
            }

            // ---- garden
            // Fence with a three-cell opening on the south side; a few posts have fallen.
            foreach (IntVec3 cell in fence.EdgeCells)
            {
                IntVec3 rel = cell - c0;
                if (rel.z == FenceRel.minZ && Mathf.Abs(rel.x) <= 1) continue;
                if (Rand.Chance(0.07f)) continue;
                Spawn(map, "Fence", cell, Rot4.North, log, fence);
            }
            // Flagstone path from the opening to the front door.
            Floor(map, c0, -1, 1, -14, -11, flagstone);
            // Flower beds either side of the path.
            for (int x = 4; x <= 10; x++)
                for (int z = -13; z <= -12; z++)
                {
                    string flower = x % 2 == 0 ? "Plant_Rose" : "Plant_Daylily";
                    PlantAt(map, c0 + new IntVec3(x, 0, z), flower);
                    PlantAt(map, c0 + new IntVec3(-x, 0, z), flower);
                }
            // Trees in the corners, beside the wings and behind the house.
            foreach (IntVec3 rel in new[] { new IntVec3(-18, 0, -12), new IntVec3(18, 0, -12), new IntVec3(-18, 0, 13),
                         new IntVec3(18, 0, 13), new IntVec3(-9, 0, 13), new IntVec3(9, 0, 13), new IntVec3(-18, 0, 8),
                         new IntVec3(18, 0, 8), new IntVec3(-16, 0, -7), new IntVec3(16, 0, -7) })
                PlantAt(map, c0 + rel, Rand.Bool ? "Plant_TreeOak" : "Plant_TreePoplar");
            // Overgrown hedges just inside the fence.
            foreach (IntVec3 cell in fence.ContractedBy(1).EdgeCells)
                if (Rand.Chance(0.45f)) PlantAt(map, cell, "Plant_Bush");

            // ---- house: a cross-shaped plan. The foyer juts out south, the study and regulator
            // room west and east, the dining room north; the corner rooms sit back.
            foreach (IntVec3 cell in building)
                map.snowGrid?.SetDepth(cell, 0f);
            Room(map, c0, -3, 3, -10, -3, flagstone, log);        // foyer
            Room(map, c0, -13, -3, -8, -3, wood, log);            // conservatory
            Room(map, c0, 3, 13, -8, -3, wood, log);              // pantry
            Room(map, c0, -16, -6, -3, 5, wood, log);             // study
            Room(map, c0, -6, 6, -3, 5, carpetRed, log);          // parlor
            Room(map, c0, 6, 16, -3, 5, metal, log);              // regulator room
            Room(map, c0, -13, -4, 5, 10, carpetGreen, log);      // master bedroom
            Room(map, c0, -4, 4, 5, 12, wood, log);               // dining room
            Room(map, c0, 4, 13, 5, 10, wood, log);               // maid's room
            foreach (IntVec3 rel in new[] { new IntVec3(0, 0, -10), new IntVec3(0, 0, -3), new IntVec3(-3, 0, -5),
                         new IntVec3(3, 0, -5), new IntVec3(-6, 0, 1), new IntVec3(6, 0, 1), new IntVec3(3, 0, 5),
                         new IntVec3(-9, 0, 5), new IntVec3(9, 0, 5) })
                Door(map, c0 + rel, log);

            // Foyer: a pair of potted plants by the door.
            CellRect foyer = Inner(c0, -3, 3, -10, -3);
            PottedPlant(map, c0 + new IntVec3(-2, 0, -9), log, foyer);
            PottedPlant(map, c0 + new IntVec3(2, 0, -9), log, foyer);

            // Parlor: tea table and chairs, the cup with its steam just above it, one stopped clock
            // on the middle of the north wall.
            CellRect parlor = Inner(c0, -6, 6, -3, 5);
            IntVec3 table = c0;
            Spawn(map, "Table2x2c", table, Rot4.North, log, parlor);
            Spawn(map, "DiningChair", table + new IntVec3(-1, 0, 0), Rot4.East, log, parlor);
            Spawn(map, "DiningChair", table + new IntVec3(2, 0, 0), Rot4.West, log, parlor);
            Spawn(map, "Armchair", c0 + new IntVec3(-4, 0, -1), Rot4.East, log, parlor);
            Spawn(map, "Armchair", c0 + new IntVec3(4, 0, -1), Rot4.West, log, parlor);
            PottedPlant(map, c0 + new IntVec3(-5, 0, -2), log, parlor);
            PottedPlant(map, c0 + new IntVec3(5, 0, -2), log, parlor);
            IntVec3 cup = table + new IntVec3(1, 0, 1);
            bool timeStopped = (GameComponent_KairaManor.Get?.Stage ?? KairaManorStage.None) < KairaManorStage.Separated;
            if (timeStopped)
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_SuspendedTea), cup, map, WipeMode.VanishOrMoveAside);
                GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_FrozenSteam), cup + IntVec3.North, map, WipeMode.VanishOrMoveAside);
            }
            else
                GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_TeaPuddle), cup + IntVec3.East, map, WipeMode.VanishOrMoveAside);
            ThingDef clockDef = timeStopped ? MW_KairaDefOf.MW_ManorClockStopped : MW_KairaDefOf.MW_ManorClockRunning;
            GenSpawn.Spawn(ThingMaker.MakeThing(clockDef), c0 + new IntVec3(0, 0, 4), map, Rot4.North, WipeMode.Vanish);

            // Study: shelves on the west wall, the ledger terminal and a reading chair.
            CellRect study = Inner(c0, -16, -6, -3, 5);
            Spawn(map, "Bookcase", c0 + new IntVec3(-15, 0, 1), Rot4.East, log, study);
            Spawn(map, "Bookcase", c0 + new IntVec3(-15, 0, 3), Rot4.East, log, study);
            Spawn(map, "Bookcase", c0 + new IntVec3(-15, 0, -1), Rot4.East, log, study);
            Spawn(map, "Armchair", c0 + new IntVec3(-8, 0, -1), Rot4.West, log, study);
            GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_ManorLedger), c0 + new IntVec3(-11, 0, 2), map, Rot4.South, WipeMode.Vanish);

            // Regulator room.
            GenSpawn.Spawn(ThingMaker.MakeThing(MW_KairaDefOf.MW_TimeRegulator), c0 + new IntVec3(11, 0, 1), map, Rot4.North, WipeMode.Vanish);

            // Conservatory: potted roses and, with Royalty, the piano.
            CellRect conservatory = Inner(c0, -13, -3, -8, -3);
            for (int x = -11; x <= -5; x += 2)
            {
                PottedPlant(map, c0 + new IntVec3(x, 0, -7), log, conservatory);
                PottedPlant(map, c0 + new IntVec3(x, 0, -4), log, conservatory);
            }
            Spawn(map, "Piano", c0 + new IntVec3(-9, 0, -6), Rot4.North, log, conservatory);
            Spawn(map, "Armchair", c0 + new IntVec3(-5, 0, -6), Rot4.West, log, conservatory);

            // Pantry: shelves along the north wall.
            CellRect pantry = Inner(c0, 3, 13, -8, -3);
            for (int x = 5; x <= 11; x += 3) Spawn(map, "Shelf", c0 + new IntVec3(x, 0, -4), Rot4.South, log, pantry);

            // Master bedroom.
            CellRect bedroom = Inner(c0, -13, -4, 5, 10);
            Spawn(map, "DoubleBed", c0 + new IntVec3(-9, 0, 8), Rot4.South, log, bedroom);
            Spawn(map, "EndTable", c0 + new IntVec3(-11, 0, 9), Rot4.South, log, bedroom);
            Spawn(map, "EndTable", c0 + new IntVec3(-6, 0, 9), Rot4.South, log, bedroom);
            Spawn(map, "Dresser", c0 + new IntVec3(-12, 0, 6), Rot4.North, log, bedroom);
            Spawn(map, "Armchair", c0 + new IntVec3(-5, 0, 6), Rot4.West, log, bedroom);

            // Dining room: a long table for guests.
            CellRect dining = Inner(c0, -4, 4, 5, 12);
            Spawn(map, "Table2x2c", c0 + new IntVec3(-2, 0, 8), Rot4.North, log, dining);
            Spawn(map, "Table2x2c", c0 + new IntVec3(0, 0, 8), Rot4.North, log, dining);
            for (int x = -2; x <= 1; x++)
            {
                Spawn(map, "DiningChair", c0 + new IntVec3(x, 0, 7), Rot4.North, log, dining);
                Spawn(map, "DiningChair", c0 + new IntVec3(x, 0, 10), Rot4.South, log, dining);
            }

            // Maid's room: a narrow bed and a dresser, kept spotless.
            CellRect maid = Inner(c0, 4, 13, 5, 10);
            Spawn(map, "Bed", c0 + new IntVec3(11, 0, 8), Rot4.South, log, maid);
            Spawn(map, "EndTable", c0 + new IntVec3(12, 0, 9), Rot4.South, log, maid);
            Spawn(map, "Dresser", c0 + new IntVec3(7, 0, 9), Rot4.South, log, maid);
            PottedPlant(map, c0 + new IntVec3(5, 0, 6), log, maid);

            MapGenerator.SetVar("RectOfInterest", fence);
            MapGenerator.GetOrGenerateVar<List<CellRect>>("UsedRects").Add(fence);
            GameComponent_KairaManor.Get?.OnManorGenerated(map, c0 + new IntVec3(0, 0, -1));
        }

        private static CellRect Shift(CellRect rel, IntVec3 c0)
            => CellRect.FromLimits(c0.x + rel.minX, c0.z + rel.minZ, c0.x + rel.maxX, c0.z + rel.maxZ);

        private static CellRect Inner(IntVec3 c0, int minX, int maxX, int minZ, int maxZ)
            => CellRect.FromLimits(c0.x + minX + 1, c0.z + minZ + 1, c0.x + maxX - 1, c0.z + maxZ - 1);

        private static TerrainDef Terrain(string defName, TerrainDef fallback)
            => DefDatabase<TerrainDef>.GetNamedSilentFail(defName) ?? fallback;

        private static void Floor(Map map, IntVec3 c0, int minX, int maxX, int minZ, int maxZ, TerrainDef floor)
        {
            foreach (IntVec3 cell in CellRect.FromLimits(c0.x + minX, c0.z + minZ, c0.x + maxX, c0.z + maxZ))
                if (cell.InBounds(map)) map.terrainGrid.SetTerrain(cell, floor);
        }

        // Walls on the edge (shared walls are only placed once), floor and roof everywhere.
        private static void Room(Map map, IntVec3 c0, int minX, int maxX, int minZ, int maxZ, TerrainDef floor, ThingDef stuff)
        {
            var rect = CellRect.FromLimits(c0.x + minX, c0.z + minZ, c0.x + maxX, c0.z + maxZ).ClipInsideMap(map);
            foreach (IntVec3 cell in rect)
            {
                map.terrainGrid.SetTerrain(cell, floor);
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                foreach (Thing t in cell.GetThingList(map).ToList())
                    if (t is Plant) t.Destroy(DestroyMode.Vanish);
            }
            foreach (IntVec3 cell in rect.EdgeCells)
                if (cell.GetEdifice(map) == null) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, stuff), cell, map, WipeMode.Vanish);
        }

        private static void Door(Map map, IntVec3 cell, ThingDef stuff)
        {
            if (!cell.InBounds(map)) return;
            GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, stuff), cell, map, WipeMode.Vanish);
        }

        // Spawns furniture only when its whole footprint fits inside the given area and is free, so
        // a missing or differently sized def never eats a wall.
        private static Thing Spawn(Map map, string defName, IntVec3 cell, Rot4 rot, ThingDef stuff, CellRect within)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) return null;
            CellRect footprint = GenAdj.OccupiedRect(cell, rot, def.size);
            foreach (IntVec3 c in footprint)
                if (!c.InBounds(map) || !within.Contains(c) || c.GetEdifice(map) != null) return null;
            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff : null);
            return GenSpawn.Spawn(thing, cell, map, rot, WipeMode.Vanish);
        }

        private static void PottedPlant(Map map, IntVec3 cell, ThingDef stuff, CellRect within)
        {
            if (Spawn(map, "PlantPot", cell, Rot4.North, stuff, within) != null)
                PlantAt(map, cell, Rand.Bool ? "Plant_Rose" : "Plant_Daylily");
        }

        private static void PlantAt(Map map, IntVec3 cell, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def?.plant == null || !cell.InBounds(map) || cell.GetPlant(map) != null) return;
            if (cell.GetEdifice(map) is Building b && !(b.def.defName == "PlantPot")) return;
            if (!def.CanEverPlantAt(cell, map)) return;
            var plant = (Plant)ThingMaker.MakeThing(def);
            plant.Growth = 1f;
            GenSpawn.Spawn(plant, cell, map);
        }

        // The house needs firm ground; the garden only needs to be dry land.
        private static bool CanPlaceAt(IntVec3 center, Map map)
        {
            CellRect fence = Shift(FenceRel, center);
            if (!fence.InBounds(map)) return false;
            CellRect building = Shift(BuildingRel, center);
            foreach (IntVec3 cell in fence)
            {
                TerrainDef terrain = cell.GetTerrain(map);
                if (terrain == null || terrain.IsWater) return false;
                if (building.Contains(cell) && (terrain.passability == Traversability.Impassable
                        || !cell.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy)))
                    return false;
            }
            return true;
        }
    }

    // ---------------------------------------------------------------- quest glue
    public sealed class QuestPart_KairaManor : QuestPartActivable
    {
        public static void NotifyJoined()
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null) return;
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].State != QuestState.Ongoing) continue;
                foreach (QuestPart part in quests[i].PartsListForReading)
                    if (part is QuestPart_KairaManor manor && manor.State == QuestPartState.Enabled)
                        manor.Complete();
            }
        }
    }

    // Vanilla QuestNode_GetSiteTile can land on an Odyssey landmark tile even with a zero landmark
    // chance (it only stops requiring one). A landmark like ancient ruins buries the mansion in
    // unrelated buildings, so this picks a tile without a landmark and only falls back to any tile.
    public sealed class QuestNode_KairaManorTile : QuestNode
    {
        [NoTranslate] public SlateRef<string> storeAs;
        public IntRange distance = new IntRange(2, 14);

        protected override bool TestRunInt(Slate slate) => TryFind(slate, out _);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (TryFind(slate, out PlanetTile tile)) slate.Set(storeAs.GetValue(slate), tile);
        }

        private bool TryFind(Slate slate, out PlanetTile tile)
        {
            PlanetTile near = slate.TryGet("map", out Map map) && map != null ? map.Tile : PlanetTile.Invalid;
            if (TileFinder.TryFindNewSiteTile(out tile, near, distance.min, distance.max, false, null, 0f, false,
                    TileFinderMode.Near, false, false, null, t => Find.World.landmarks[t] == null))
                return true;
            return TileFinder.TryFindNewSiteTile(out tile, near, distance.min, distance.max, false, null, 0f, false,
                TileFinderMode.Near);
        }
    }

    public sealed class QuestNode_KairaManor : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_KairaManor { inSignalEnable = QuestGen.quest.InitiateSignal };
            part.outSignalsCompleted.Add(QuestGenUtility.HardcodedSignalWithQuestID(outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }
}
