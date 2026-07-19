using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace GravshipGarden
{
    // MouseoverReadout.MouseoverReadoutOnGUI 에 두 가지 패치를 건다.
    //
    // 1) Prefix: 원본은 cachedTerrain(TerrainDef) 기준으로 terrain 문자열을 캐싱한다.
    //    그런데 우리 태그는 "칸(cell)"마다 달라야 한다(같은 흙이라도 substructure 위/밖이 다름).
    //    그래서 매 프레임 cachedTerrain 을 null 로 만들어 문자열을 강제 재계산시킨다.
    //    (마우스오버 1칸 문자열 재계산이라 성능 영향 사실상 없음)
    //
    // 2) Transpiler: 원본이 'this.cachedTerrainString = ...' 로 문자열을 저장한 직후,
    //    그 문자열에 AppendSubstructure 결과를 다시 대입한다.
    //    → 재계산될 때마다 현재 칸 기준으로 태그가 정확히 붙거나 빠진다.
    [HarmonyPatch(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI))]
    public static class Patch_MouseoverReadout
    {
        // private 필드 cachedTerrain 에 접근하기 위한 FieldRef (버전 안정적)
        private static readonly AccessTools.FieldRef<MouseoverReadout, TerrainDef> CachedTerrainRef =
            AccessTools.FieldRefAccess<MouseoverReadout, TerrainDef>("cachedTerrain");

        public static void Prefix(MouseoverReadout __instance)
        {
            // 매 프레임 캐시 무효화 → terrain 줄을 항상 현재 칸 기준으로 재계산.
            CachedTerrainRef(__instance) = null;
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo cachedTerrainString =
                AccessTools.Field(typeof(MouseoverReadout), "cachedTerrainString");
            MethodInfo appender =
                AccessTools.Method(typeof(GravshipGardenReadout), nameof(GravshipGardenReadout.AppendSubstructure));

            foreach (CodeInstruction code in instructions)
            {
                yield return code;

                // 'this.cachedTerrainString = ...' (stfld) 직후에 삽입:
                //   this.cachedTerrainString = AppendSubstructure(this.cachedTerrainString);
                if (code.opcode == OpCodes.Stfld && (FieldInfo)code.operand == cachedTerrainString)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);                  // this (stfld 대상)
                    yield return new CodeInstruction(OpCodes.Ldarg_0);                  // this
                    yield return new CodeInstruction(OpCodes.Ldfld, cachedTerrainString); // this.cachedTerrainString
                    yield return new CodeInstruction(OpCodes.Call, appender);           // AppendSubstructure(string)
                    yield return new CodeInstruction(OpCodes.Stfld, cachedTerrainString); // this.cachedTerrainString = 결과
                }
            }
        }
    }
}
