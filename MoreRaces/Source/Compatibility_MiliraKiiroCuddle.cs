using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace SpeciesDiversity
{
    /// <summary>
    /// MiliraKiiroCuddle 2.7의 오락 작업 탐색은 정상적인 대상 미발견도
    /// 매번 Log.Message로 기록한다. Species Diversity가 함께 로드됐을 때
    /// 워크샵 원본을 수정하지 않고 해당 디버그 출력만 제거한다.
    ///
    /// 지도에 키이로가 전혀 없는 흔한 경우에는 원본의 LINQ 필터·정렬에
    /// 들어가기 전에 종료한다. 키이로가 한 명이라도 있으면 대상 선정과
    /// 작업 생성은 전부 원본 모드에 맡겨 동작 호환성을 보존한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class MiliraKiiroCuddleCompatibility
    {
        private const string HarmonyId =
            "GG.SpeciesDiversity.MiliraKiiroCuddleCompatibility";
        private const string TargetTypeName =
            "MiliraKiiroCuddle.JoyGiver_CuddleKiiro";
        private const string KiiroRaceDefName = "Kiiro_Race";
        private const int CacheDurationTicks = 250;

        private struct MapKiiroCacheEntry
        {
            public int Tick;
            public bool HasKiiro;
        }

        private static readonly Dictionary<int, MapKiiroCacheEntry>
            mapKiiroCache = new Dictionary<int, MapKiiroCacheEntry>();

        static MiliraKiiroCuddleCompatibility()
        {
            try
            {
                Type targetType = AccessTools.TypeByName(TargetTypeName);
                MethodInfo target = targetType == null
                    ? null
                    : AccessTools.Method(
                        targetType,
                        "TryGiveJob",
                        new[] { typeof(Pawn) });
                if (target == null)
                {
                    return;
                }

                var harmony = new Harmony(HarmonyId);
                harmony.Patch(
                    target,
                    prefix: new HarmonyMethod(
                        typeof(MiliraKiiroCuddleCompatibility),
                        nameof(SkipSearchWithoutKiiro)),
                    transpiler: new HarmonyMethod(
                        typeof(MiliraKiiroCuddleCompatibility),
                        nameof(RemoveDebugMessages)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Species Diversity] MiliraKiiroCuddle 호환 패치를 "
                    + "설치하지 못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static bool SkipSearchWithoutKiiro(
            Pawn pawn,
            ref Job __result)
        {
            Map map = pawn?.Map;
            if (map == null || MapHasKiiro(map))
            {
                return true;
            }

            __result = null;
            return false;
        }

        private static bool MapHasKiiro(Map map)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            int mapId = map.uniqueID;
            if (mapKiiroCache.TryGetValue(
                    mapId,
                    out MapKiiroCacheEntry cached)
                && now >= cached.Tick
                && now - cached.Tick < CacheDurationTicks)
            {
                return cached.HasKiiro;
            }

            bool hasKiiro = false;
            IReadOnlyList<Pawn> pawns = map.mapPawns?.AllPawnsSpawned;
            if (pawns != null)
            {
                for (int index = 0; index < pawns.Count; index++)
                {
                    Pawn candidate = pawns[index];
                    if (candidate != null
                        && !candidate.Dead
                        && candidate.def?.defName == KiiroRaceDefName)
                    {
                        hasKiiro = true;
                        break;
                    }
                }
            }

            if (mapKiiroCache.Count > 128)
            {
                mapKiiroCache.Clear();
            }

            mapKiiroCache[mapId] = new MapKiiroCacheEntry
            {
                Tick = now,
                HasKiiro = hasKiiro
            };
            return hasKiiro;
        }

        private static IEnumerable<CodeInstruction> RemoveDebugMessages(
            IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo logMessage = AccessTools.Method(
                typeof(Log),
                nameof(Log.Message),
                new[] { typeof(string) });

            foreach (CodeInstruction instruction in instructions)
            {
                if (logMessage == null || !instruction.Calls(logMessage))
                {
                    yield return instruction;
                    continue;
                }

                var pop = new CodeInstruction(OpCodes.Pop);
                pop.labels.AddRange(instruction.labels);
                pop.blocks.AddRange(instruction.blocks);
                yield return pop;
            }
        }
    }
}
