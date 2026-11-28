using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace MechanoidMilk
{
    /// <summary>
    /// 팬텀세일 우유 효과(MechMilkBuff_PhantomSail)를 가진 폰의 낚시 보너스:
    /// 1. 희귀 어획물 확률 3% (바닐라 5일 쿨다운 무시, 실패하면 바닐라 판정이 그대로 한 번 더 굴러감)
    /// 2. 수역 개체수 감소량 50% (어획에 능숙해서 부담 적게 줌)
    /// </summary>
    [StaticConstructorOnStartup]
    public static class FishingPatches
    {
        // 팬텀세일 버프 HediffDef 캐싱
        private static HediffDef _phantomSailBuff;

        // 현재 낚시 중인 폰이 팬텀세일 효과를 가졌는지 표시 (GetCatchesFor → Notify_Fished 사이 전달)
        [ThreadStatic] private static bool _phantomSailActive;

        private const float BoostedRareCatchChance = 0.03f;
        private const float PopulationImpactMultiplier = 0.5f;

        static FishingPatches()
        {
            var harmony = new Harmony("gamgi.mechanoidmilk.fishing");

            // Odyssey가 없으면 FishingUtility 자체가 없음 — 패치 스킵
            var fishingUtilityType = AccessTools.TypeByName("RimWorld.FishingUtility");
            if (fishingUtilityType == null)
            {
                Log.Message("[MechanoidMilk] FishingUtility not found (Odyssey not loaded). Skipping fishing patches.");
                return;
            }

            // 1) GetCatchesFor 패치 (희귀 확률 + 컨텍스트 플래그 세팅)
            var getCatchesForMethod = AccessTools.Method(fishingUtilityType, "GetCatchesFor");
            if (getCatchesForMethod != null)
            {
                harmony.Patch(getCatchesForMethod,
                    prefix: new HarmonyMethod(typeof(FishingPatches), nameof(GetCatchesFor_Prefix)),
                    postfix: new HarmonyMethod(typeof(FishingPatches), nameof(GetCatchesFor_Postfix)));
            }

            // 2) WaterBodyTracker.Notify_Fished 패치 (개체수 감소량 조절)
            var waterBodyTrackerType = AccessTools.TypeByName("RimWorld.WaterBodyTracker");
            if (waterBodyTrackerType != null)
            {
                var notifyFishedMethod = AccessTools.Method(waterBodyTrackerType, "Notify_Fished");
                if (notifyFishedMethod != null)
                {
                    harmony.Patch(notifyFishedMethod,
                        prefix: new HarmonyMethod(typeof(FishingPatches), nameof(NotifyFished_Prefix)));
                }
            }

            Log.Message("[MechanoidMilk] Fishing patches applied.");
        }

        /// <summary>
        /// GetCatchesFor Prefix — 팬텀세일 효과 보유 시:
        /// - 컨텍스트 플래그 세팅 (Notify_Fished 패치가 참고)
        /// - 바닐라 쿨다운과 상관없이 3% 확률로 희귀 어획물 생성
        /// </summary>
        public static bool GetCatchesFor_Prefix(Pawn pawn, IntVec3 cell, bool animalFishing,
                                                 ref bool rare, ref List<Thing> __result)
        {
            // 초기화
            _phantomSailActive = false;

            if (animalFishing || pawn == null)
                return true;

            // HediffDef 캐싱
            if (_phantomSailBuff == null)
            {
                _phantomSailBuff = DefDatabase<HediffDef>.GetNamedSilentFail("MechMilkBuff_PhantomSail");
                if (_phantomSailBuff == null)
                    return true;
            }

            if (!pawn.health.hediffSet.HasHediff(_phantomSailBuff))
                return true;

            // 이 호출은 팬텀세일 효과 활성 — Notify_Fished에 알리기 위한 플래그
            _phantomSailActive = true;

            // 쿨다운은 보지 않는다. 디버그 강제 희귀 어획이면 확률 검사도 건너뛴다.
            // 실패하면 원본으로 넘어가 바닐라 판정(쿨다운 적용, 1%)이 한 번 더 굴러간다.
            if (!DebugSettings.alwaysRareCatches && !Rand.Chance(BoostedRareCatchChance))
                return true; // 실패 시 일반 어획 진행 (FishingYield 보너스 그대로 적용됨)

            // 희귀 어획을 생성한다.
            if (pawn.Map?.Biome?.fishTypes?.rareCatchesSetMaker == null)
                return true;

            var catches = pawn.Map.Biome.fishTypes.rareCatchesSetMaker.root.Generate();
            if (catches == null || catches.Count == 0)
                return true;

            __result = catches.ToList();
            rare = true;
            pawn.Map.waterBodyTracker.lastRareCatchTick = Find.TickManager.TicksGame;

            return false; // 원본 스킵
        }

        /// <summary>
        /// GetCatchesFor Postfix — (안전장치) 컨텍스트가 누수되지 않도록 보장.
        /// 실제 플래그 정리는 Notify_Fished에서 수행.
        /// </summary>
        public static void GetCatchesFor_Postfix()
        {
            // 의도적으로 비워둠. _phantomSailActive는 Notify_Fished에서 소비/정리됨.
            // Notify_Fished가 호출되지 않는 경우(빈 어획 등)에도 다음 GetCatchesFor 호출 시 재설정됨.
        }

        /// <summary>
        /// WaterBodyTracker.Notify_Fished Prefix — 팬텀세일 효과 활성 시 감소량 50%로 절감.
        /// </summary>
        public static void NotifyFished_Prefix(IntVec3 c, ref float amount)
        {
            if (_phantomSailActive)
            {
                amount *= PopulationImpactMultiplier;
                _phantomSailActive = false; // 사용 후 즉시 정리
            }
        }
    }
}
