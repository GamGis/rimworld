using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // 행성 착륙 시: 중력선 하부구조 위의 물에서 "water emerge" 습격(메카노이드/devourer)이
    // 솟지 않도록 차단한다.
    //
    // [배경]
    //   궤도(우주)에선 PawnsArrivalModeWorker_EmergeFromWater.CanUseWith 가 SurfaceTile/
    //   강·해안 체크로 막아 이 습격이 발동조차 안 한다. 하지만 행성에 착륙하고 자연 강·바다가
    //   30칸 이내에 있으면, Arrive 가 floodFill 로 모으는 WaterBodyCells 에 중력선 정원
    //   물(하부구조 위)까지 휩쓸려 거기서 적이 솟을 이론상 가능성이 있다.
    //
    // [해결]
    //   스폰 칸을 확정하는 TryResolveRaidSpawnCenter 직후, static WaterBodyCells 에서
    //   하부구조(Substructure) 위 칸을 제거한다. 제거 후 자연 물이 원본 임계(50) 미만으로
    //   줄면 이 진입 방식 자체를 취소(__result=false)해 다른 진입 방식으로 넘긴다.
    //   → 이후 Arrive 는 자연 물 칸에서만 스폰하고, 중력선 정원은 성역이 된다.
    //
    //   ※ 부트스트랩은 GravshipGarden.GravshipGardenMod 의 PatchAll() 이 담당.
    [HarmonyPatch(typeof(PawnsArrivalModeWorker_EmergeFromWater),
                  nameof(PawnsArrivalModeWorker_EmergeFromWater.TryResolveRaidSpawnCenter))]
    public static class Patch_NoWaterRaidOnSubstructure
    {
        private const int LargeBodyOfWaterThreshold = 50; // 원본 상수와 동일

        // private static readonly HashSet<IntVec3> WaterBodyCells 에 접근
        private static readonly AccessTools.FieldRef<HashSet<IntVec3>> WaterBodyCellsRef =
            AccessTools.StaticFieldRefAccess<HashSet<IntVec3>>(
                AccessTools.Field(typeof(PawnsArrivalModeWorker_EmergeFromWater), "WaterBodyCells"));

        public static void Postfix(IncidentParms parms, ref bool __result)
        {
            if (!__result)
            {
                return; // 스폰 중심을 못 찾은 경우(이미 false) 손댈 것 없음.
            }

            Map map = parms.target as Map;
            if (map == null)
            {
                return;
            }

            HashSet<IntVec3> cells = WaterBodyCellsRef();
            if (cells == null || cells.Count == 0)
            {
                return;
            }

            // 하부구조(중력선) 위 물 칸을 스폰 후보에서 제외.
            cells.RemoveWhere(delegate (IntVec3 c)
            {
                TerrainDef f = map.terrainGrid.FoundationAt(c);
                return f != null && f.IsSubstructure;
            });

            // 남은 자연 물이 너무 적으면 이 진입 방식을 취소(다른 방식으로 넘김).
            if (cells.Count < LargeBodyOfWaterThreshold)
            {
                cells.Clear();
                __result = false;
            }
        }
    }
}
