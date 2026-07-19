using HarmonyLib;
using RimWorld;
using Verse;

namespace CozyCompanions
{
    // ========================================================================
    // 소집(get_IsColonistPlayerControlled=true) 시 마스코트에 장비 탭이 노출되며
    // ITab_Pawn_Gear.FillTab 에서 NullRef 발생(동물이라 장비/의류 트래커 부재).
    //
    // → 장비 탭 IsVisible 을 마스코트에 대해 false 로 강제해 탭 자체를 숨긴다.
    //   (마스코트는 장비/의류/인벤토리를 다루지 않으므로 탭이 불필요)
    // ========================================================================
    [HarmonyPatch(typeof(ITab_Pawn_Gear), "IsVisible", MethodType.Getter)]
    public static class Patch_HideMascotGearTab
    {
        public static void Postfix(ref bool __result)
        {
            if (!__result) return;

            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (pawn != null && CozyMascotRegistry.IsMascot(pawn.def))
                __result = false;
        }
    }
}
