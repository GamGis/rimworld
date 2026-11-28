using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidOutpostInterior
    {
        // A gravship's reserved area can be larger than the enemy outpost.
        // Prefer a roofed footprint containing the site's own structures,
        // rather than assuming the largest UsedRects entry is the outpost.
        internal static CellRect FindFootprint(
            Map map, Faction faction, bool requireFactionStructure = false)
        {
            List<CellRect> footprints = MapGenerator
                .GetOrGenerateVar<List<CellRect>>("UsedRects");
            CellRect best = CellRect.Empty;
            int bestOwned = -1;
            int bestRoofed = -1;

            foreach (CellRect footprint in footprints)
            {
                if (footprint.Area <= 0
                    || !footprint.CenterCell.InBounds(map))
                {
                    continue;
                }

                int owned = 0;
                int roofed = 0;
                foreach (IntVec3 cell in footprint)
                {
                    if (!cell.InBounds(map))
                    {
                        continue;
                    }

                    if (cell.Roofed(map) && cell.Standable(map))
                    {
                        roofed++;
                    }

                    if (faction != null
                        && cell.GetEdifice(map)?.Faction == faction)
                    {
                        owned++;
                    }
                }

                if (roofed > 0
                    && (owned > bestOwned
                        || (owned == bestOwned && roofed > bestRoofed)))
                {
                    best = footprint;
                    bestOwned = owned;
                    bestRoofed = roofed;
                }
            }

            return requireFactionStructure && bestOwned <= 0
                ? CellRect.Empty
                : best;
        }
    }

    /// <summary>
    /// Keeps fixed chapter salvage inside the generated outpost instead of
    /// scattering it around the map center. Vanilla still owns stack counts,
    /// forbidden state, and the actual item placement.
    /// </summary>
    public class GenStep_MaidnoidOutpostSalvage : GenStep_ScatterThings
    {
        private IntVec3 clusterCenter = IntVec3.Invalid;
        private int remainingInCluster;

        public override void Generate(Map map, GenStepParams parms)
        {
            clusterCenter = IntVec3.Invalid;
            remainingInCluster = 0;
            try
            {
                base.Generate(map, parms);
            }
            finally
            {
                usedSpots.Clear();
                clusterCenter = IntVec3.Invalid;
                remainingInCluster = 0;
            }
        }

        protected override bool TryFindScatterCell(
            Map map, out IntVec3 result)
        {
            CellRect outpost = MaidnoidOutpostInterior.FindFootprint(
                map, map.ParentFaction);

            if (outpost.Area > 0)
            {
                var candidates = new List<IntVec3>();
                foreach (IntVec3 cell in outpost.ContractedBy(2))
                {
                    if (!cell.Roofed(map)
                        || !cell.Standable(map)
                        || !CanScatterAt(cell, map))
                    {
                        continue;
                    }

                    bool occupied = false;
                    foreach (Thing thing in cell.GetThingList(map))
                    {
                        if (thing.def.category == ThingCategory.Building
                            || thing.def.category == ThingCategory.Item
                            || thing.def.category == ThingCategory.Pawn)
                        {
                            occupied = true;
                            break;
                        }
                    }

                    if (!occupied)
                    {
                        candidates.Add(cell);
                    }
                }

                if (remainingInCluster > 0)
                {
                    var nearby = candidates.FindAll(cell =>
                        (cell - clusterCenter).LengthHorizontalSquared <= 25);
                    if (nearby.TryRandomElement(out result))
                    {
                        remainingInCluster--;
                        return true;
                    }
                }

                if (candidates.TryRandomElement(out result))
                {
                    clusterCenter = result;
                    remainingInCluster = clusterSize - 1;
                    return true;
                }
            }

            // A vanilla fallback outpost may have no usable roofed cells.
            // Preserve the reward instead of silently deleting the stack.
            return base.TryFindScatterCell(map, out result);
        }
    }
}
