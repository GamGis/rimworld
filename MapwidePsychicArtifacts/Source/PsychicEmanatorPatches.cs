using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MapwidePsychicArtifacts
{
    [HarmonyPatch(typeof(ThoughtWorker_PsychicEmanatorSoothe), "CurrentStateInternal")]
    internal static class PsychicEmanatorRangePatch
    {
        private const float VanillaRadius = 15f;

        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            var codes = new List<CodeInstruction>(instructions);
            var replacements = 0;

            for (var index = 1; index < codes.Count; index++)
            {
                if (!IsHorizontalDistanceCall(codes[index]) || !LoadsVanillaRadius(codes[index - 1]))
                {
                    continue;
                }

                codes[index - 1].operand = float.PositiveInfinity;
                replacements++;
            }

            if (replacements != 1)
            {
                Log.Warning(
                    $"[Mapwide Psychic Fields] Expected one psychic emanator range check in {original}, " +
                    $"but replaced {replacements}. Vanilla behavior was left intact where no match was found.");
            }

            return codes;
        }

        private static bool IsHorizontalDistanceCall(CodeInstruction instruction)
        {
            return instruction.opcode == OpCodes.Call
                && instruction.operand is MethodInfo method
                && method.DeclaringType == typeof(IntVec3)
                && method.Name == nameof(IntVec3.InHorDistOf);
        }

        private static bool LoadsVanillaRadius(CodeInstruction instruction)
        {
            return instruction.opcode == OpCodes.Ldc_R4
                && instruction.operand is float radius
                && Math.Abs(radius - VanillaRadius) < 0.001f;
        }
    }
}
