using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    internal static class DubsBadHygienePocketMapCompatibility
    {
        private const string PipeCompTypeName =
            "DubsBadHygiene.HygienePipeMapComp";

        public static void TryInstall(Harmony harmony)
        {
            Type type = AccessTools.TypeByName(PipeCompTypeName);
            MethodInfo target = type == null
                ? null
                : AccessTools.Method(
                    type,
                    "RefreshInternetsOnTile",
                    new[] { typeof(int) });
            if (target == null)
            {
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(
                    typeof(DubsBadHygienePocketMapCompatibility),
                    nameof(ValidWorldTilePrefix)));
        }

        // DBH는 같은 tile의 모든 맵을 하나의 배관망 후보로 묶는다.
        // 포켓맵의 -1은 실제 월드 타일이 아니므로 교차 지도 갱신 대상이 아니다.
        private static bool ValidWorldTilePrefix(int tile)
        {
            return tile >= 0;
        }
    }
}
