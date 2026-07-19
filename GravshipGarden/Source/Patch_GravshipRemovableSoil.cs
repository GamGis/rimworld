using HarmonyLib;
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
}
