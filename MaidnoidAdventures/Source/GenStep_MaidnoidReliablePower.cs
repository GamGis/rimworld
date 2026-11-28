using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Vanilla power generation searches only eight cells around each user
    /// for an unroofed solar generator. MA's roofed, fixed-shape outposts can
    /// leave a battery-only network when that search fails.
    /// </summary>
    public sealed class GenStep_MaidnoidReliablePower : GenStep_Power
    {
        private const int MaximumFallbackGenerators = 12;
        private const int MaximumSearchRadius = 40;

        public override void Generate(Map map, GenStepParams parms)
        {
            base.Generate(map, parms);
            if (map == null || ThingDefOf.SolarGenerator == null)
            {
                return;
            }

            var attemptedUsers = new HashSet<Thing>();
            for (int attempt = 0;
                 attempt < MaximumFallbackGenerators;
                 attempt++)
            {
                map.powerNetManager.UpdatePowerNetsAndConnections_First();
                List<Thing> buildings = map.listerThings.ThingsInGroup(
                    ThingRequestGroup.BuildingArtificial);
                bool needsGenerator = false;
                bool placedGenerator = false;
                for (int index = 0; index < buildings.Count; index++)
                {
                    Thing building = buildings[index];
                    CompPowerTrader power =
                        building.TryGetComp<CompPowerTrader>();
                    if (building.Faction == null
                        || building.Faction == Faction.OfPlayer
                        || power == null
                        || power.Props.PowerConsumption <= 0f
                        || HasGenerator(power.PowerNet))
                    {
                        continue;
                    }

                    needsGenerator = true;
                    if (!attemptedUsers.Add(building))
                    {
                        continue;
                    }

                    if (!TryPlaceSolarGenerator(map, building))
                    {
                        continue;
                    }

                    placedGenerator = true;
                    break;
                }

                if (!needsGenerator)
                {
                    return;
                }

                if (!placedGenerator)
                {
                    Log.Warning(
                        "[Maidnoid Adventures] Enemy outpost still has "
                        + "a power user without a connected generator "
                        + "on " + map.Parent + ".");
                    return;
                }

                // Let the vanilla step connect the new source and batteries
                // with its normal conduit/path rules.
                base.Generate(map, parms);
            }

            Log.Warning(
                "[Maidnoid Adventures] Enemy outpost power "
                + "fallback reached its generator limit on "
                + map.Parent + ".");
        }

        private static bool HasGenerator(PowerNet net)
        {
            if (net == null)
            {
                return false;
            }

            for (int index = 0; index < net.powerComps.Count; index++)
            {
                CompPower comp = net.powerComps[index];
                if (comp is CompPowerPlant
                    || comp is CompPowerTrader trader
                        && trader.Props.PowerConsumption < 0f)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryPlaceSolarGenerator(Map map, Thing user)
        {
            IntVec3 center = user.Position;
            ThingDef solar = ThingDefOf.SolarGenerator;
            for (int radius = 2;
                 radius <= MaximumSearchRadius;
                 radius++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    for (int x = -radius; x <= radius; x++)
                    {
                        if (Math.Max(Math.Abs(x), Math.Abs(z))
                            != radius)
                        {
                            continue;
                        }

                        IntVec3 cell = new IntVec3(
                            center.x + x,
                            0,
                            center.z + z);
                        if (!CanPlaceSolar(map, solar, cell))
                        {
                            continue;
                        }

                        Building generator = (Building)GenSpawn.Spawn(
                            ThingMaker.MakeThing(solar),
                            cell,
                            map,
                            Rot4.North);
                        generator.SetFaction(user.Faction);
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool CanPlaceSolar(
            Map map,
            ThingDef solar,
            IntVec3 cell)
        {
            if (!GenConstruct.CanBuildOnTerrain(
                    solar,
                    cell,
                    map,
                    Rot4.North))
            {
                return false;
            }

            foreach (IntVec3 occupied in GenAdj.OccupiedRect(
                         cell,
                         Rot4.North,
                         solar.size))
            {
                if (!occupied.InBounds(map)
                    || !occupied.Standable(map)
                    || occupied.Roofed(map)
                    || occupied.GetFirstBuilding(map) != null
                    || occupied.GetFirstItem(map) != null
                    || occupied.GetFirstPawn(map) != null
                    || occupied.GetTransmitter(map) != null)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
