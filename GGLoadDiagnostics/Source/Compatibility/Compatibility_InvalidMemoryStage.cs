using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// HAR/RPEF 같은 종족 호환 패치는 기억 ThoughtDef를 바꾸면서 원래의
    /// forcedStage를 보존한다. 교체된 Def의 stages가 더 짧으면 유효하지
    /// 않은 단계가 저장되고, 이후 모든 기분 계산에서 Thought.CurStage가
    /// 예외를 던진다.
    ///
    /// 유효한 기억과 전역 Thought 계산은 건드리지 않는다. 다른 Prefix가
    /// 기억 교체를 끝낸 직후와 저장 자료를 불러온 직후, 실제 stages 범위를
    /// 벗어난 기억만 가장 가까운 유효 단계로 복구한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class InvalidMemoryStageCompatibility
    {
        private const string HarmonyId =
            "GG.SpeciesDiversity.InvalidMemoryStageCompatibility";
        private const int RepairWarningKeyBase = 207953641;

        static InvalidMemoryStageCompatibility()
        {
            try
            {
                Harmony harmony = new Harmony(HarmonyId);

                MethodInfo tryGainMemory = AccessTools.Method(
                    typeof(MemoryThoughtHandler),
                    nameof(MemoryThoughtHandler.TryGainMemory),
                    new[] { typeof(Thought_Memory), typeof(Pawn) });
                MethodInfo exposeData = AccessTools.Method(
                    typeof(MemoryThoughtHandler),
                    nameof(MemoryThoughtHandler.ExposeData));

                if (tryGainMemory == null || exposeData == null)
                {
                    return;
                }

                // HAR/RPEF 등 다른 Prefix가 ThoughtDef를 치환한 뒤의 최종
                // 기억을 검사한다. Priority.Last는 원본 메서드보다 앞이므로
                // VEF Postfix가 CurStage를 읽기 전에도 복구가 끝난다.
                HarmonyMethod incomingPrefix = new HarmonyMethod(
                    typeof(InvalidMemoryStageCompatibility),
                    nameof(RepairIncomingThought));
                incomingPrefix.priority = Priority.Last;

                harmony.Patch(tryGainMemory, prefix: incomingPrefix);
                harmony.Patch(
                    exposeData,
                    postfix: new HarmonyMethod(
                        typeof(InvalidMemoryStageCompatibility),
                        nameof(RepairLoadedThoughts)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Species Diversity] 잘못된 기억 단계 호환 패치를 "
                    + "설치하지 못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static void RepairIncomingThought(ref Thought_Memory newThought)
        {
            RepairStageIfInvalid(newThought);
        }

        private static void RepairLoadedThoughts(
            List<Thought_Memory> ___memories)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit
                || ___memories == null)
            {
                return;
            }

            for (int index = 0; index < ___memories.Count; index++)
            {
                RepairStageIfInvalid(___memories[index]);
            }
        }

        private static void RepairStageIfInvalid(Thought_Memory thought)
        {
            ThoughtDef def = thought?.def;
            int stageCount = def?.stages?.Count ?? 0;
            if (stageCount <= 0)
            {
                return;
            }

            int oldStageIndex = thought.CurStageIndex;
            if (oldStageIndex >= 0 && oldStageIndex < stageCount)
            {
                return;
            }

            int repairedStageIndex = Math.Max(
                0,
                Math.Min(oldStageIndex, stageCount - 1));
            thought.SetForcedStage(repairedStageIndex);

            int warningKey = Gen.HashCombineInt(
                RepairWarningKeyBase,
                def.shortHash);
            Log.WarningOnce(
                "[Species Diversity] 범위를 벗어난 " + def.defName
                + " 기억 단계 " + oldStageIndex + "을(를) "
                + repairedStageIndex + "(으)로 복구했습니다.",
                warningKey);
        }
    }
}
