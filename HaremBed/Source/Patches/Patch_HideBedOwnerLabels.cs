using HarmonyLib;
using RimWorld;
using Verse;

namespace HaremBed
{
    /// <summary>
    /// 하렘 침대 건물 위에 뜨는 소유자 이름표를 숨긴다.
    ///
    /// 바닐라 `Building_Bed.DrawGUIOverlay`는 소유자가 둘 이상이면
    /// `GetMultiOwnersLabelScreenPosFor(i)`로 이름표를 하나씩 그린다.
    /// 그 배치는 2인용 침대를 기준으로 만들어져 있어서, 소유자가 여럿인
    /// 하렘 침대에서는 이름표가 침대 위에 겹쳐 쌓인다.
    ///
    /// 이 오버레이는 잠든 폰의 지도 이름표와 별개다. 사용자가 설정에서
    /// 폰 이름표를 보이게 해도, 활성 하렘 침대의 배정 이름은 항상 숨긴다.
    /// 침대를 선택했을 때 정보창에 나오는 소유자 목록은 건드리지 않는다.
    /// </summary>
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.DrawGUIOverlay))]
    public static class Patch_BuildingBed_DrawGUIOverlay_HaremBed
    {
        public static bool Prefix(Building_Bed __instance)
        {
            // 실제 하렘 토글 상태를 직접 본다. 잠든 폰 이름표 설정이나
            // BedGroupManager의 재구축 시점에 침대 배정 오버레이가 좌우되면 안 된다.
            return !Comp_HaremBed.IsHaremBed(__instance);
        }
    }
}
