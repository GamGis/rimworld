using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // 중력선 정원 흙/물 표시 + 원래 바닥 보존.
    //
    // 배경: 우리 지형(Soil/SoilRich/WaterShallow/HotSpring)에서 layerable 을 뺐다.
    //   - 이유: layerable=true 면 Removable=true 가 되어, 자연 흙 위에 하부구조를
    //     지을 때 흙이 파내진다(자원 누출). layerable 을 빼면 하부구조가 그냥 덮인다.
    //
    // 부작용 1(표시): layerable 이 없으면, 하부구조(foundation) 위에 흙을 깔아도
    //   TerrainAt 이 (underGrid==null && foundation!=null) 규칙 때문에 하부구조를
    //   반환해서 흙이 안 보인다. → 하부구조 위 칸이면 underGrid 를 채워 흙이 보이게 한다.
    //
    // 부작용 2(원래 바닥 소실): 바닐라 layerable 지형은 깔 때 '기존 top 을 under 로
    //   내려' 보존하지만(제거 시 원래 지형 복원), layerable 을 뺀 우리 흙은 그 보존을
    //   못 한다. 예전엔 under 를 무조건 Sand 로 채워, 돌/토양 위에 하부구조→흙을 올린 뒤
    //   전부 제거하면 원래 바닥 대신 모래가 남는 버그가 있었다.
    //   → underGrid 에 '덮어쓰기 직전의 원래 바닥'을 보존한다. 돌/토양뿐 아니라
    //     궤도의 우주 Space 도 보존하므로, 행성이든 궤도든 흙/하부구조를 모두 제거하면
    //     원래 지형(돌·토양·진공)이 그대로 복원된다(우주에 모래가 깔리지 않는다).
    [HarmonyPatch(typeof(TerrainGrid), nameof(TerrainGrid.SetTerrain))]
    public static class Patch_GravshipSoilUnderGrid
    {
        // 우리 모드가 건설 가능하게 만든 지형들
        public static readonly HashSet<string> OurTerrains = new HashSet<string>
        {
            "Soil", "SoilRich", "WaterShallow", "HotSpring"
        };

        private static bool Applies(TerrainDef newTerr, Map map)
        {
            return ModsConfig.OdysseyActive && newTerr != null && map != null
                && !newTerr.isFoundation && !newTerr.temporary
                && OurTerrains.Contains(newTerr.defName);
        }

        // 덮어쓰기 직전의 top 지형을 기록(원래 바닥 보존용).
        public static void Prefix(IntVec3 c, TerrainDef newTerr, Map ___map, out TerrainDef __state)
        {
            __state = null;
            if (Applies(newTerr, ___map))
            {
                __state = ___map.terrainGrid.TopTerrainAt(c);
            }
        }

        public static void Postfix(IntVec3 c, TerrainDef newTerr, Map ___map, TerrainDef __state)
        {
            if (!Applies(newTerr, ___map))
            {
                return;
            }

            TerrainGrid grid = ___map.terrainGrid;

            // 하부구조가 이미 있고, underGrid 가 비어있을 때만 채운다.
            TerrainDef foundation = grid.FoundationAt(c);
            if (foundation == null || !foundation.IsSubstructure)
            {
                return;
            }
            if (grid.UnderTerrainAt(c) != null)
            {
                return;
            }

            // 덮어쓰기 직전의 '원래 바닥'을 그대로 underGrid 에 보존한다.
            //   · 행성: 돌/토양(VolcanicRock, GrasslandSoil 등) → 제거 시 원래 바닥 복원
            //   · 궤도: 우주 Space(exposesToVacuum=true, Impassable) → 제거 시 진공 복원
            //     (빈 중력선 칸도 SetFoundation 이 topGrid 를 안 건드려 top=Space 로 남아 있다)
            //   새 지형과 oldTop 이 같은 Def 여도 반드시 보존한다. 예를 들어 자연 Soil 위에
            //   하부구조를 지은 뒤 GG Soil 을 시공하면 둘 다 Soil 이지만, oldTop 은 철거 뒤
            //   돌려줘야 할 원래 지면이고 newTerr 는 새로 시공한 층이다.
            //   원래 바닥을 전혀 얻지 못했거나 foundation 자체일 때만 지도 기본 지형으로 둔다.
            //
            //   ※ 진공 노출은 effective terrain(TerrainAt = topGrid 의 흙)을 기준으로 판정되므로,
            //     underGrid 에 Space 가 있어도 흙이 덮인 칸은 진공이 되지 않는다(인게임 확인 권장).
            TerrainDef oldTop = __state;
            TerrainDef preserve;
            if (oldTop != null && !oldTop.isFoundation)
            {
                preserve = oldTop;
            }
            else
            {
                preserve = ___map.generatorDef?.defaultUnderGridTerrain ?? TerrainDefOf.Sand;
            }

            grid.SetUnderTerrain(c, preserve);

            // 비옥도 갱신(작물 성장 반영)
            if (___map.fertilityGrid != null)
            {
                ___map.fertilityGrid.FertilityGridUpdate();
            }
        }
    }
}
