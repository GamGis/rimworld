using HarmonyLib;
using RimWorld;

namespace GGSpecialTrees
{
    // 명상 집중: 주변 인공 건물 수(SourceValue)를 연구 완료 시 0 으로.
    // → FocusStrengthOffset_ArtificialBuildings 를 쓰는 모든 대상
    //   (영혼나무/요정나무/시생나무 + 영혼석 + 자연 성소)의 건물 패널티가 사라진다.
    [HarmonyPatch(typeof(FocusStrengthOffset_ArtificialBuildings), "SourceValue")]
    public static class Patch_FocusStrengthOffset_SourceValue
    {
        public static void Postfix(ref float __result)
        {
            if (GG_TreesMod.Unlocked)
            {
                __result = 0f; // 주변 건물 0개로 간주 → 패널티 없음
            }
        }
    }

    // 건물 패널티 '반경' 시각화(초록 테두리 + 빨간선) 제거.
    [HarmonyPatch(typeof(FocusStrengthOffset_ArtificialBuildings), "PostDrawExtraSelectionOverlays")]
    public static class Patch_FocusStrengthOffset_Overlay
    {
        public static bool Prefix()
        {
            return !GG_TreesMod.Unlocked; // Unlocked 면 그리기 건너뜀
        }
    }

    // "명상 집중 영향받음: ○○건물" 텍스트 목록도 제거(효과가 0이므로 표시만 남는 것).
    // InspectStringExtra 를 연구 완료 시 빈 문자열로.
    [HarmonyPatch(typeof(FocusStrengthOffset_ArtificialBuildings), "InspectStringExtra")]
    public static class Patch_FocusStrengthOffset_Inspect
    {
        public static void Postfix(ref string __result)
        {
            if (GG_TreesMod.Unlocked)
            {
                __result = "";
            }
        }
    }
}
