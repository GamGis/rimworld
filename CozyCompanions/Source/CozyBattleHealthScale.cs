using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace CozyCompanions
{
    // ========================================================================
    // 전투 변신 시 "부위별 최대 체력" 배율.
    //
    // 부위 최대HP = 부위 기본HP × Pawn.HealthScale 이므로,
    // 변신 중 HealthScale 게터를 배율만큼 올리면 전 부위 HP가 실제로 증가한다.
    //
    // [급사 방지 핵심]
    // 최대HP만 바꾸면 변신 해제 시 (최대치↓, 부상 그대로) → 부위 파괴 = 즉사 위험.
    // 그래서 변신/해제 시 부상(Hediff_Injury) 심각도를 배율만큼 함께 조정해
    // 체력 '비율'을 보존한다. (질병/중독 등 비-부상 hediff 는 건드리지 않음)
    // ========================================================================
    public static class BattleHealthScale
    {
        // 마스코트별 부위 체력 배율
        private static readonly Dictionary<string, float> map = new Dictionary<string, float>
        {
            { "Giengi",   5.5f }, // 브루저
            { "Irem",     5.0f }, // 철벽 탱크
            { "Yuridori", 3.0f}, // 글래스캐논 (물몸)
            { "Anima",    3.5f },
            { "Beumdori", 2.5f },
            { "Dororong", 4.5f },
            { "Ggugga",   3.0f },
        };

        public static float Get(string raceDefName)
            => map.TryGetValue(raceDefName, out float f) ? f : 1f;

        // 부상 심각도를 mult 배로 조정 → 최대HP 변화와 함께 체력 비율 유지.
        //  - 변신 진입: mult = factor   (최대HP↑ 와 함께 부상도↑ → 비율 동일, 공짜 힐 방지)
        //  - 변신 해제: mult = 1/factor (최대HP↓ 와 함께 부상도↓ → 급사 방지)
        public static void ScaleInjuries(Pawn pawn, float mult)
        {
            if (pawn?.health?.hediffSet == null) return;
            if (mult <= 0f) return;

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_Injury inj)
                    inj.Severity *= mult;
            }
            pawn.health.hediffSet.DirtyCache();
        }
    }

    // Pawn.HealthScale 게터 postfix — 전투 변신 중 마스코트에 부위 체력 배율 적용
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.HealthScale), MethodType.Getter)]
    public static class Patch_MascotBattleHealthScale
    {
        public static void Postfix(Pawn __instance, ref float __result)
        {
            if (__instance == null) return;
            if (!CozyMascotRegistry.IsMascot(__instance.def)) return;

            CompCozyBattleForm comp = __instance.TryGetComp<CompCozyBattleForm>();
            if (comp != null && comp.inBattleMode)
                __result *= BattleHealthScale.Get(__instance.def.defName);
        }
    }
}
