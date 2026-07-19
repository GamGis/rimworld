using RimWorld;
using UnityEngine;
using Verse;

namespace GravshipGarden
{
    // 마우스오버 readout 의 토양/물 줄 끝에 "중력부양선 하부구조" 태그를 덧붙이는 헬퍼.
    public static class GravshipGardenReadout
    {
        // MouseoverReadout 의 Transpiler 가 호출한다.
        // 현재 마우스 칸의 Foundation 레이어가 Substructure 이고,
        // 상부 지형이 그 Substructure 가 아니라면(= 위에 뭔가 깔린 상태) 태그를 붙인다.
        public static string AppendSubstructure(string terrainString)
        {
            if (!ModsConfig.OdysseyActive)
            {
                return terrainString;
            }

            Map map = Find.CurrentMap;
            if (map == null)
            {
                return terrainString;
            }

            IntVec3 c = UI.MouseCell();
            if (!c.InBounds(map))
            {
                return terrainString;
            }

            TerrainGrid grid = map.terrainGrid;
            TerrainDef foundation = grid.FoundationAt(c);

            // Foundation 에 Substructure 가 살아있고, 상부가 그것과 다른 지형(흙/물 등)일 때만 표시.
            // (맨 substructure 칸은 이미 "substructure" 라고 떠 있으므로 중복 표시 안 함)
            if (foundation != null && foundation.IsSubstructure && grid.TerrainAt(c) != foundation)
            {
                return terrainString + " (" + "GG_SubstructureBelow".Translate() + ")";
            }

            return terrainString;
        }
    }
}
