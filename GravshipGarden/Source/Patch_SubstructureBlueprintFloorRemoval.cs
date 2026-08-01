using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    /// <summary>
    /// 기존 바닥 위에 놓은 하부구조 청사진을 시공 폰이 철거하지 않도록 보호한다.
    ///
    /// 바닐라 건설 흐름은 지형 청사진 아래에 제거 가능한 바닥이 있으면 먼저
    /// RemoveTopLayer를 호출한다. 이 호출 중 TerrainGrid가 지형 유효성을 다시
    /// 검사하는데, 고대 콘크리트 아래의 원지형이 하부구조 요구 조건을 만족하지
    /// 않으면 방금 놓은 청사진까지 파괴한다. 바닥 철거 중 그 청사진 하나에 대한
    /// 재검사만 통과시키며, 배치·자원 운반·작업량·완성 판정은 전부 바닐라에 맡긴다.
    /// </summary>
    internal static class SubstructureBlueprintFloorRemovalScope
    {
        [ThreadStatic]
        private static Map activeMap;

        [ThreadStatic]
        private static IntVec3 activeCell;

        internal struct State
        {
            internal Map previousMap;
            internal IntVec3 previousCell;
            internal bool activated;
        }

        internal static State Enter(Map map, IntVec3 cell, TerrainDef oldTerrain, TerrainDef newTerrain)
        {
            State state = new State
            {
                previousMap = activeMap,
                previousCell = activeCell,
                activated = oldTerrain != null
                    && oldTerrain != newTerrain
                    && oldTerrain.Removable
                    && HasSubstructureBlueprint(map, cell)
            };

            if (state.activated)
            {
                activeMap = map;
                activeCell = cell;
            }

            return state;
        }

        internal static void Exit(State state)
        {
            if (!state.activated)
            {
                return;
            }

            activeMap = state.previousMap;
            activeCell = state.previousCell;
        }

        internal static bool Protects(BuildableDef buildable, IntVec3 cell, Map map, Thing thingToIgnore)
        {
            if (map == null || map != activeMap || cell != activeCell || !(thingToIgnore is Blueprint blueprint))
            {
                return false;
            }

            return buildable is TerrainDef terrain
                && terrain.IsSubstructure
                && blueprint.def.entityDefToBuild == buildable;
        }

        private static bool HasSubstructureBlueprint(Map map, IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }

            var things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Blueprint blueprint
                    && blueprint.def.entityDefToBuild is TerrainDef terrain
                    && terrain.IsSubstructure)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch]
    internal static class Patch_SubstructureBlueprint_TerrainChangedScope
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(TerrainGrid),
                "DoTerrainChangedEffects",
                new[] { typeof(IntVec3), typeof(TerrainDef), typeof(TerrainDef), typeof(TerrainDef) });
        }

        private static void Prefix(
            IntVec3 c,
            TerrainDef oldTerr,
            TerrainDef newTerr,
            Map ___map,
            out SubstructureBlueprintFloorRemovalScope.State __state)
        {
            __state = SubstructureBlueprintFloorRemovalScope.Enter(___map, c, oldTerr, newTerr);
        }

        private static Exception Finalizer(SubstructureBlueprintFloorRemovalScope.State __state, Exception __exception)
        {
            SubstructureBlueprintFloorRemovalScope.Exit(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanBuildOnTerrain),
        typeof(BuildableDef), typeof(IntVec3), typeof(Map), typeof(Rot4), typeof(Thing), typeof(ThingDef))]
    internal static class Patch_SubstructureBlueprint_CanBuildDuringFloorRemoval
    {
        private static void Postfix(BuildableDef entDef, IntVec3 c, Map map, Thing thingToIgnore, ref bool __result)
        {
            if (!__result && SubstructureBlueprintFloorRemovalScope.Protects(entDef, c, map, thingToIgnore))
            {
                __result = true;
            }
        }
    }
}
