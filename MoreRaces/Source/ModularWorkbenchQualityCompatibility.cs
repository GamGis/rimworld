using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace ModularWorkbench
{
    // Optional adapter: quality belongs to the stored recipe provider, while
    // facilities and other station stats still belong to the deployed station.
    internal static class ModularWorkbenchQualityCompatibility
    {
        private static Func<QualityCategory, float> workbenchMultiplier;
        private static bool enabled;
        private static readonly MethodInfo GetStatValue = AccessTools.Method(
            typeof(StatExtension), nameof(StatExtension.GetStatValue),
            new[] { typeof(Thing), typeof(StatDef), typeof(bool), typeof(int) });

        internal static void Install(Harmony harmony)
        {
            Type settings = AccessTools.TypeByName("QualityWorkbenches.ATQ_Settings");
            Type part = AccessTools.TypeByName("QualityWorkbenches.StatPart_TableQuality");
            if (settings == null || part == null) return;

            try
            {
                MethodInfo multiplier = AccessTools.Method(settings,
                    "GetWorkbenchMultiplier", new[] { typeof(QualityCategory) });
                MethodInfo transform = AccessTools.Method(part, "TransformValue",
                    new[] { typeof(StatRequest), typeof(float).MakeByRefType() });
                MethodInfo explanation = AccessTools.Method(part, "ExplanationPart",
                    new[] { typeof(StatRequest) });
                FieldInfo tableSpeed = AccessTools.Field(typeof(RecipeDef), "workTableSpeedStat");
                // Discover the interval delegate by its actual work-table stat read,
                // not a compiler-generated ordinal that can change between builds.
                MethodInfo[] targets = typeof(Toils_Recipe)
                    .GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
                    .SelectMany(type => type.GetMethods(AccessTools.allDeclared))
                    .Where(method => !method.IsStatic && method.ReturnType == typeof(void)
                        && method.GetParameters().Length == 1
                        && method.GetParameters()[0].ParameterType == typeof(int)
                        && method.DeclaringType.GetFields(AccessTools.allDeclared)
                            .Count(field => field.FieldType == typeof(Toil)) == 1
                        && PatchProcessor.GetOriginalInstructions(method)
                            .Any(code => code.LoadsField(tableSpeed)))
                    .ToArray();
                if (multiplier == null || multiplier.ReturnType != typeof(float)
                    || transform == null || explanation == null || GetStatValue == null
                    || targets.Length != 1)
                    throw new InvalidOperationException("Quality adapter signatures changed.");

                workbenchMultiplier = (Func<QualityCategory, float>)Delegate.CreateDelegate(
                    typeof(Func<QualityCategory, float>), multiplier);
                harmony.Patch(targets[0], transpiler: new HarmonyMethod(
                    typeof(ModularWorkbenchQualityCompatibility), nameof(WorkSpeedTranspiler)));
                harmony.Patch(transform, prefix: new HarmonyMethod(
                    typeof(ModularWorkbenchQualityCompatibility), nameof(QualityPrefix)));
                harmony.Patch(explanation, postfix: new HarmonyMethod(
                    typeof(ModularWorkbenchQualityCompatibility), nameof(ExplanationPostfix)));
                enabled = true;
            }
            catch (Exception exception)
            {
                // Partial patches remain inert until all three are installed.
                enabled = false;
                Log.Warning("[RimNeighbors] Module quality compatibility skipped: "
                    + exception.GetBaseException().Message);
            }
        }

        internal static IEnumerable<CodeInstruction> WorkSpeedTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var codes = instructions.ToList();
            FieldInfo toil = __originalMethod.DeclaringType
                .GetFields(AccessTools.allDeclared).Single(field => field.FieldType == typeof(Toil));
            // Vanilla reads the pawn speed and then the station speed. Preserve both
            // signatures and let the helper leave all non-module requests untouched.
            if (codes.Count(code => code.Calls(GetStatValue)) != 2)
                throw new InvalidOperationException("Recipe work stat call count changed.");
            MethodInfo replacement = AccessTools.Method(
                typeof(ModularWorkbenchQualityCompatibility), nameof(RecipeStatValue));
            foreach (CodeInstruction code in codes)
            {
                if (!code.Calls(GetStatValue))
                {
                    yield return code;
                    continue;
                }
                var context = new CodeInstruction(OpCodes.Ldarg_0);
                context.labels.AddRange(code.labels);
                context.blocks.AddRange(code.blocks);
                yield return context;
                yield return new CodeInstruction(OpCodes.Ldfld, toil);
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        internal static float RecipeStatValue(Thing thing, StatDef stat,
            bool applyPostProcess, int cacheStaleAfterTicks, Toil toil)
        {
            float value = thing.GetStatValue(stat, applyPostProcess, cacheStaleAfterTicks);
            if (!enabled || thing is not Building_ModularWorkbench bench) return value;
            RecipeDef recipe = toil?.actor?.CurJob?.RecipeDef;
            if (recipe?.workTableSpeedStat != stat) return value;
            try
            {
                // Read live settings, outside the station stat cache. Different bills
                // on the same station must not inherit one another's quality multiplier.
                float best = float.NegativeInfinity;
                foreach (Building_WorkTable module in bench.ModulesForRecipe(recipe))
                {
                    QualityCategory quality = module.GetComp<CompQuality>()?.Quality
                        ?? QualityCategory.Normal;
                    float candidate = workbenchMultiplier(quality);
                    if (!float.IsNaN(candidate) && !float.IsInfinity(candidate) && candidate >= 0f)
                        best = Math.Max(best, candidate);
                }
                return float.IsNegativeInfinity(best) ? value : value * best;
            }
            catch (Exception exception)
            {
                Log.WarningOnce("[RimNeighbors] Could not read module quality; using base speed: "
                    + exception.GetBaseException().Message, 193504175);
                return value;
            }
        }

        internal static bool QualityPrefix(StatRequest req)
        {
            // Only the speed quality part is intercepted; beauty remains unchanged.
            return !enabled || !req.HasThing || req.Thing is not Building_ModularWorkbench;
        }

        internal static void ExplanationPostfix(StatRequest req, ref string __result)
        {
            if (enabled && req.HasThing && req.Thing is Building_ModularWorkbench)
                __result = "ModularWorkbench_QualityPolicy".Translate();
        }
    }
}
