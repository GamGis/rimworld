using HarmonyLib;
using RimWorld;

namespace GGSpecialTrees
{
    // Anima 성장(MeditationPlantGrowthOffset)의 "주변 인공 건물" 패널티 StatPart.
    // 연구 완료 시 TransformValue 자체를 건너뛰어(=offset 미적용) 패널티 제거.
    [HarmonyPatch(typeof(StatPart_ArtificialBuildingsNearbyOffset), "TransformValue")]
    public static class Patch_StatPart_ArtificialBuildingsNearbyOffset
    {
        public static bool Prefix()
        {
            // Unlocked 면 false 반환 → 원본 미실행 → 건물 패널티 안 붙음
            return !GG_TreesMod.Unlocked;
        }
    }
}
