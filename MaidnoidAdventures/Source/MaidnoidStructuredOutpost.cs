using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.BaseGen;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MaidnoidAdventures
{
    public enum MaidnoidOutpostLayoutStyle
    {
        Relay,
        Depot,
        Archive,
        JointStronghold
    }

    public enum MaidnoidOutpostDoctrine
    {
        Unica,
        Shenlong,
        Contested,
        Joint
    }

    public sealed class MaidnoidOutpostLayoutDef : Def
    {
        public int width = 29;
        public int height = 23;
        public MaidnoidOutpostLayoutStyle style;
        public MaidnoidOutpostDoctrine doctrine;
        public int turretCount = 2;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (width < 21 || height < 19)
            {
                yield return defName
                    + " must be at least 21x19 for a navigable outpost.";
            }

            if (width > 80 || height > 80)
            {
                yield return defName
                    + " exceeds the supported 80x80 outpost footprint.";
            }

            if (turretCount < 0 || turretCount > 12)
            {
                yield return defName
                    + " turretCount must be between 0 and 12.";
            }
        }
    }

    /// <summary>
    /// A fixed-shape alternative to the vanilla settlement resolver. Layout data
    /// remains in MA defs; Ratkin Underground is only the design inspiration and
    /// is never a runtime dependency.
    /// </summary>
    public class GenStep_MaidnoidStructuredOutpost : GenStep_Outpost
    {
        public MaidnoidOutpostLayoutDef layoutDef;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (layoutDef == null
                || !MaidnoidStructuredOutpostGenerator.TryGenerate(
                    this,
                    layoutDef,
                    map,
                    parms))
            {
                // A missing/invalid layout must never prevent a campaign map
                // from loading. Fall back to the vanilla outpost generator.
                base.Generate(map, parms);
            }
        }
    }

    internal static class MaidnoidStructuredOutpostGenerator
    {
        private const string UsedRectsKey = "UsedRects";
        private static ThingDef BarricadeDef =>
            DefDatabase<ThingDef>.GetNamedSilentFail("Barricade");
        private static ThingDef MiniTurretDef =>
            DefDatabase<ThingDef>.GetNamedSilentFail("Turret_MiniTurret");

        internal static bool TryGenerate(
            GenStep_MaidnoidStructuredOutpost step,
            MaidnoidOutpostLayoutDef layout,
            Map map,
            GenStepParams parms)
        {
            if (map == null
                || layout == null
                || ThingDefOf.Wall == null
                || ThingDefOf.Door == null)
            {
                return false;
            }

            List<CellRect> usedRects =
                MapGenerator.GetOrGenerateVar<List<CellRect>>(
                    UsedRectsKey);
            if (!TryFindRect(map, layout, usedRects, out CellRect rect))
            {
                Log.Warning(
                    "[Maidnoid Adventures] Could not place structured "
                    + "outpost "
                    + layout.defName
                    + "; using the vanilla outpost layout.");
                return false;
            }

            Faction faction = ResolveFaction(step, map);
            if (faction == null)
            {
                return false;
            }

            try
            {
                BuildLayout(map, rect, faction, layout);
                EnsureReachable(map, rect, faction);
                SpawnDefenders(
                    step,
                    map,
                    rect,
                    faction,
                    layout,
                    parms);
                SpawnLoot(step, map, rect, faction, parms);
                usedRects.Add(rect);

                if (step.unfogged)
                {
                    foreach (IntVec3 cell in rect)
                    {
                        MapGenerator.rootsToUnfog.Add(cell);
                    }
                }

                return true;
            }
            catch (Exception exception)
            {
                // Do not run a second generator over a partially built base.
                // The map remains playable and the exception is visible for QA.
                Log.Error(
                    "[Maidnoid Adventures] Structured outpost generation "
                    + "failed after placement began for "
                    + layout.defName
                    + ": "
                    + exception);
                usedRects.AddDistinct(rect);
                return true;
            }
        }

        private static bool TryFindRect(
            Map map,
            MaidnoidOutpostLayoutDef layout,
            List<CellRect> usedRects,
            out CellRect rect)
        {
            IntVec2 size = new IntVec2(layout.width, layout.height);
            return MapGenUtility.TryGetClosestClearRectTo(
                    out rect,
                    size,
                    map.Center,
                    candidate => IsValidRect(
                        candidate,
                        map,
                        usedRects),
                    mapBorderPadding: 10)
                || MapGenUtility.TryGetRandomClearRect(
                    layout.width,
                    layout.height,
                    out rect,
                    -1,
                    -1,
                    candidate => IsValidRect(
                        candidate,
                        map,
                        usedRects));
        }

        private static bool IsValidRect(
            CellRect rect,
            Map map,
            List<CellRect> usedRects)
        {
            if (!rect.FullyContainedWithin(
                    map.BoundsRect().ContractedBy(10))
                || usedRects.Any(used => used.Overlaps(rect)))
            {
                return false;
            }

            int waterCells = 0;
            foreach (IntVec3 cell in rect)
            {
                if (cell.GetTerrain(map).IsWater)
                {
                    waterCells++;
                }
            }

            return waterCells <= Mathf.CeilToInt(rect.Area * 0.1f);
        }

        private static Faction ResolveFaction(
            GenStep_MaidnoidStructuredOutpost step,
            Map map)
        {
            if (step.overrideFaction != null)
            {
                return step.overrideFaction;
            }

            if (map.ParentFaction != null
                && map.ParentFaction != Faction.OfPlayer)
            {
                return map.ParentFaction;
            }

            return Find.FactionManager.RandomEnemyFaction();
        }

        private static void BuildLayout(
            Map map,
            CellRect rect,
            Faction faction,
            MaidnoidOutpostLayoutDef layout)
        {
            switch (layout.doctrine)
            {
                case MaidnoidOutpostDoctrine.Shenlong:
                    if (layout.style == MaidnoidOutpostLayoutStyle.Relay)
                    {
                        BuildShenlongRelay(map, rect, faction);
                    }
                    else
                    {
                        BuildShenlongDepot(map, rect, faction);
                    }
                    break;
                case MaidnoidOutpostDoctrine.Contested:
                    BuildContestedArchive(map, rect, faction);
                    break;
                case MaidnoidOutpostDoctrine.Joint:
                    BuildJointStronghold(map, rect, faction);
                    break;
                default:
                    if (layout.style == MaidnoidOutpostLayoutStyle.Archive)
                    {
                        BuildArchive(map, rect, faction);
                    }
                    else if (layout.style == MaidnoidOutpostLayoutStyle.Depot)
                    {
                        BuildDepot(map, rect, faction);
                    }
                    else
                    {
                        BuildRelay(map, rect, faction);
                    }
                    break;
            }

            PlaceTurrets(map, rect, faction, layout.turretCount);
        }

        private static void BuildRelay(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect shell = rect.ContractedBy(4);
            BuildShell(
                map,
                shell,
                faction,
                DoorAt(shell, Rot4.South),
                DoorAt(shell, Rot4.North));

            int commandWidth = Math.Max(9, shell.Width - 10);
            CellRect command = new CellRect(
                shell.CenterCell.x - commandWidth / 2,
                shell.maxZ - 6,
                commandWidth,
                5);
            BuildShell(
                map,
                command,
                faction,
                DoorAt(command, Rot4.South));

            BuildDefenseLine(
                map,
                faction,
                new IntVec3(shell.minX + 1, 0, shell.minZ - 3),
                new IntVec3(shell.maxX - 1, 0, shell.minZ - 3),
                shell.CenterCell.x);
        }

        private static void BuildDepot(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect shell = rect.ContractedBy(3);
            BuildShell(
                map,
                shell,
                faction,
                DoorAt(shell, Rot4.South),
                DoorAt(shell, Rot4.North),
                DoorAt(shell, Rot4.East),
                DoorAt(shell, Rot4.West));

            int wingWidth = Math.Max(7, (shell.Width - 7) / 2);
            CellRect left = new CellRect(
                shell.minX + 2,
                shell.minZ + 3,
                wingWidth,
                shell.Height - 6);
            CellRect right = new CellRect(
                shell.maxX - wingWidth - 1,
                shell.minZ + 3,
                wingWidth,
                shell.Height - 6);
            BuildShell(
                map,
                left,
                faction,
                DoorAt(left, Rot4.East));
            BuildShell(
                map,
                right,
                faction,
                DoorAt(right, Rot4.West));

            FurnishDepotWing(map, left, faction);
            FurnishDepotWing(map, right, faction);

            BuildDefenseLine(
                map,
                faction,
                new IntVec3(shell.minX + 2, 0, shell.minZ - 2),
                new IntVec3(shell.maxX - 2, 0, shell.minZ - 2),
                shell.CenterCell.x);
        }

        private static void FurnishDepotWing(
            Map map,
            CellRect wing,
            Faction faction)
        {
            ThingDef shelf = DefDatabase<ThingDef>
                .GetNamedSilentFail("Shelf");
            if (shelf == null)
            {
                return;
            }

            // Two short rack rows per side leave the center and the wing door
            // clear for combat, hauling, and later mission objectives.
            int[] rows = { wing.minZ + 3, wing.CenterCell.z,
                wing.maxZ - 3 };
            foreach (int z in rows)
            {
                SpawnBuilding(
                    map,
                    new IntVec3(wing.minX + 2, 0, z),
                    shelf,
                    faction,
                    Rot4.North);
                SpawnBuilding(
                    map,
                    new IntVec3(wing.maxX - 3, 0, z),
                    shelf,
                    faction,
                    Rot4.North);
            }
        }

        private static void BuildShenlongRelay(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect usable = rect.ContractedBy(3);
            const int laneWidth = 5;
            int wingWidth = Math.Max(
                7,
                (usable.Width - laneWidth - 2) / 2);
            CellRect left = new CellRect(
                usable.minX,
                usable.minZ + 2,
                wingWidth,
                usable.Height - 4);
            CellRect right = new CellRect(
                usable.maxX - wingWidth + 1,
                usable.minZ + 2,
                wingWidth,
                usable.Height - 4);

            // Shenlong sites keep a straight, open transit lane between two
            // hangars. Their defense is about firing through a route, not
            // sealing every asset behind another room.
            BuildShell(
                map,
                left,
                faction,
                DoorAt(left, Rot4.East),
                DoorAt(left, Rot4.South));
            BuildShell(
                map,
                right,
                faction,
                DoorAt(right, Rot4.West),
                DoorAt(right, Rot4.South));
            PaveLane(
                map,
                new CellRect(
                    left.maxX + 1,
                    usable.minZ,
                    right.minX - left.maxX - 1,
                    usable.Height));
            BuildStaggeredDefense(map, faction, usable);
        }

        private static void BuildShenlongDepot(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect usable = rect.ContractedBy(3);
            const int laneWidth = 7;
            int wingWidth = Math.Max(
                8,
                (usable.Width - laneWidth - 2) / 2);
            CellRect left = new CellRect(
                usable.minX,
                usable.minZ + 1,
                wingWidth,
                usable.Height - 3);
            CellRect right = new CellRect(
                usable.maxX - wingWidth + 1,
                usable.minZ + 1,
                wingWidth,
                usable.Height - 3);

            BuildShell(
                map,
                left,
                faction,
                DoorAt(left, Rot4.East),
                DoorAt(left, Rot4.South),
                DoorAt(left, Rot4.North));
            BuildShell(
                map,
                right,
                faction,
                DoorAt(right, Rot4.West),
                DoorAt(right, Rot4.South),
                DoorAt(right, Rot4.North));

            CellRect route = new CellRect(
                left.maxX + 1,
                usable.minZ,
                right.minX - left.maxX - 1,
                usable.Height);
            PaveLane(map, route);

            CellRect control = new CellRect(
                route.CenterCell.x - 5,
                usable.maxZ - 7,
                11,
                6);
            BuildShell(
                map,
                control,
                faction,
                DoorAt(control, Rot4.South));
            BuildStaggeredDefense(map, faction, usable);
        }

        private static void BuildContestedArchive(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect shell = rect.ContractedBy(2);
            BuildShell(
                map,
                shell,
                faction,
                DoorAt(shell, Rot4.South),
                DoorAt(shell, Rot4.North));

            const int separation = 7;
            int halfWidth = (shell.Width - separation - 4) / 2;
            CellRect unicaBlock = new CellRect(
                shell.minX + 2,
                shell.minZ + 3,
                halfWidth,
                shell.Height - 6);
            CellRect shenlongHangar = new CellRect(
                shell.maxX - halfWidth - 1,
                shell.minZ + 3,
                halfWidth,
                shell.Height - 6);

            // The old archive was never truly shared: Unica nested the
            // records in a sealed block, while Shenlong retained a through
            // route for rapid removal.
            BuildShell(
                map,
                unicaBlock,
                faction,
                DoorAt(unicaBlock, Rot4.East));
            CellRect sealedRecords = unicaBlock.ContractedBy(3);
            BuildShell(
                map,
                sealedRecords,
                faction,
                DoorAt(sealedRecords, Rot4.East));

            BuildShell(
                map,
                shenlongHangar,
                faction,
                DoorAt(shenlongHangar, Rot4.West),
                DoorAt(shenlongHangar, Rot4.South),
                DoorAt(shenlongHangar, Rot4.North));

            CellRect disputedLane = new CellRect(
                unicaBlock.maxX + 1,
                shell.minZ + 1,
                shenlongHangar.minX - unicaBlock.maxX - 1,
                shell.Height - 2);
            PaveLane(map, disputedLane);
            BuildDefenseLine(
                map,
                faction,
                new IntVec3(shell.minX + 2, 0, shell.minZ - 2),
                new IntVec3(shell.maxX - 2, 0, shell.minZ - 2),
                shell.CenterCell.x);
        }

        private static void BuildArchive(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect shell = rect.ContractedBy(2);
            BuildShell(
                map,
                shell,
                faction,
                DoorAt(shell, Rot4.South),
                DoorAt(shell, Rot4.North));

            CellRect vault = CenteredRect(shell.CenterCell, 13, 9);
            BuildShell(
                map,
                vault,
                faction,
                DoorAt(vault, Rot4.South),
                DoorAt(vault, Rot4.North));

            int sideWidth = Math.Max(7, (shell.Width - vault.Width - 10) / 2);
            CellRect left = new CellRect(
                shell.minX + 2,
                shell.CenterCell.z - 6,
                sideWidth,
                13);
            CellRect right = new CellRect(
                shell.maxX - sideWidth - 1,
                shell.CenterCell.z - 6,
                sideWidth,
                13);
            BuildShell(
                map,
                left,
                faction,
                DoorAt(left, Rot4.East));
            BuildShell(
                map,
                right,
                faction,
                DoorAt(right, Rot4.West));

            BuildDefenseLine(
                map,
                faction,
                new IntVec3(shell.minX + 2, 0, shell.minZ - 2),
                new IntVec3(shell.maxX - 2, 0, shell.minZ - 2),
                shell.CenterCell.x);
        }

        private static void BuildJointStronghold(
            Map map,
            CellRect rect,
            Faction faction)
        {
            CellRect inner = rect.ContractedBy(3);
            int corridorWidth = 7;
            int wingWidth = (inner.Width - corridorWidth - 2) / 2;
            CellRect left = new CellRect(
                inner.minX,
                inner.minZ + 2,
                wingWidth,
                inner.Height - 2);
            CellRect right = new CellRect(
                inner.maxX - wingWidth + 1,
                inner.minZ + 2,
                wingWidth,
                inner.Height - 2);
            BuildShell(
                map,
                left,
                faction,
                DoorAt(left, Rot4.East),
                DoorAt(left, Rot4.South));
            BuildShell(
                map,
                right,
                faction,
                DoorAt(right, Rot4.West),
                DoorAt(right, Rot4.South));

            CellRect command = new CellRect(
                left.maxX + 2,
                inner.maxZ - 10,
                corridorWidth,
                9);
            BuildShell(
                map,
                command,
                faction,
                DoorAt(command, Rot4.South));

            CellRect leftVault = new CellRect(
                left.minX + 3,
                left.maxZ - 9,
                left.Width - 6,
                7);
            BuildShell(
                map,
                leftVault,
                faction,
                DoorAt(leftVault, Rot4.South));

            CellRect leftIntake = new CellRect(
                left.minX + 3,
                left.minZ + 3,
                left.Width - 6,
                7);
            BuildShell(
                map,
                leftIntake,
                faction,
                DoorAt(leftIntake, Rot4.North));

            CellRect shenlongRoute = new CellRect(
                right.minX + 3,
                right.minZ + 1,
                right.Width - 6,
                right.Height - 2);
            PaveLane(map, shenlongRoute);

            BuildDefenseLine(
                map,
                faction,
                new IntVec3(inner.minX, 0, inner.minZ - 2),
                new IntVec3(inner.maxX, 0, inner.minZ - 2),
                inner.CenterCell.x);
        }

        private static void PaveLane(Map map, CellRect lane)
        {
            TerrainDef paved = DefDatabase<TerrainDef>.GetNamedSilentFail(
                    "PavedTile")
                ?? TerrainDefOf.Concrete;
            foreach (IntVec3 cell in lane)
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }

                TerrainDef current = cell.GetTerrain(map);
                map.terrainGrid.SetTerrain(
                    cell,
                    current.IsWater ? TerrainDefOf.Bridge : paved);
            }
        }

        private static void BuildStaggeredDefense(
            Map map,
            Faction faction,
            CellRect rect)
        {
            if (BarricadeDef == null)
            {
                return;
            }

            int z = rect.minZ - 2;
            int quarter = Math.Max(3, rect.Width / 4);
            for (int x = rect.minX; x <= rect.maxX; x++)
            {
                bool leftBank = x < rect.minX + quarter
                    && (x - rect.minX) % 2 == 0;
                bool rightBank = x > rect.maxX - quarter
                    && (rect.maxX - x) % 2 == 0;
                if (!leftBank && !rightBank)
                {
                    continue;
                }

                SpawnBuilding(
                    map,
                    new IntVec3(x, 0, z + (leftBank ? 0 : 2)),
                    BarricadeDef,
                    faction,
                    Rot4.North);
            }
        }

        private static CellRect CenteredRect(
            IntVec3 center,
            int width,
            int height)
        {
            return new CellRect(
                center.x - width / 2,
                center.z - height / 2,
                width,
                height);
        }

        private static IntVec3 DoorAt(CellRect rect, Rot4 side)
        {
            if (side == Rot4.North)
            {
                return new IntVec3(rect.CenterCell.x, 0, rect.maxZ);
            }

            if (side == Rot4.South)
            {
                return new IntVec3(rect.CenterCell.x, 0, rect.minZ);
            }

            if (side == Rot4.East)
            {
                return new IntVec3(rect.maxX, 0, rect.CenterCell.z);
            }

            return new IntVec3(rect.minX, 0, rect.CenterCell.z);
        }

        private static void BuildShell(
            Map map,
            CellRect rect,
            Faction faction,
            params IntVec3[] doors)
        {
            HashSet<IntVec3> doorCells = new HashSet<IntVec3>(doors);
            foreach (IntVec3 cell in rect)
            {
                SetFloor(map, cell);
                bool perimeter = cell.x == rect.minX
                    || cell.x == rect.maxX
                    || cell.z == rect.minZ
                    || cell.z == rect.maxZ;
                if (perimeter)
                {
                    SpawnBuilding(
                        map,
                        cell,
                        doorCells.Contains(cell)
                            ? ThingDefOf.Door
                            : ThingDefOf.Wall,
                        faction,
                        cell.x == rect.minX || cell.x == rect.maxX
                            ? Rot4.North
                            : Rot4.East);
                }

                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }
        }

        private static void BuildDefenseLine(
            Map map,
            Faction faction,
            IntVec3 start,
            IntVec3 end,
            int gateX)
        {
            if (BarricadeDef == null)
            {
                return;
            }

            for (int x = start.x; x <= end.x; x++)
            {
                if (Math.Abs(x - gateX) <= 1)
                {
                    continue;
                }

                IntVec3 cell = new IntVec3(x, 0, start.z);
                SpawnBuilding(
                    map,
                    cell,
                    BarricadeDef,
                    faction,
                    Rot4.North);
            }
        }

        private static void PlaceTurrets(
            Map map,
            CellRect rect,
            Faction faction,
            int count)
        {
            if (MiniTurretDef == null || count <= 0)
            {
                return;
            }

            // Keep turrets one tile inside the reserved footprint but outside
            // every profile's outer wall (the archive shell is contracted by 2).
            CellRect inner = rect.ContractedBy(1);
            var candidates = new List<IntVec3>
            {
                new IntVec3(inner.minX, 0, inner.minZ),
                new IntVec3(inner.maxX, 0, inner.minZ),
                new IntVec3(inner.minX, 0, inner.maxZ),
                new IntVec3(inner.maxX, 0, inner.maxZ),
                new IntVec3(inner.CenterCell.x - 4, 0, inner.minZ),
                new IntVec3(inner.CenterCell.x + 4, 0, inner.minZ),
                new IntVec3(inner.minX, 0, inner.CenterCell.z),
                new IntVec3(inner.maxX, 0, inner.CenterCell.z),
                new IntVec3(inner.CenterCell.x - 4, 0, inner.maxZ),
                new IntVec3(inner.CenterCell.x + 4, 0, inner.maxZ)
            };

            for (int index = 0;
                 index < count && index < candidates.Count;
                 index++)
            {
                SpawnBuilding(
                    map,
                    candidates[index],
                    MiniTurretDef,
                    faction,
                    Rot4.South);
            }
        }

        private static void SetFloor(Map map, IntVec3 cell)
        {
            if (!cell.InBounds(map))
            {
                return;
            }

            TerrainDef terrain = cell.GetTerrain(map);
            map.terrainGrid.SetTerrain(
                cell,
                terrain.IsWater
                    ? TerrainDefOf.Bridge
                    : TerrainDefOf.Concrete);
        }

        private static void SpawnBuilding(
            Map map,
            IntVec3 cell,
            ThingDef def,
            Faction faction,
            Rot4 rotation)
        {
            if (def == null || !cell.InBounds(map))
            {
                return;
            }

            SetFloor(map, cell);
            Thing existing = cell.GetEdifice(map);
            if (existing != null)
            {
                existing.Destroy(DestroyMode.Vanish);
            }

            ThingDef stuff = def.MadeFromStuff
                ? ThingDefOf.Steel
                : null;
            Thing thing = ThingMaker.MakeThing(def, stuff);
            GenSpawn.Spawn(
                thing,
                cell,
                map,
                rotation,
                WipeMode.VanishOrMoveAside);
            if (thing.def.CanHaveFaction)
            {
                thing.SetFaction(faction);
            }
        }

        private static void SpawnDefenders(
            GenStep_MaidnoidStructuredOutpost step,
            Map map,
            CellRect rect,
            Faction faction,
            MaidnoidOutpostLayoutDef layout,
            GenStepParams parms)
        {
            if (step.settlementDontGeneratePawns)
            {
                return;
            }

            float points = parms.sitePart?.parms?.threatPoints
                ?? step.defaultPawnGroupPointsRange.RandomInRange;
            var groupParms = new PawnGroupMakerParms
            {
                tile = map.Tile,
                faction = faction,
                points = points,
                inhabitants = true,
                seed = parms.sitePart?.parms == null
                    ? null
                    : OutpostSitePartUtility.GetPawnGroupMakerSeed(
                        parms.sitePart.parms),
                groupKind = step.pawnGroupKindDef
                    ?? PawnGroupKindDefOf.Settlement
            };

            List<Pawn> defenders =
                PawnGroupMakerUtility.GeneratePawns(groupParms).ToList();
            if (defenders.Count == 0)
            {
                return;
            }

            List<IntVec3> defenseAnchors = GetDefenseAnchors(
                map,
                rect,
                layout);
            CellRect spawnRect = rect.ContractedBy(2);
            var spawned = new List<Pawn>(defenders.Count);
            for (int index = 0; index < defenders.Count; index++)
            {
                Pawn pawn = defenders[index];
                if (!CellFinder.TryFindRandomCellInsideWith(
                        spawnRect,
                        cell => cell.Standable(map)
                            && cell.GetFirstPawn(map) == null,
                        out IntVec3 spawnCell))
                {
                    spawnCell = rect.CenterCell;
                }

                GenSpawn.Spawn(
                    pawn,
                    spawnCell,
                    map,
                    Rot4.Random,
                    WipeMode.VanishOrMoveAside);
                spawned.Add(pawn);
            }

            LordMaker.MakeNewLord(
                faction,
                new LordJob_MaidnoidStructuredDefense(
                    faction,
                    defenseAnchors,
                    25000,
                    step.attackWhenPlayerBecameEnemy),
                map,
                spawned);
        }

        private static List<IntVec3> GetDefenseAnchors(
            Map map,
            CellRect rect,
            MaidnoidOutpostLayoutDef layout)
        {
            var preferred = new List<IntVec3>();
            switch (layout.doctrine)
            {
                case MaidnoidOutpostDoctrine.Shenlong:
                    preferred.Add(new IntVec3(
                        rect.minX + 8,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.maxX - 8,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.CenterCell.x,
                        0,
                        rect.maxZ - 7));
                    break;
                case MaidnoidOutpostDoctrine.Contested:
                    preferred.Add(new IntVec3(
                        rect.minX + 10,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.maxX - 10,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.CenterCell.x,
                        0,
                        rect.minZ + 6));
                    break;
                case MaidnoidOutpostDoctrine.Joint:
                    preferred.Add(new IntVec3(
                        rect.minX + 12,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.maxX - 12,
                        0,
                        rect.CenterCell.z));
                    preferred.Add(new IntVec3(
                        rect.CenterCell.x,
                        0,
                        rect.maxZ - 8));
                    break;
                default:
                    if (layout.style == MaidnoidOutpostLayoutStyle.Relay)
                    {
                        preferred.Add(new IntVec3(
                            rect.CenterCell.x,
                            0,
                            rect.minZ + 6));
                        preferred.Add(new IntVec3(
                            rect.CenterCell.x,
                            0,
                            rect.maxZ - 7));
                    }
                    else
                    {
                        preferred.Add(new IntVec3(
                            rect.minX + 9,
                            0,
                            rect.CenterCell.z));
                        preferred.Add(new IntVec3(
                            rect.maxX - 9,
                            0,
                            rect.CenterCell.z));
                        preferred.Add(new IntVec3(
                            rect.CenterCell.x,
                            0,
                            rect.maxZ - 6));
                    }

                    break;
            }

            var resolved = new List<IntVec3>(preferred.Count);
            for (int index = 0; index < preferred.Count; index++)
            {
                IntVec3 anchor = ResolveDefenseAnchor(
                    map,
                    rect,
                    preferred[index]);
                if (anchor.IsValid && !resolved.Contains(anchor))
                {
                    resolved.Add(anchor);
                }
            }

            if (resolved.Count == 0)
            {
                resolved.Add(ResolveDefenseAnchor(
                    map,
                    rect,
                    rect.CenterCell));
            }

            return resolved;
        }

        private static IntVec3 ResolveDefenseAnchor(
            Map map,
            CellRect rect,
            IntVec3 preferred)
        {
            if (rect.Contains(preferred)
                && preferred.InBounds(map)
                && preferred.Standable(map))
            {
                return preferred;
            }

            if (CellFinder.TryFindRandomCellNear(
                    preferred,
                    map,
                    6,
                    cell => rect.Contains(cell)
                        && cell.Standable(map),
                    out IntVec3 found))
            {
                return found;
            }

            return rect.CenterCell;
        }

        private static void EnsureReachable(
            Map map,
            CellRect rect,
            Faction faction)
        {
            var resolveParams = new ResolveParams
            {
                rect = rect.ContractedBy(1),
                faction = faction
            };
            BaseGen.globalSettings.map = map;
            BaseGen.symbolStack.Push(
                "ensureCanReachMapEdge",
                resolveParams);
            BaseGen.Generate();
        }

        private static void SpawnLoot(
            GenStep_MaidnoidStructuredOutpost step,
            Map map,
            CellRect rect,
            Faction faction,
            GenStepParams parms)
        {
            if (!step.generateLoot)
            {
                return;
            }

            float marketValue = parms.sitePart?.parms?.lootMarketValue
                ?? 0f;
            if (marketValue <= 0f)
            {
                return;
            }

            MapGenUtility.GenerateLoot(
                map,
                rect.ContractedBy(4),
                ThingSetMakerDefOf.MapGen_DefaultStockpile,
                new FloatRange(marketValue, marketValue),
                faction: faction,
                requiresRoof: true);
        }
    }
}
