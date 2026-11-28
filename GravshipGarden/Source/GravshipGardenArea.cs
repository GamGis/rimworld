using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // One scope policy for placement, construction and closed-water bonuses.
    // Reuse the engine's own valid (blue) footprint, not mere connectedness.
    internal static class GravshipGardenArea
    {
        internal static AcceptanceReport AllowsConstruction(IntVec3 cell, Map map)
        {
            if (!HasSubstructure(cell, map))
                return new AcceptanceReport("GG_MustBeOnSubstructure".Translate());
            if (map.roofGrid?.RoofAt(cell)?.isThickRoof == true)
                return new AcceptanceReport("GG_NoGardenUnderThickRoof".Translate());

            var buildings = map.listerBuildings?.allBuildingsColonist;
            if (buildings != null)
                for (int index = 0; index < buildings.Count; index++)
                {
                    var engine = buildings[index] as Building_GravEngine;
                    if (Usable(engine, map) && engine.ValidSubstructureNoRegen.Contains(cell))
                        return true;
                }
            return new AcceptanceReport("GG_MustBeInValidGravshipArea".Translate());
        }

        internal static bool IsManagedWaterBody(WaterBody body)
        {
            Map map = body?.map;
            if (body == null || body.Size <= 0 || body.cells == null
                || body.waterBodyType == WaterBodyType.None || !EligibleCell(body.rootCell, map))
                return false;

            // Newly made single-cell water is initialized before root is added
            // to cells. Other incomplete/rebuilding lists are not eligible yet.
            if (body.cells.Count != body.Size && !(body.Size == 1 && body.cells.Count == 0))
                return false;
            if (body.cells.Count > 0 && !body.cells.Contains(body.rootCell))
                return false;

            var buildings = map.listerBuildings?.allBuildingsColonist;
            if (buildings == null) return false;
            for (int index = 0; index < buildings.Count; index++)
            {
                var engine = buildings[index] as Building_GravEngine;
                if (!Usable(engine, map)) continue;
                HashSet<IntVec3> area = engine.ValidSubstructureNoRegen;
                if (area.Count < body.Size || !area.Contains(body.rootCell)) continue;
                bool contained = true;
                foreach (IntVec3 cell in body.cells)
                {
                    if (!area.Contains(cell) || !EligibleCell(cell, map))
                    {
                        contained = false;
                        break;
                    }
                }
                if (contained) return true;
            }
            return false;
        }

        private static bool Usable(Building_GravEngine engine, Map map)
            => engine != null && engine.Spawned && !engine.Destroyed && engine.Map == map
                && engine.Faction?.IsPlayer == true;

        private static bool EligibleCell(IntVec3 cell, Map map)
            => HasSubstructure(cell, map) && map.roofGrid?.RoofAt(cell)?.isThickRoof != true;

        private static bool HasSubstructure(IntVec3 cell, Map map)
            => ModsConfig.OdysseyActive && map?.terrainGrid != null && cell.InBounds(map)
                && map.terrainGrid.FoundationAt(cell)?.IsSubstructure == true;
    }
}
