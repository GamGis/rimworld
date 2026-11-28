using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MechSkillGrowth
{
    [StaticConstructorOnStartup]
    internal static class MechSkillGrowthBootstrap
    {
        private const string HarmonyId = "gg.mechskillgrowth";

        static MechSkillGrowthBootstrap()
        {
            try
            {
                InjectProgressComp();
                var harmony = new Harmony(HarmonyId);
                MechSkillPatches.Install(harmony);
                MechSkillUiPatches.Install(harmony);
            }
            catch (Exception exception)
            {
                Log.Error($"[MechSkillGrowth] Initialization failed safely: {exception}");
            }
        }

        private static void InjectProgressComp()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def?.race?.IsMechanoid != true)
                {
                    continue;
                }

                def.comps ??= new List<CompProperties>();
                if (!def.comps.Any(props => props is CompProperties_MechSkillProgress))
                {
                    def.comps.Add(new CompProperties_MechSkillProgress());
                }
            }
        }
    }

    internal static class MechSkillPatches
    {
        private static readonly MethodInfo RacePropsGetter =
            AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.RaceProps));
        private static readonly FieldInfo FixedLevelField =
            AccessTools.Field(typeof(RaceProperties), nameof(RaceProperties.mechFixedSkillLevel));

        public static void Install(Harmony harmony)
        {
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(QualityUtility), nameof(QualityUtility.GenerateQualityCreatedByPawn),
                    new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) }),
                nameof(QualityTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew)),
                nameof(BillTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(SkillRequirement), nameof(SkillRequirement.PawnSatisfies)),
                nameof(RequirementTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(MechanitorUtility), nameof(MechanitorUtility.AnyPlayerMechCanDoWork)),
                nameof(WorkTypeTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(Alert_NeedMiner), nameof(Alert_NeedMiner.GetReport)),
                nameof(MiningTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(GenConstruct), nameof(GenConstruct.CanConstruct),
                    new[] { typeof(Thing), typeof(Pawn), typeof(bool), typeof(bool), typeof(JobDef) }),
                nameof(ConstructionTranspiler));
            PatchTranspiler(harmony,
                AccessTools.Method(typeof(WorkGiver_GrowerSow), nameof(WorkGiver_GrowerSow.JobOnCell)),
                nameof(PlantsTranspiler));

            try
            {
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver), nameof(JobDriver.DriverTickInterval)),
                    postfix: new HarmonyMethod(typeof(MechSkillPatches), nameof(DriverTickIntervalPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning($"[MechSkillGrowth] Work experience patch was skipped: {exception.Message}");
            }
        }

        private static void PatchTranspiler(Harmony harmony, MethodBase target, string methodName)
        {
            if (target == null)
            {
                Log.Warning($"[MechSkillGrowth] Patch target for {methodName} was not found.");
                return;
            }

            try
            {
                harmony.Patch(
                    target,
                    transpiler: new HarmonyMethod(typeof(MechSkillPatches), methodName)
                    {
                        priority = Priority.First
                    });
            }
            catch (Exception exception)
            {
                Log.Warning(
                    $"[MechSkillGrowth] Patch {methodName} for {target.DeclaringType?.Name}.{target.Name} was skipped: {exception.Message}");
            }
        }

        private static void DriverTickIntervalPostfix(JobDriver __instance, int delta)
        {
            try
            {
                // 모든 폰의 작업 틱에 붙는다. 사람과 야생 폰은 숙련 조회 전에 빠져나간다.
                Pawn pawn = __instance?.pawn;
                if (!MechSkillUtility.IsEligible(pawn))
                {
                    return;
                }

                SkillDef activeSkill = __instance.ActiveSkill;
                if (!MechSkillUtility.CanLearn(pawn, activeSkill))
                {
                    return;
                }

                MechSkillUtility.Progress(pawn)?.Learn(
                    activeSkill,
                    MechSkillUtility.ExperiencePerWorkTick * Mathf.Max(1, delta));
            }
            catch (Exception exception)
            {
                Log.ErrorOnce(
                    $"[MechSkillGrowth] Work experience update failed safely: {exception}",
                    194857213);
            }
        }

        public static IEnumerable<CodeInstruction> QualityTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => new[] { new CodeInstruction(OpCodes.Ldarg_1) },
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevel)));
        }

        public static IEnumerable<CodeInstruction> BillTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => new[] { new CodeInstruction(OpCodes.Ldarg_0) },
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevelForBill)));
        }

        public static IEnumerable<CodeInstruction> RequirementTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => new[] { new CodeInstruction(OpCodes.Ldarg_0) },
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevelForRequirement)));
        }

        public static IEnumerable<CodeInstruction> WorkTypeTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => new[] { new CodeInstruction(OpCodes.Ldarg_0) },
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevelForWorkType)));
        }

        public static IEnumerable<CodeInstruction> MiningTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => LoadSkill(SkillDefOf.Mining),
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevel)));
        }

        public static IEnumerable<CodeInstruction> PlantsTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original, _ => LoadSkill(SkillDefOf.Plants),
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevel)));
        }

        public static IEnumerable<CodeInstruction> ConstructionTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return ReplaceReads(instructions, original,
                index => LoadSkill(index == 0 ? SkillDefOf.Construction : SkillDefOf.Artistic),
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevel)));
        }

        internal static IEnumerable<CodeInstruction> WorkTabTranspiler(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original,
            int workTypeArgument)
        {
            return ReplaceReads(instructions, original,
                _ => new[] { LoadArgument(workTypeArgument) },
                AccessTools.Method(typeof(MechSkillUtility), nameof(MechSkillUtility.EffectiveLevelForWorkType)));
        }

        private static IEnumerable<CodeInstruction> ReplaceReads(
            IEnumerable<CodeInstruction> instructions,
            MethodBase original,
            Func<int, IEnumerable<CodeInstruction>> contextFactory,
            MethodInfo replacement)
        {
            var source = new List<CodeInstruction>(instructions);
            var result = new List<CodeInstruction>(source.Count + 4);
            int replaced = 0;

            for (int i = 0; i < source.Count; i++)
            {
                if (i + 1 < source.Count
                    && source[i].Calls(RacePropsGetter)
                    && source[i + 1].LoadsField(FixedLevelField))
                {
                    List<CodeInstruction> context = contextFactory(replaced).ToList();
                    if (context.Count == 0)
                    {
                        throw new InvalidOperationException("No context instructions were provided.");
                    }

                    context[0].labels.AddRange(source[i].labels);
                    context[0].blocks.AddRange(source[i].blocks);
                    result.AddRange(context);
                    result.Add(new CodeInstruction(OpCodes.Call, replacement));
                    i++;
                    replaced++;
                    continue;
                }

                result.Add(source[i]);
            }

            if (replaced == 0)
            {
                Log.Warning($"[MechSkillGrowth] Expected a mechFixedSkillLevel read in {original}; vanilla code was left unchanged.");
            }

            return result;
        }

        private static IEnumerable<CodeInstruction> LoadSkill(SkillDef skill)
        {
            FieldInfo field = typeof(SkillDefOf).GetFields(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(candidate => ReferenceEquals(candidate.GetValue(null), skill));
            if (field == null)
            {
                throw new InvalidOperationException($"SkillDefOf field was not found for {skill?.defName}.");
            }

            yield return new CodeInstruction(OpCodes.Ldsfld, field);
        }

        private static CodeInstruction LoadArgument(int index)
        {
            return index switch
            {
                0 => new CodeInstruction(OpCodes.Ldarg_0),
                1 => new CodeInstruction(OpCodes.Ldarg_1),
                2 => new CodeInstruction(OpCodes.Ldarg_2),
                3 => new CodeInstruction(OpCodes.Ldarg_3),
                _ => new CodeInstruction(OpCodes.Ldarg, index)
            };
        }
    }
}
