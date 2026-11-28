using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    [StaticConstructorOnStartup]
    internal static class MaruFragranceCompatibilityBootstrap
    {
        static MaruFragranceCompatibilityBootstrap()
        {
            MaruFragranceCompatibility.Install();
        }
    }

    // Keep Maru's stage selection and 2000-tick cache. Only make the two input
    // accesses nullable; do not hide exceptions from CE or other thoughts.
    internal static class MaruFragranceCompatibility
    {
        private const string HarmonyId = "GG.SpeciesDiversity.MaruFragranceCompatibility";
        private static readonly List<Pawn> EmptyCandidates = new List<Pawn>(0);

        internal static void Install()
        {
            if (!ModsConfig.BiotechActive || !ModsConfig.IsActive("vamv.maruracemod"))
                return;

            MethodInfo target = null;
            var harmony = new Harmony(HarmonyId);
            try
            {
                Type type = AccessTools.TypeByName("MaruFragrance.Thought_Situational_fragranceMaru");
                if (type == null) return;
                target = AccessTools.DeclaredPropertyGetter(type, "CurStageIndex");
                if (!typeof(Thought).IsAssignableFrom(type) || target == null
                    || target.IsStatic || target.ReturnType != typeof(int)
                    || target.GetParameters().Length != 0)
                    throw new NotSupportedException("Unexpected Maru fragrance getter signature.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(HarmonyId) == true)
                    return;
                harmony.Patch(target, transpiler: new HarmonyMethod(
                    typeof(MaruFragranceCompatibility), nameof(Transpiler)));
            }
            catch (Exception exception)
            {
                if (target != null)
                    harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
                Log.Warning("[RimNeighbors] Maru fragrance compatibility skipped: " + exception);
            }
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.Select(instruction => new CodeInstruction(instruction)).ToList();
            MethodInfo mapGetter = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Map));
            FieldInfo mapPawns = AccessTools.Field(typeof(Map), nameof(Map.mapPawns));
            MethodInfo candidates = AccessTools.PropertyGetter(
                typeof(MapPawns), nameof(MapPawns.FreeColonistsAndPrisonersSpawned));
            FieldInfo genes = AccessTools.Field(typeof(Pawn), nameof(Pawn.genes));
            MethodInfo hasGene = AccessTools.Method(typeof(Pawn_GeneTracker),
                nameof(Pawn_GeneTracker.HasActiveGene), new[] { typeof(GeneDef) });

            var mapSites = Enumerable.Range(0, Math.Max(0, code.Count - 2)).Where(index =>
                code[index].Calls(mapGetter)
                && code[index + 1].opcode == OpCodes.Ldfld && Equals(code[index + 1].operand, mapPawns)
                && code[index + 2].Calls(candidates)).ToArray();
            var geneSites = Enumerable.Range(0, code.Count).Where(index =>
                code[index].opcode == OpCodes.Ldfld && Equals(code[index].operand, genes)).ToArray();
            var geneCalls = Enumerable.Range(0, code.Count).Where(index => code[index].Calls(hasGene)).ToArray();
            if (mapSites.Length != 1 || geneSites.Length != 1 || geneCalls.Length != 1
                || geneCalls[0] <= geneSites[0]
                || code[mapSites[0] + 1].labels.Count != 0 || code[mapSites[0] + 2].labels.Count != 0
                || code.Skip(mapSites[0]).Take(3).Any(instruction => instruction.blocks.Count != 0))
                throw new NotSupportedException("Unrecognized Maru fragrance IL; original behavior retained.");

            ReplaceCall(code[mapSites[0]], nameof(GetCandidates));
            for (int offset = 1; offset <= 2; offset++)
            {
                code[mapSites[0] + offset].opcode = OpCodes.Nop;
                code[mapSites[0] + offset].operand = null;
            }
            ReplaceCall(code[geneSites[0]], nameof(GetGenes));
            ReplaceCall(code[geneCalls[0]], nameof(HasGene));
            return code;
        }

        private static void ReplaceCall(CodeInstruction instruction, string helper)
        {
            instruction.opcode = OpCodes.Call;
            instruction.operand = AccessTools.DeclaredMethod(typeof(MaruFragranceCompatibility), helper);
        }

        private static List<Pawn> GetCandidates(Thing thing)
        {
            // This shared empty list is only enumerated, never mutated or cached per map.
            return thing?.Map?.mapPawns?.FreeColonistsAndPrisonersSpawned ?? EmptyCandidates;
        }

        private static Pawn_GeneTracker GetGenes(Pawn pawn) => pawn?.genes;

        private static bool HasGene(Pawn_GeneTracker genes, GeneDef gene)
            => genes != null && gene != null && genes.HasActiveGene(gene);
    }
}
