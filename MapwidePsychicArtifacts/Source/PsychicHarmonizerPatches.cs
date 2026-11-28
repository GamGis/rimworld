using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MapwidePsychicArtifacts
{
    internal static class PsychicHarmonizerRangeTranspiler
    {
        private static readonly FieldInfo RangeField =
            AccessTools.Field(typeof(HediffCompProperties_PsychicHarmonizer), "range");

        private static readonly MethodInfo MapwideRangeMethod =
            AccessTools.Method(typeof(PsychicHarmonizerRangeTranspiler), nameof(GetMapwideRange));

        public static IEnumerable<CodeInstruction> ReplaceRangeRead(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            var codes = new List<CodeInstruction>(instructions);
            var replacements = 0;

            for (var index = 0; index < codes.Count; index++)
            {
                var instruction = codes[index];
                if (instruction.opcode != OpCodes.Ldfld || !Equals(instruction.operand, RangeField))
                {
                    continue;
                }

                // The configured properties object is already on the stack. Replacing the field
                // read with this method preserves the stack while changing only the distance gate.
                instruction.opcode = OpCodes.Call;
                instruction.operand = MapwideRangeMethod;
                replacements++;
            }

            if (replacements != 1)
            {
                Log.Warning(
                    $"[Mapwide Psychic Fields] Expected one psychic harmonizer range check in {original}, " +
                    $"but replaced {replacements}. Vanilla behavior was left intact where no match was found.");
            }

            return codes;
        }

        private static float GetMapwideRange(HediffCompProperties_PsychicHarmonizer properties)
        {
            return float.PositiveInfinity;
        }
    }

    [HarmonyPatch(typeof(HediffComp_PsychicHarmonizer), "AffectPawns")]
    internal static class PsychicHarmonizerApplyRangePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            return PsychicHarmonizerRangeTranspiler.ReplaceRangeRead(instructions, original);
        }
    }

    [HarmonyPatch(
        typeof(Thought_PsychicHarmonizer),
        nameof(Thought_PsychicHarmonizer.ShouldDiscard),
        MethodType.Getter)]
    internal static class PsychicHarmonizerDiscardRangePatch
    {
        private static void Postfix(Thought_PsychicHarmonizer __instance, ref bool __result)
        {
            if (__result) return;
            Hediff implant = __instance?.harmonizer;
            // Vanilla checks the donor's map/range but not whether this exact implant was
            // removed. Let the native memory lifecycle discard an orphaned effect.
            if (implant?.pawn?.health?.hediffSet?.hediffs?.Contains(implant) != true)
                __result = true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            return PsychicHarmonizerRangeTranspiler.ReplaceRangeRead(instructions, original);
        }
    }
}
