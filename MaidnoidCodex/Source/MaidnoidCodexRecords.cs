using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MaidnoidCodex
{
    internal static class MaidnoidCodexUtility
    {
        internal static MaidnoidCodexState GetState(
            MaidnoidCodexEntry entry,
            int ownedCount)
        {
            if (ownedCount > 0)
            {
                return MaidnoidCodexState.Owned;
            }

            return IsProductionUnlocked(entry)
                ? MaidnoidCodexState.ProductionUnlocked
                : MaidnoidCodexState.Unresearched;
        }

        internal static bool IsProductionUnlocked(MaidnoidCodexEntry entry)
        {
            RecipeDef recipe = entry?.ProductionRecipe;
            return recipe != null && recipe.AvailableNow;
        }

        internal static string RequiredResearchLabel(
            MaidnoidCodexEntry entry)
        {
            RecipeDef recipe = entry?.ProductionRecipe;
            if (recipe == null)
            {
                return null;
            }

            var requirements = new List<ResearchProjectDef>();
            if (recipe.researchPrerequisite != null)
            {
                requirements.Add(recipe.researchPrerequisite);
            }
            if (!recipe.researchPrerequisites.NullOrEmpty())
            {
                requirements.AddRange(recipe.researchPrerequisites);
            }

            List<ResearchProjectDef> unique = requirements
                .Where(project => project != null)
                .Distinct()
                .ToList();
            List<ResearchProjectDef> unfinished = unique
                .Where(project => !project.IsFinished)
                .ToList();
            List<ResearchProjectDef> shown = unfinished.Count > 0
                ? unfinished
                : unique;
            return shown.Count > 0
                ? shown.Select(project => project.LabelCap.ToString())
                    .ToCommaList()
                : "MaidnoidCodex_ResearchUnknown".Translate();
        }

        internal static Dictionary<string, int> SnapshotOwnedCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Pawn pawn in SnapshotOwnedPawns())
            {
                counts.TryGetValue(pawn.def.defName, out int count);
                counts[pawn.def.defName] = count + 1;
            }

            return counts;
        }

        private static List<Pawn> SnapshotOwnedPawns()
        {
            var result = new List<Pawn>();
            var seen = new HashSet<Pawn>();

            AddOwnedPawns(
                PawnsFinder
                    .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction,
                result,
                seen);
            AddOwnedPawns(Find.CurrentGravship?.Pawns, result, seen);

            return result;
        }

        private static void AddOwnedPawns(
            IEnumerable<Pawn> pawns,
            List<Pawn> result,
            HashSet<Pawn> seen)
        {
            if (pawns == null)
            {
                return;
            }

            foreach (Pawn pawn in pawns)
            {
                if (pawn == null
                    || pawn.Dead
                    || pawn.Faction != Faction.OfPlayer
                    || !seen.Add(pawn)
                    || !MaidnoidCodexCatalog.Contains(pawn.def?.defName))
                {
                    continue;
                }

                result.Add(pawn);
            }
        }
    }
}
