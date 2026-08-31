using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Bill Ingredient Source (Storage) replaces the vanilla ingredient search
    /// when a storage source is selected. Its replacement search omits items
    /// already held by an autonomous worktable, so an interrupted gestation can
    /// request a complete second set of ingredients. Restore only the vanilla
    /// autonomous-worktable candidates before that mod calls the vanilla selector.
    /// </summary>
    internal static class BillIngredientSourceCompatibility
    {
        private const string PackageId = "Lk.billingredientsource";
        private const string SearchTypeName =
            "BillIngredientSource.StorageIngredientSearch";

        public static void TryInstall(Harmony harmony)
        {
            if (!ModsConfig.IsActive(PackageId))
            {
                return;
            }

            Type searchType = AccessTools.TypeByName(SearchTypeName);
            MethodInfo selector = searchType == null
                ? null
                : AccessTools.Method(
                    searchType,
                    "RunVanillaSelector",
                    new[]
                    {
                        typeof(List<Thing>),
                        typeof(Bill_Production),
                        typeof(IntVec3),
                        typeof(List<ThingCount>),
                        typeof(List<IngredientCount>)
                    });
            if (selector == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Bill Ingredient Source is active, "
                    + "but its vanilla-selector bridge was not found. "
                    + "The autonomous gestator ingredient guard was skipped.");
                return;
            }

            harmony.Patch(
                selector,
                prefix: new HarmonyMethod(
                    typeof(BillIngredientSourceCompatibility),
                    nameof(IncludeAutonomousIngredientsPrefix)));
        }

        private static void IncludeAutonomousIngredientsPrefix(
            List<Thing> available,
            Bill_Production bill)
        {
            if (available == null || bill?.billStack == null)
            {
                return;
            }

            var workTable = bill.billStack.billGiver
                as Building_WorkTableAutonomous;
            ThingOwner container = workTable?.innerContainer;
            if (container == null || container.Count == 0)
            {
                return;
            }

            foreach (Thing thing in container)
            {
                if (thing != null && !available.Contains(thing))
                {
                    available.Add(thing);
                }
            }
        }
    }
}
