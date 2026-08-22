using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Caches the outpost "enemies count" shown in the world inspect pane.
    /// Vanilla recomputes a deterministic value once per frame.
    /// </summary>
    ///
    /// [무엇이 문제였나]
    ///   `SitePartWorker_Outpost.GetPostProcessedThreatLabel` 은 세계 지도에서 사이트를
    ///   선택해 둔 동안 매 프레임 그려지고, 그때마다 `GetEnemiesCount` 를 부른다.
    ///   그 안은 `PawnGroupMakerUtility.GeneratePawnKindsExample` 로 폰 그룹 생성을
    ///   처음부터 다시 돌린다. 바닐라는 이 결과를 캐시하지 않는다.
    ///
    ///   바닐라 세력은 옵션 목록이 짧아 눈에 띄지 않는다. 그런데 우리는 유니카에
    ///   다른 종족 PawnKind 를 대량 주입했으므로 그 순회가 프레임당 만 오천 번을 넘었고,
    ///   그 각각에 AlienRace 와 RPEF 의 `XenotypesAvailableFor` 패치가 얹혀
    ///   45ms 가까이 소모됐다(사용자 프로파일러). 유니카 전초기지만 렉이 걸린 이유다.
    ///
    /// [왜 캐시가 안전한가]
    ///   `GetEnemiesCount` 가 넘기는 파라미터에 `seed` 가 들어 있고 그 값은
    ///   `OutpostSitePartUtility.GetPawnGroupMakerSeed(parms)` 로 `parms` 에서 유도된다.
    ///   즉 같은 사이트에 대해 결과가 반드시 같다. 바닐라는 변하지 않는 값을
    ///   매 프레임 다시 계산하고 있었을 뿐이고, 캐시가 표시를 바꿀 수 없다.
    ///
    /// [범위를 우리 세력으로 좁히지 않은 이유]
    ///   결정론이 시드에서 보장되므로 어느 세력이든 캐시가 옳다. 다른 종족 모드를 쓰는
    ///   사용자는 바닐라 전초기지에서도 같은 비용을 내고 있다. 굳이 우리 것만 빠르게 할 이유가 없다.
    internal static class Patch_OutpostEnemyCountCache
    {
        // 세이브를 오래 켜 두면 방문한 사이트마다 항목이 쌓인다. 표시용 숫자이므로
        // 한계에 닿으면 전부 버리고 다시 채운다. 정확성에는 영향이 없다.
        private const int MaxEntries = 512;

        private static readonly Dictionary<int, int> CountBySeed =
            new Dictionary<int, int>();

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            // protected 인스턴스 메서드다. 우리 워커는 이것을 재정의하지 않으므로
            // 기반 메서드만 잡으면 유니카·셴롱 전초기지 모두 덮인다.
            MethodInfo target = AccessTools.Method(
                typeof(SitePartWorker_Outpost),
                "GetEnemiesCount",
                new[] { typeof(Site), typeof(SitePartParams) });
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] SitePartWorker_Outpost.GetEnemiesCount "
                    + "를 찾지 못해 전초기지 적 수 캐시를 건너뛴다. "
                    + "세계 지도에서 사이트를 선택하면 프레임이 떨어질 수 있다.");
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(
                    AccessTools.Method(
                        typeof(Patch_OutpostEnemyCountCache),
                        nameof(GetEnemiesCountPrefix))),
                postfix: new HarmonyMethod(
                    AccessTools.Method(
                        typeof(Patch_OutpostEnemyCountCache),
                        nameof(GetEnemiesCountPostfix))));
        }

        private static bool TryGetKey(SitePartParams parms, out int key)
        {
            key = 0;
            if (parms == null)
            {
                return false;
            }

            key = OutpostSitePartUtility.GetPawnGroupMakerSeed(parms);
            return true;
        }

        // 캐시에 있으면 원본을 아예 실행하지 않는다. 포스트픽스로는 비용이 줄지 않는다.
        private static bool GetEnemiesCountPrefix(
            SitePartParams parms,
            ref int __result)
        {
            if (!TryGetKey(parms, out int key)
                || !CountBySeed.TryGetValue(key, out int cached))
            {
                return true;
            }

            __result = cached;
            return false;
        }

        private static void GetEnemiesCountPostfix(
            SitePartParams parms,
            int __result)
        {
            if (!TryGetKey(parms, out int key))
            {
                return;
            }

            if (CountBySeed.Count >= MaxEntries)
            {
                CountBySeed.Clear();
            }

            CountBySeed[key] = __result;
        }
    }
}
