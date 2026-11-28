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

            if (!MaidnoidMissionPlacementUtility
                .TryFindOutpostControlPlacement(
                    map, terminalDef, out IntVec3 cell,
                    out Rot4 rotation))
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
                rotation,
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

        private static readonly Rot4[] Rotations =
        {
            Rot4.North, Rot4.East, Rot4.South, Rot4.West
        };

        public static bool TryFindOutpostControlPlacement(
            Map map, ThingDef thingDef, out IntVec3 cell,
            out Rot4 rotation)
        {
            cell = IntVec3.Invalid;
            rotation = Rot4.North;
            if (map == null || thingDef == null)
            {
                return false;
            }

            List<CellRect> usedRects = MapGenerator
                .GetOrGenerateVar<List<CellRect>>(UsedRectsKey);
            CellRect footprint = LargestValidRect(usedRects, map);
            if (TryBestCell(footprint, map, thingDef,
                    requireRoof: true, out cell, out rotation))
            {
                return true;
            }

            // Some small outpost sketches have no roofed room. Keep the
            // objective on a flank of the actual compound in that case, so
            // approaching from cover is still possible and the terminal no
            // longer sits in the literal center of an open map.
            if (TryBestCell(footprint, map, thingDef,
                    requireRoof: false, out cell, out rotation))
            {
                return true;
            }

            IntVec3 fallbackCenter = footprint.Area > 0
                ? footprint.CenterCell
                : map.Center;
            foreach (IntVec3 candidate in GenRadial.RadialCellsAround(
                         fallbackCenter, 18f, true))
            {
                if (CanOccupy(candidate, map)
                    && TryFindRotation(thingDef, candidate, map,
                        thingDef.defaultPlacingRot, false,
                        out rotation))
                {
                    cell = candidate;
                    return true;
                }
            }

            return false;
        }

        public static bool TryFindRotation(
            ThingDef thingDef, IntVec3 cell, Map map,
            Rot4 preferred, bool requireEdgeAccess,
            out Rot4 rotation)
        {
            if (CanUseInteractionCell(thingDef, cell, preferred,
                    map, requireEdgeAccess))
            {
                rotation = preferred;
                return true;
            }

            foreach (Rot4 candidate in Rotations)
            {
                if (candidate != preferred
                    && CanUseInteractionCell(thingDef, cell, candidate,
                        map, requireEdgeAccess))
                {
                    rotation = candidate;
                    return true;
                }
            }

            rotation = preferred;
            return false;
        }

        public static bool CanOccupy(IntVec3 cell, Map map)
        {
            if (!cell.InBounds(map) || !cell.Standable(map))
            {
                return false;
            }

            foreach (Thing thing in cell.GetThingList(map))
            {
                if (thing.def.category == ThingCategory.Building
                    || thing.def.category == ThingCategory.Item
                    || thing.def.category == ThingCategory.Pawn)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool CanUseInteractionCell(
            ThingDef thingDef, IntVec3 cell, Rot4 rotation,
            Map map, bool requireEdgeAccess)
        {
            IntVec3 interaction = ThingUtility.InteractionCellWhenAt(
                thingDef, cell, rotation, map);
            return interaction != cell
                && interaction.InBounds(map)
                && interaction.Standable(map)
                && interaction.GetFirstBuilding(map) == null
                && (!requireEdgeAccess
                    || map.reachability.CanReachMapEdge(
                        interaction,
                        TraverseParms.For(TraverseMode.PassDoors)));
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

        private static bool TryBestCell(
            CellRect rect, Map map, ThingDef thingDef,
            bool requireRoof, out IntVec3 best,
            out Rot4 bestRotation)
        {
            best = IntVec3.Invalid;
            bestRotation = thingDef.defaultPlacingRot;
            if (rect.Area <= 0)
            {
                return false;
            }

            float bestScore = float.MinValue;
            foreach (IntVec3 cell in rect.Cells)
            {
                if (!CanOccupy(cell, map)
                    || (requireRoof && !cell.Roofed(map))
                    || !TryFindRotation(thingDef, cell, map,
                        thingDef.defaultPlacingRot, false,
                        out Rot4 candidateRotation))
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
                    bestRotation = candidateRotation;
                    bestScore = score;
                }
            }

            return best.IsValid;
        }
    }

    // The outpost's later GenSteps can block a previously clear work cell.
    // Validate after map generation, including terminals in existing saves.
    public sealed class CompProperties_MaidnoidMissionControlPlacement
        : CompProperties
    {
        public CompProperties_MaidnoidMissionControlPlacement()
        {
            compClass = typeof(CompMaidnoidMissionControlPlacement);
        }
    }

    public sealed class CompMaidnoidMissionControlPlacement : ThingComp
    {
        private int checksRemaining;
        private int ticksUntilCheck;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            checksRemaining = 10;
            ticksUntilCheck = 60;
        }

        public override void CompTickInterval(int delta)
        {
            base.CompTickInterval(delta);
            if (checksRemaining <= 0 || !parent.Spawned
                || Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            ticksUntilCheck -= delta;
            if (ticksUntilCheck > 0)
            {
                return;
            }

            ticksUntilCheck = 60;
            checksRemaining--;
            if (parent.TryGetComp<CompHackable>()?.IsHacked == true)
            {
                checksRemaining = 0;
                return;
            }

            Map map = parent.Map;
            IntVec3 cell = parent.Position;
            if (MaidnoidMissionPlacementUtility.TryFindRotation(
                    parent.def, cell, map, parent.Rotation, true,
                    out Rot4 rotation))
            {
                if (parent.Rotation != rotation)
                {
                    parent.Rotation = rotation;
                    parent.DirtyMapMesh(map);
                }

                checksRemaining = 0;
                return;
            }

            foreach (IntVec3 candidate in GenRadial.RadialCellsAround(
                         cell, 24f, false))
            {
                if (!MaidnoidMissionPlacementUtility.CanOccupy(
                        candidate, map)
                    || !MaidnoidMissionPlacementUtility.TryFindRotation(
                        parent.def, candidate, map,
                        parent.Rotation, true, out rotation))
                {
                    continue;
                }

                // Moving the same 1x1 building preserves its Hackable comp,
                // progress, faction and the quest's Thing reference.
                parent.Rotation = rotation;
                parent.Position = candidate;
                checksRemaining = 0;
                return;
            }

            if (checksRemaining == 0)
            {
                Log.Warning("[Maidnoid Adventures] No reachable work cell "
                    + "near mission control " + parent + " on " + map);
            }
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

            if (!MaidnoidMissionPlacementUtility
                .TryFindOutpostControlPlacement(
                    map, relayDef, out IntVec3 cell,
                    out Rot4 rotation))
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
                rotation,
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
        public bool releaseSortieHoundOnCompletion;

        private Thing terminal;
        private bool completed;

        public bool IsCompleted => completed;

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
            if (releaseSortieHoundOnCompletion)
            {
                MaidnoidSortieHoundEscape.WithdrawAfterWorkshopHack(
                    (targetSite as MapParent)?.Map);
            }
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
            Scribe_Values.Look(
                ref releaseSortieHoundOnCompletion,
                "releaseSortieHoundOnCompletion",
                false);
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
        public bool releaseSortieHoundOnCompletion;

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
                releaseSortieHoundOnCompletion =
                    releaseSortieHoundOnCompletion,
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
