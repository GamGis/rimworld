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
    /// 폰 이름표는 `Patch_PawnUIOverlay_DrawPawnGUIOverlay_HaremBed`가 이미 숨기므로,
    /// 같은 설정을 침대 쪽 이름표에도 그대로 적용해 한 번에 정리한다.
    /// </summary>
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.DrawGUIOverlay))]
    public static class Patch_BuildingBed_DrawGUIOverlay_HaremBed
    {
        public static bool Prefix(Building_Bed __instance)
        {
            if (!HaremBedSettingsMod.HideSleepingOccupantLabels)
                return true;

            if (!HaremBedUtil.IsGroupBed(__instance))
                return true;

            return false;   // 하렘 침대에서는 소유자 이름표를 그리지 않는다
        }
    }
}
