using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // A relay is only an MA campaign command endpoint. It deliberately never
    // creates a mechanitor tracker, bandwidth, control groups, or mech jobs.
    internal static class MaidnoidMechlinkRelayUtility
    {
        public const string RelayDefName =
            "MaidnoidAdventures_MechlinkRelay";

        private static ThingDef relayDef;

        public static bool HasCommandEndpoint(Map map)
        {
            return HasRealMechanitor(map) || HasPoweredRelay(map);
        }

        public static bool HasAnyCommandEndpoint()
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome == true && HasCommandEndpoint(map))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasRealMechanitor(Map map)
        {
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return false;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                if (colonists[index]?.health?.hediffSet?.HasHediff(
                        HediffDefOf.MechlinkImplant) == true)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasPoweredRelay(Map map)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked)
                || map?.IsPlayerHome != true
                || RelayDef == null)
            {
                return false;
            }

            List<Thing> relays = map.listerThings?.ThingsOfDef(RelayDef);
            if (relays == null)
            {
                return false;
            }

            for (int index = 0; index < relays.Count; index++)
            {
                if (IsOperational(relays[index]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsOperational(Thing relay)
        {
            return relay?.Spawned == true
                && relay.Faction == Faction.OfPlayer
                && relay.Map?.IsPlayerHome == true
                && relay.TryGetComp<CompPowerTrader>()?.PowerOn == true;
        }

        private static ThingDef RelayDef =>
            relayDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(RelayDefName);
    }

    public sealed class PlaceWorker_MaidnoidMechlinkRelay : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(
            BuildableDef checkingDef,
            IntVec3 loc,
            Rot4 rot,
            Map map,
            Thing thingToIgnore = null,
            Thing thing = null)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianCorpsUnlocked))
            {
                return "MaidnoidAdventures_MechlinkRelay_NotUnlocked"
                    .Translate();
            }

            return true;
        }
    }

    public sealed class Building_MaidnoidMechlinkRelay : Building
    {
    }
}
