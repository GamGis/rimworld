using HarmonyLib;
using Verse;

namespace GravshipGarden
{
    // 중력선 기반 구조물 위에 깐 물이 수역으로 인정되지 않는 문제.
    //
    // [증상]
    //   중력선에 물을 깔아도 낚시 구역을 지정할 수 없고 물고기도 없다.
    //   물처럼 보이지만 게임은 그것을 물로 세지 않는다.
    //
    // [원인] `Verse.GridsUtility.GetWaterBodyType` (디컴파일 확인)
    //
    //     if (map.terrainGrid.FoundationAt(c) != null)
    //     {
    //         return map.terrainGrid.BaseTerrainAt(c).waterBodyType;   // <- 기반 위면 "바탕"을 본다
    //     }
    //     if (map.terrainGrid.TerrainAt(c).temporary)
    //     {
    //         return map.terrainGrid.TerrainAtIgnoreTemp(map.cellIndices.CellToIndex(c)).waterBodyType;
    //     }
    //     return map.terrainGrid.TerrainAt(c).waterBodyType;
    //
    //   기반이 있으면 위에 얹은 지형이 아니라 **밑의 기반**을 본다.
    //   기반은 물이 아니므로 결과는 항상 `None` 이고,
    //   `WaterBodyTracker` 는 `None` 인 칸에 수역을 아예 만들지 않는다.
    //
    //   GG-002(지형 경계 페이드)와 같은 뿌리다. 이 엔진은 기반 위 지형을 일관되게
    //   "진짜가 아닌 것"으로 취급한다. GG 정원 타일은 substructure 를 보존하려고
    //   반드시 Foundation 위에 layerable 로 얹히므로 이 조건을 통과할 수가 없다.
    //
    // [해법]
    //   결과가 `None` 이고 기반이 있을 때만, 기반 분기가 없었다면 바닐라가 계산했을 값을
    //   그대로 돌려준다. 값을 새로 만들지 않고 바닐라의 나머지 두 줄을 그대로 따른다.
    //
    //   물 지형만 `waterBodyType` 이 `None` 이 아니므로 이 패치는 물에만 반응한다.
    //   바닥재나 흙 위에서는 아무 일도 일어나지 않는다.
    //
    // [왜 안전한가]
    //   `WaterBodyTracker.Notify_TerrainChanged` 가 이 메서드를 부르므로 물을 까는 즉시
    //   수역이 생기고, 맵을 열 때는 `ConstructBodies` 가 전 셀을 훑으므로
    //   이미 깔려 있던 중력선 물도 다음 로드에서 수역을 얻는다. 세이브 이관 코드가 필요 없다.
    //
    //   기반 위 물이 정식 수역이 되면 낚시 외의 물 판정도 함께 열린다.
    //   물 습격 경로는 `Patch_NoWaterRaidOnSubstructure` 가 이미 막고 있다.
    [HarmonyPatch(typeof(GridsUtility), nameof(GridsUtility.GetWaterBodyType))]
    public static class Patch_GravshipWaterBodyType
    {
        public static void Postfix(IntVec3 c, Map map, ref WaterBodyType __result)
        {
            if (__result != WaterBodyType.None)
            {
                return;
            }

            if (map?.terrainGrid == null || !c.InBounds(map))
            {
                return;
            }

            // 기반이 없으면 바닐라가 이미 위 지형을 봤다. 건드릴 이유가 없다.
            if (map.terrainGrid.FoundationAt(c) == null)
            {
                return;
            }

            TerrainDef top = map.terrainGrid.TerrainAt(c);
            if (top == null)
            {
                return;
            }

            // 바닐라의 임시 지형 분기를 그대로 따른다.
            if (top.temporary)
            {
                top = map.terrainGrid.TerrainAtIgnoreTemp(map.cellIndices.CellToIndex(c));
            }

            if (top == null || top.waterBodyType == WaterBodyType.None)
            {
                return;
            }

            __result = top.waterBodyType;
        }
    }
}
