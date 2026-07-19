using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 시체를 '도축류(Butchery)' 레시피의 재료로 절대 못 쓰게 막는다.
    /// 도축대 빌에서 체크를 켜더라도 일꾼이 기버 시체를 재료로 선택하지 못함.
    /// (모드 원본은 산출물만 0으로 만들 뿐 행위는 막지 않음 → 이걸로 완전 차단)
    /// </summary>
    [HarmonyPatch(typeof(Bill), nameof(Bill.IsFixedOrAllowedIngredient), new[] { typeof(Thing) })]
    public static class Patch_Bill_BlockGiverButcher
    {
        static void Postfix(Bill __instance, Thing thing, ref bool __result)
        {
            if (!__result) return;                       // 이미 불가면 그대로
            if (!GiverResurrect.IsGiverCorpse(thing)) return; // 기버 시체 아니면 무시

            List<SpecialProductType> sp = __instance.recipe?.specialProducts;
            if (sp != null && sp.Contains(SpecialProductType.Butchery))
                __result = false;                         // 도축류 레시피 → 차단
        }
    }
}
