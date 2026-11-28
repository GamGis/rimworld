using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace GravshipGarden
{
    // `폐쇄 수계 양식` 연구를 마치면 좁은 수역에서도 낚시할 수 있게 한다.
    //
    // [바닐라의 크기 관문] (`FishingUtility`, 디컴파일 확인)
    //
    //     FishPopulationFactorPerBodySizeCurve      74.9 -> 0,   75 -> 0.03,  400 -> 0.04 ...
    //     ChanceForCommonFishFromWaterBodySizeCurve 74.9 -> 0,   75 -> 0.05, 100 -> 0.5, 200 -> 1
    //     MaxPopulation = max(TileInfo.MaxFishPopulation * PopulationFactor, 20)
    //
    //   **75칸이 하드 바닥이다.** 그 미만은 두 곡선이 모두 0이라 어군 추첨도 개체수도 0이 된다.
    //   중력선 안에 75칸짜리 연못을 파는 것은 현실적이지 않으므로, 이 관문이 곧
    //   "중력선에서는 낚시가 불가능하다"는 뜻이 된다.
    //
    // [무엇을 바꾸는가]
    //   두 가지다. 사용자가 요청한 그대로다.
    //
    //   1) 좁은 물도 낚시 가능: 크기를 그대로 두되 곡선에 넣는 값을 `MinEffectiveSize` 로 끌어올린다.
    //      곡선 자체는 건드리지 않는다. 곡선은 전역 static readonly 라 손대면 모든 맵에 영향을 준다.
    //   2) 수역 최대치 증가: `MaxPopulation` 에 배수를 얹는다.
    //
    // [왜 크기를 조작하고 곡선을 두지 않는가]
    //   `PopulationFactor` 는 `cachedPopulationFactor` 에 캐시되고, 이 필드는 크기가 바뀔 때만
    //   무효화된다. 연구 완료는 크기 변화가 아니라서 캐시가 옛값을 물고 있다.
    //   그래서 게터를 후처리하고, 연구 완료 시점에 캐시를 직접 비운다.
    public static class GravshipAquaculture
    {
        // 연구 완료 시 이 크기 미만의 수역을 이 크기인 것처럼 취급한다.
        // 바닐라 바닥이 75 이므로 그 값을 그대로 쓴다. 즉 아무리 작아도 75칸 수역의 대우를 받는다.
        // 75칸의 어군 확률은 0.05 로 여전히 낮지만, 치어를 풀면 그 추첨을 건너뛴다.
        public const int MinEffectiveSize = 75;

        // 같은 크기의 수역이 품는 물고기 수. 순환 장치를 갖췄다는 설정이다.
        public const float MaxPopulationFactor = 2f;

        private static ResearchProjectDef cachedResearch;

        private static bool researchResolved;

        public static bool Unlocked
        {
            get
            {
                if (!researchResolved)
                {
                    researchResolved = true;
                    cachedResearch =
                        DefDatabase<ResearchProjectDef>.GetNamedSilentFail("GG_ClosedWaterEcology");
                }

                return cachedResearch != null && cachedResearch.IsFinished;
            }
        }

        public static int EffectiveSize(int size)
        {
            if (!Unlocked)
            {
                return size;
            }

            return Mathf.Max(size, MinEffectiveSize);
        }
    }

    // 개체수 계수. 작은 수역의 크기를 끌어올려 평가한다.
    [HarmonyPatch(typeof(WaterBody), "PopulationFactor", MethodType.Getter)]
    public static class Patch_WaterBody_PopulationFactor
    {
        public static void Postfix(WaterBody __instance, ref float __result)
        {
            if (!GravshipAquaculture.Unlocked || __instance == null
                || __instance.Size >= GravshipAquaculture.MinEffectiveSize
                || !GravshipGardenArea.IsManagedWaterBody(__instance))
            {
                return;
            }

            __result = FishingUtility.FishPopulationFactorPerBodySizeCurve.Evaluate(
                GravshipAquaculture.MinEffectiveSize);
        }
    }

    // 어군 상한.
    [HarmonyPatch(typeof(WaterBody), "MaxPopulation", MethodType.Getter)]
    public static class Patch_WaterBody_MaxPopulation
    {
        public static void Postfix(WaterBody __instance, ref float __result)
        {
            if (!GravshipAquaculture.Unlocked || !GravshipGardenArea.IsManagedWaterBody(__instance))
            {
                return;
            }

            __result *= GravshipAquaculture.MaxPopulationFactor;
        }
    }

    // 연구를 마치는 순간 캐시된 개체수 계수를 비운다.
    //
    // `cachedPopulationFactor` 는 크기가 바뀔 때만 무효화되므로, 연구를 끝내도
    // 이미 존재하던 수역은 다음 크기 변화가 있을 때까지 옛값을 쓴다.
    // 새 게임을 시작하거나 물을 한 칸 더 깔아야 효과가 보이면 버그로 보인다.
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class Patch_FinishProject_RefreshWaterBodies
    {
        private static readonly AccessTools.FieldRef<WaterBody, float> CachedFactorRef =
            AccessTools.FieldRefAccess<WaterBody, float>("cachedPopulationFactor");

        public static void Postfix(ResearchProjectDef proj)
        {
            if (proj == null || proj.defName != "GG_ClosedWaterEcology")
            {
                return;
            }

            if (Find.Maps == null)
            {
                return;
            }

            foreach (Map map in Find.Maps)
            {
                WaterBodyTracker tracker = map?.waterBodyTracker;
                if (tracker?.Bodies == null)
                {
                    continue;
                }

                foreach (WaterBody body in tracker.Bodies)
                {
                    if (body == null || !GravshipGardenArea.IsManagedWaterBody(body))
                    {
                        continue;
                    }

                    // 음수면 다음 접근 때 다시 계산한다. 바닐라가 쓰는 무효화 표식과 같다.
                    CachedFactorRef(body) = -1f;
                }
            }
        }
    }
}
