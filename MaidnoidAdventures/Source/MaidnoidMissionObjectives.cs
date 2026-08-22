using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    public sealed class GenStep_MaidnoidMissionTerminal : GenStep
    {
        public ThingDef terminalDef;

        public override int SeedPart => 174019337;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null || terminalDef == null)
            {
                return;
            }

            // Site GenSteps are Def-driven, so they can also run for a site
            // that belongs to an already-issued legacy quest. Only place the
            // terminal when that exact world object has the new objective
            // part; old quests keep their original completion condition and
            // do not receive a misleading, unused terminal.
            if (!QuestPart_MaidnoidHackObjective.HasObjectiveFor(map.Parent))
            {
                return;
            }

            List<Thing> existing = map.listerThings.ThingsOfDef(terminalDef);
            if (existing != null && existing.Count > 0)
            {
                return;
            }

            IntVec3 cell = MaidnoidMissionPlacementUtility
                .FindOutpostControlCell(map, terminalDef);
            if (!cell.IsValid)
            {
                Log.Warning(
                    "[Maidnoid Adventures] Could not place mission terminal "
                    + terminalDef.defName
                    + " on "
                    + map.Parent);
                return;
            }

            Thing terminal = ThingMaker.MakeThing(terminalDef);
            terminal.SetFaction(map.ParentFaction);
            GenSpawn.Spawn(
                terminal,
                cell,
                map,
                terminalDef.defaultPlacingRot,
                WipeMode.Vanish);
        }
    }

    /// <summary>
    /// Places mission controls inside the generated outpost rather than at
    /// the map center. GenStep_Outpost records its footprint in UsedRects;
    /// reusing that ownership boundary keeps later objective GenSteps from
    /// inventing a second, competing base-layout system.
    /// </summary>
    internal static class MaidnoidMissionPlacementUtility
    {
        private const string UsedRectsKey = "UsedRects";

        public static IntVec3 FindOutpostControlCell(
            Map map,
            ThingDef thingDef)
        {
            if (map == null || thingDef == null)
            {
                return IntVec3.Invalid;
            }

            List<CellRect> usedRects = MapGenerator
                .GetOrGenerateVar<List<CellRect>>(UsedRectsKey);
            CellRect footprint = LargestValidRect(usedRects, map);
            IntVec3 roofed = BestCell(
                footprint,
                map,
                requireRoof: true);
            if (roofed.IsValid)
            {
                return roofed;
            }

            // Some small outpost sketches have no roofed room. Keep the
            // objective on a flank of the actual compound in that case, so
            // approaching from cover is still possible and the terminal no
            // longer sits in the literal center of an open map.
            IntVec3 flank = BestCell(
                footprint,
                map,
                requireRoof: false);
            if (flank.IsValid)
            {
                return flank;
            }

            IntVec3 fallbackCenter = footprint.Area > 0
                ? footprint.CenterCell
                : map.Center;
            return CellFinder.FindNoWipeSpawnLocNear(
                fallbackCenter,
                map,
                thingDef,
                thingDef.defaultPlacingRot,
                18);
        }

        private static CellRect LargestValidRect(
            List<CellRect> rects,
            Map map)
        {
            CellRect best = CellRect.Empty;
            int bestArea = -1;
            if (rects == null)
            {
                return best;
            }

            for (int index = 0; index < rects.Count; index++)
            {
                CellRect rect = rects[index];
                if (rect.Area <= 0 || !rect.CenterCell.InBounds(map))
                {
                    continue;
                }

                int area = rect.Area;
                if (area > bestArea)
                {
                    best = rect;
                    bestArea = area;
                }
            }

            return best;
        }

        private static IntVec3 BestCell(
            CellRect rect,
            Map map,
            bool requireRoof)
        {
            if (rect.Area <= 0)
            {
                return IntVec3.Invalid;
            }

            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MinValue;
            foreach (IntVec3 cell in rect.Cells)
            {
                if (!cell.InBounds(map)
                    || !cell.Standable(map)
                    || cell.GetFirstBuilding(map) != null
                    || (requireRoof && !cell.Roofed(map)))
                {
                    continue;
                }

                // Prefer a side room over the center of the compound. A
                // little wall adjacency makes control rooms win over large
                // open halls without requiring a brittle room-role lookup.
                float score = cell.DistanceToSquared(rect.CenterCell);
                for (int direction = 0;
                     direction < GenAdj.CardinalDirections.Length;
                     direction++)
                {
                    IntVec3 adjacent = cell
                        + GenAdj.CardinalDirections[direction];
                    if (adjacent.InBounds(map)
                        && adjacent.GetEdifice(map)?.def
                            == ThingDefOf.Wall)
                    {
                        score += 40f;
                    }
                }

                if (requireRoof)
                {
                    score += 1000f;
                }

                if (score > bestScore)
                {
                    best = cell;
                    bestScore = score;
                }
            }

            return best;
        }
    }

    public sealed class GenStep_MaidnoidCommandRelay : GenStep
    {
        public ThingDef relayDef;

        public override int SeedPart => 174019341;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map == null
                || relayDef == null
                || map.listerThings.ThingsOfDef(relayDef).Count > 0)
            {
                return;
            }

            IntVec3 cell = MaidnoidMissionPlacementUtility
                .FindOutpostControlCell(map, relayDef);
            if (!cell.IsValid)
            {
                Log.Warning(
                    "[Maidnoid Adventures] Could not place command relay "
                    + relayDef.defName
                    + " on "
                    + map.Parent);
                return;
            }

            Thing relay = ThingMaker.MakeThing(relayDef);
            relay.SetFaction(map.ParentFaction);
            GenSpawn.Spawn(
                relay,
                cell,
                map,
                relayDef.defaultPlacingRot,
                WipeMode.Vanish);
        }
    }

    public sealed class QuestPart_MaidnoidHackObjective
        : QuestPartActivable
    {
        public WorldObject targetSite;
        public string terminalDefName;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        private Thing terminal;
        private bool completed;

        public static bool HasObjectiveFor(WorldObject worldObject)
        {
            if (worldObject == null || Find.QuestManager == null)
            {
                return false;
            }

            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                IReadOnlyList<QuestPart> parts =
                    quests[questIndex].PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidHackObjective objective
                        && objective.targetSite == worldObject)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public override string DescriptionPart
        {
            get
            {
                string key = completed
                    ? completedDescriptionKey
                    : activeDescriptionKey;
                return key.NullOrEmpty() ? null : key.Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            ResolveTerminal();
            CompHackable hackable = terminal?.TryGetComp<CompHackable>();
            if (hackable?.IsHacked != true)
            {
                return;
            }

            completed = true;
            Complete();
        }

        private void ResolveTerminal()
        {
            if (terminal != null && !terminal.Destroyed)
            {
                return;
            }

            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(
                terminalDefName);
            Map map = (targetSite as MapParent)?.Map;
            if (def == null || map == null)
            {
                return;
            }

            List<Thing> candidates = map.listerThings.ThingsOfDef(def);
            if (candidates != null && candidates.Count > 0)
            {
                terminal = candidates[0];
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref targetSite, "targetSite");
            Scribe_Values.Look(ref terminalDefName, "terminalDefName");
            Scribe_Values.Look(
                ref activeDescriptionKey,
                "activeDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_References.Look(ref terminal, "terminal");
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidHackObjective : QuestNode
    {
        public SlateRef<WorldObject> site;
        public SlateRef<string> terminalDefName;
        public SlateRef<string> outSignalComplete;
        public SlateRef<string> activeDescriptionKey;
        public SlateRef<string> completedDescriptionKey;

        protected override bool TestRunInt(Slate slate)
        {
            return site.GetValue(slate) != null
                && DefDatabase<ThingDef>.GetNamedSilentFail(
                    terminalDefName.GetValue(slate)) != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidHackObjective
            {
                targetSite = site.GetValue(slate),
                terminalDefName = terminalDefName.GetValue(slate),
                activeDescriptionKey = activeDescriptionKey.GetValue(slate),
                completedDescriptionKey =
                    completedDescriptionKey.GetValue(slate),
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }
}
