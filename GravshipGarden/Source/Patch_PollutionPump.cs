using HarmonyLib;
using RimWorld;

namespace GGSpecialTrees
{
    // 정화나무(Polux) 오염 펌프: CompTick 에서 주변 건물이 있으면
    // disabledByArtificialBuildings(private) 를 true 로 만들어 펌프를 끈다.
    // 연구 완료 시 매 틱 그 필드를 false 로 되돌려 건물과 무관하게 계속 흡수.
    [HarmonyPatch(typeof(CompPollutionPump), "CompTick")]
    public static class Patch_CompPollutionPump_CompTick
    {
        private static readonly AccessTools.FieldRef<CompPollutionPump, bool> DisabledRef =
            AccessTools.FieldRefAccess<CompPollutionPump, bool>("disabledByArtificialBuildings");

        public static void Postfix(CompPollutionPump __instance)
        {
            if (GG_TreesMod.Unlocked)
            {
                DisabledRef(__instance) = false;
            }
        }
    }
}
