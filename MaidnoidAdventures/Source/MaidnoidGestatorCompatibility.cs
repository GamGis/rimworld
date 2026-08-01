using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 생산선 임무가 인정하는 배양기 역할을 한곳에서 관리한다.
    /// 선택 모드의 Def가 없으면 조용히 건너뛰며, 매 판정마다 DefDatabase를
    /// 다시 조회하거나 지도 전체 건물을 훑지 않는다.
    /// </summary>
    internal static class MaidnoidGestatorCompatibility
    {
        private static readonly string[] SmallGestatorDefNames =
        {
            "MechGestator",
            // Biotech for Gravship (als.biotechgravship)
            "BfG_MechGestator"
        };

        private static readonly string[] LargeGestatorDefNames =
        {
            "LargeMechGestator",
            // Biotech for Gravship (als.biotechgravship)
            "BfG_LargeMechGestator"
        };

        private static List<ThingDef> smallGestatorDefs;
        private static List<ThingDef> largeGestatorDefs;

        internal static bool HasPoweredSmallGestator(Map map)
        {
            return HasPoweredBuilding(
                map,
                ResolveDefs(
                    ref smallGestatorDefs,
                    SmallGestatorDefNames));
        }

        internal static bool HasPoweredLargeGestator(Map map)
        {
            return HasPoweredBuilding(
                map,
                ResolveDefs(
                    ref largeGestatorDefs,
                    LargeGestatorDefNames));
        }

        private static List<ThingDef> ResolveDefs(
            ref List<ThingDef> cache,
            string[] defNames)
        {
            if (cache != null)
            {
                return cache;
            }

            cache = new List<ThingDef>(defNames.Length);
            for (int index = 0; index < defNames.Length; index++)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(
                    defNames[index]);
                if (def != null && !cache.Contains(def))
                {
                    cache.Add(def);
                }
            }

            return cache;
        }

        private static bool HasPoweredBuilding(
            Map map,
            List<ThingDef> acceptedDefs)
        {
            if (map?.listerThings == null || acceptedDefs == null)
            {
                return false;
            }

            for (int defIndex = 0;
                defIndex < acceptedDefs.Count;
                defIndex++)
            {
                List<Thing> buildings =
                    map.listerThings.ThingsOfDef(acceptedDefs[defIndex]);
                for (int buildingIndex = 0;
                    buildingIndex < buildings.Count;
                    buildingIndex++)
                {
                    if (buildings[buildingIndex]
                            ?.TryGetComp<CompPowerTrader>()
                            ?.PowerOn == true)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
