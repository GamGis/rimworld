using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // 우리 지형(토양/온천수/기름진 토양/얕은 물)을 "바닥 제거"로 제거 가능하게.
    //
    // [원인]
    //   TerrainDef.Removable getter 는 layerable 을 그대로 반환한다(Removable => layerable).
    //   자연 흙 위 하부구조 보호를 위해 layerable 을 뺐으므로 Removable=false 가 되고,
    //   TerrainGrid.CanRemoveTopLayerAt 의 (topGrid.Removable && underGrid != null) 조건이
    //   항상 false → Designator_RemoveFloor.CanDesignateCell 이 "제거 불가"로 막는다.
    //
    // [해결]
    //   CanRemoveTopLayerAt 에 Postfix. 우리 흙이고 underGrid 가 채워져 있으면(= 하부구조
    //   위에 깐 흙. SetTerrain Postfix 가 Sand 로 채워둔 상태) 제거를 허용한다.
    //   실제 제거(RemoveTopLayer)는 under != null 이면 top=under 로 내리며 정상 동작하고,
    //   foundation 이 남아 TerrainAt 이 하부구조를 반환 → 흙만 사라지고 하부구조가 드러난다.
    //
    //   ※ underGrid == null 인 칸(자연 토양 등)은 제외: 자연 Soil 과 구분이 안 되고,
    //     RemoveTopLayer 도 under == null 이면 아무것도 안 하므로 헛도는 designation 을 막는다.
    //   ※ 부트스트랩은 GravshipGarden.GravshipGardenMod 의 PatchAll() 이 담당.
    [HarmonyPatch(typeof(TerrainGrid), nameof(TerrainGrid.CanRemoveTopLayerAt))]
    public static class Patch_GravshipRemovableSoil
    {
        public static void Postfix(TerrainGrid __instance, IntVec3 c, ref bool __result)
        {
            if (__result)
            {
                return; // 이미 제거 가능하면 그대로 둔다.
            }

            TerrainDef top = __instance.TopTerrainAt(c);
            if (top != null
                && Patch_GravshipSoilUnderGrid.OurTerrains.Contains(top.defName)
                && __instance.UnderTerrainAt(c) != null)
            {
                __result = true;
            }
        }
    }

    // 수동 "바닥 제거"는 계속 허용한다. 다만 바닐라 건설 작업은 제거 가능한
    // 기존 바닥이 있으면 새 지형 청사진의 종류와 무관하게 먼저 걷어낸다.
    // SoilRich는 Soil 위에서만 시공 가능하므로 이 교체에서는 자동 철거만 생략한다.
    [HarmonyPatch]
    internal static class Patch_GravshipRichSoilUpgrade
    {
        internal static bool KeepsExistingSoil(Blueprint blue)
        {
            if (blue?.def?.entityDefToBuild != TerrainDefOf.SoilRich || !blue.Spawned)
            {
                return false;
            }

            Map map = blue.Map;
            IntVec3 cell = blue.Position;
            TerrainGrid grid = map?.terrainGrid;
            return grid != null && cell.InBounds(map)
                && grid.TopTerrainAt(cell) == TerrainDefOf.Soil
                && grid.UnderTerrainAt(cell) != null
                && (grid.FoundationAt(cell)?.IsSubstructure ?? false);
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WorkGiver_ConstructDeliverResources),
                "ShouldRemoveExistingFloorFirst", new[] { typeof(Pawn), typeof(Blueprint) });
        }

        private static bool Prefix(Blueprint blue, ref bool __result)
        {
            if (!KeepsExistingSoil(blue))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    // 저장 직전 이미 배정된 바닐라 자동 철거 작업도 한 칸의 토양을 지키도록 한다.
    // ignoreDesignations=false인 플레이어의 수동 "바닥 제거"는 절대 건너뛰지 않는다.
    [HarmonyPatch]
    internal static class Patch_GravshipRichSoilUpgradeInFlightRemoval
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(JobDriver_RemoveFloor), "DoEffect",
                new[] { typeof(IntVec3) });
        }

        private static bool Prefix(JobDriver_RemoveFloor __instance, IntVec3 c)
        {
            if (__instance.job?.ignoreDesignations != true)
            {
                return true;
            }

            Map map = __instance.pawn?.Map;
            if (map == null || !c.InBounds(map))
            {
                return true;
            }

            var blueprints = map.blueprintGrid[c];
            if (blueprints == null)
            {
                return true;
            }

            foreach (Blueprint blueprint in blueprints)
            {
                if (Patch_GravshipRichSoilUpgrade.KeepsExistingSoil(blueprint))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
