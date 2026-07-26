using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 모든 생산선 검증 임무가 같은 지도 조건 판정을 공유한다.
    // 사단별 퀘스트가 각자 전역 스캔을 복제하지 않도록 이 클래스만 환경을 소유한다.
    internal static class MaidnoidProductionEnvironment
    {
        private const string CommsConsoleDefName = "CommsConsole";
        private const string MechGestatorDefName = "MechGestator";

        private static ThingDef commsConsoleDef;
        private static ThingDef mechGestatorDef;

        public static MaidnoidProductionCalibrationState Evaluate(
            string requiredCommanderDefName,
            bool requireComms)
        {
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return MaidnoidProductionCalibrationState.NeedMechanitor;
            }

            bool hasMechanitor = false;
            bool hasComms = !requireComms;
            bool hasGestator = false;
            bool hasCommander = requiredCommanderDefName.NullOrEmpty();

            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map == null || !map.IsPlayerHome)
                {
                    continue;
                }

                bool mapHasMechanitor = HasMechanitor(map);
                bool mapHasComms =
                    !requireComms || HasPoweredBuilding(map, CommsConsoleDef);
                bool mapHasGestator =
                    HasPoweredBuilding(map, MechGestatorDef);
                bool mapHasCommander =
                    requiredCommanderDefName.NullOrEmpty()
                    || HasCommander(map, requiredCommanderDefName);

                if (mapHasMechanitor
                    && mapHasComms
                    && mapHasGestator
                    && mapHasCommander)
                {
                    return MaidnoidProductionCalibrationState.Ready;
                }

                hasMechanitor |= mapHasMechanitor;
                hasComms |= mapHasComms;
                hasGestator |= mapHasGestator;
                hasCommander |= mapHasCommander;
            }

            if (!hasMechanitor)
            {
                return MaidnoidProductionCalibrationState.NeedMechanitor;
            }

            if (!hasCommander)
            {
                return MaidnoidProductionCalibrationState.NeedCommander;
            }

            if (!hasComms)
            {
                return MaidnoidProductionCalibrationState.NeedComms;
            }

            if (!hasGestator)
            {
                return MaidnoidProductionCalibrationState.NeedGestator;
            }

            return MaidnoidProductionCalibrationState.NeedSameMap;
        }

        private static ThingDef CommsConsoleDef =>
            commsConsoleDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    CommsConsoleDefName);

        private static ThingDef MechGestatorDef =>
            mechGestatorDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    MechGestatorDefName);

        private static bool HasMechanitor(Map map)
        {
            List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
            if (colonists == null)
            {
                return false;
            }

            for (int index = 0; index < colonists.Count; index++)
            {
                Pawn pawn = colonists[index];
                if (pawn?.health?.hediffSet?.HasHediff(
                    HediffDefOf.MechlinkImplant) == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasCommander(
            Map map,
            string commanderDefName)
        {
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null)
            {
                return false;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == commanderDefName
                    && !pawn.Dead
                    && !pawn.Downed)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasPoweredBuilding(
            Map map,
            ThingDef buildingDef)
        {
            if (map?.listerThings == null || buildingDef == null)
            {
                return false;
            }

            List<Thing> buildings =
                map.listerThings.ThingsOfDef(buildingDef);
            for (int index = 0; index < buildings.Count; index++)
            {
                CompPowerTrader power =
                    buildings[index]?.TryGetComp<CompPowerTrader>();
                if (power?.PowerOn == true)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
