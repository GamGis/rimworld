using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace MechanoidMilk
{
    /// <summary>
    /// 팬텀세일 우유 효과(MechMilkBuff_PhantomSail)를 가진 폰이 낚시할 때
    /// 희귀 어획물 확률을 1% → 10%로 상승시키고 쿨다운도 무시함.
    /// 
    /// 패치 대상: RimWorld.FishingUtility.GetCatchesFor
    /// 패치 방식: Prefix에서 효과 보유자 확인 후, 강제로 희귀 어획물 시도
    /// </summary>
    [HarmonyPatch]
    public static class Patch_FishingUtility_GetCatchesFor
    {
        // Odyssey DLC가 없는 환경에서도 빌드가 깨지지 않도록 리플렉션으로 메서드 찾기
        private static MethodBase _targetMethod;
        private static HediffDef _phantomSailBuff;

        // 팬텀세일 우유 효과 시 적용할 확률 (기존 1% → 10%)
        private const float BoostedRareCatchChance = 0.10f;

        static MethodBase TargetMethod()
        {
            // Odyssey가 없으면 FishingUtility 자체가 없을 수 있음
            var fishingUtility = AccessTools.TypeByName("RimWorld.FishingUtility");
            if (fishingUtility == null)
            {
                Log.Message("[MechanoidMilk] FishingUtility not found (Odyssey not loaded). Skipping fishing patch.");
                return null;
            }

            _targetMethod = AccessTools.Method(fishingUtility, "GetCatchesFor");
            return _targetMethod;
        }

        /// <summary>
        /// GetCatchesFor 호출 전에 실행. 폰이 팬텀세일 우유 효과를 보유 중이면
        /// 결과를 직접 만들어 반환하고 원본 메서드 실행을 스킵함.
        /// </summary>
        [HarmonyPrefix]
        public static bool Prefix(Pawn pawn, IntVec3 cell, bool animalFishing, ref bool rare, ref List<Thing> __result)
        {
            // 동물 낚시거나 폰이 null이면 원본 실행
            if (animalFishing || pawn == null)
                return true;

            // 팬텀세일 버프 HediffDef 캐싱
            if (_phantomSailBuff == null)
            {
                _phantomSailBuff = DefDatabase<HediffDef>.GetNamedSilentFail("MechMilkBuff_PhantomSail");
                if (_phantomSailBuff == null)
                    return true;
            }

            // 효과 미보유 시 원본 실행
            if (!pawn.health.hediffSet.HasHediff(_phantomSailBuff))
                return true;

            // 1% → 10% 시도. 실패하면 원본 실행 (일반 어획)
            if (!Rand.Chance(BoostedRareCatchChance))
                return true;

            // 쿨다운 체크는 무시하고 강제로 희귀 어획 시도
            if (pawn.Map?.Biome?.fishTypes?.rareCatchesSetMaker == null)
                return true;

            // 직접 희귀 어획물 생성
            var catches = pawn.Map.Biome.fishTypes.rareCatchesSetMaker.root.Generate();
            if (catches == null || catches.Count == 0)
                return true;

            __result = catches.ToList();
            rare = true;

            // 쿨다운 업데이트(원본과 동일하게 처리)
            pawn.Map.waterBodyTracker.lastRareCatchTick = Find.TickManager.TicksGame;

            return false; // 원본 메서드 스킵
        }
    }
}
