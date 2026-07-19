using HarmonyLib;
using Verse;

namespace GravshipGarden
{
    // SetFoundation 의 'underGrid != null' 거부로 하부구조가 안 깔리는 버그 수정.
    //
    // [원인]
    //   Patch_GravshipSoilUnderGrid 가 "하부구조 위에 흙" 칸의 underGrid 를 Sand 로
    //   채워, TerrainAt 이 흙(top)을 반환하게 만든다(흙 표시/작물 성장용).
    //   그런데 바닐라 SetFoundation 은 underGrid != null 이면 Log.Error 후 return →
    //   foundationGrid 가 설정되지 않아 하부구조가 안 생기고 건설 자재만 소비된다.
    //   게다가 RemoveFoundation 은 underGrid 를 비우지 않으므로, 한 번 채워진 칸은
    //   하부구조 제거→재건설이 영구히 거부된다.
    //
    // [해결] — 표시는 '상태'가 아니라 '마지막 행위'로 가른다(대칭).
    //   · 흙을 마지막에 깔면      → SetTerrain Postfix(Patch_GravshipSoilUnderGrid)가
    //                              under 를 채움 → 흙이 보인다.
    //   · 하부구조를 마지막에 깔면 → 여기 Prefix 가 under 를 '비워서'
    //                              (1) SetFoundation 의 거부를 회피하고
    //                              (2) 하부구조가 흙 위에 정상적으로 보이게 한다.
    //   ※ 중요: under 를 복원하지 않는다. 복원하면 하부구조를 깔아도 흙이 도로 위에
    //     얹혀 "하부구조 위에 토양" 버그가 난다(흙/하부구조 최종 상태가 동일하기 때문).
    //     하부구조 제거(RemoveFoundation) 시 under 는 이미 비어 있으므로 흙이 자연히 드러난다.
    //
    //   ※ 부트스트랩은 GravshipGarden.GravshipGardenMod 의 PatchAll() 이 담당.
    [HarmonyPatch(typeof(TerrainGrid), nameof(TerrainGrid.SetFoundation))]
    public static class Patch_GravshipFoundationOverSoil
    {
        public static void Prefix(IntVec3 c, TerrainDef newTerr, Map ___map,
                                  TerrainDef[] ___underGrid)
        {
            if (___map == null || newTerr == null || !newTerr.isFoundation)
            {
                return;
            }

            int idx = ___map.cellIndices.CellToIndex(c);
            if (___underGrid[idx] == null)
            {
                return; // under 가 비어있으면 바닐라가 정상 처리 → 손대지 않음.
            }

            // top 이 우리 흙(더미 under 를 가진 칸)일 때만 under 를 비운다.
            // → 거부 회피 + 하부구조가 보이게 됨(복원하지 않음).
            TerrainDef top = ___map.terrainGrid.TopTerrainAt(c);
            if (top != null && Patch_GravshipSoilUnderGrid.OurTerrains.Contains(top.defName))
            {
                ___underGrid[idx] = null;
            }
        }
    }
}
