using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ModularWorkbench
{
    // Keep saved class names and Def identifiers from the standalone release.
    // SpeciesDiversity now owns this feature and its bootstrap.
    [StaticConstructorOnStartup]
    internal static class Bootstrap
    {
        internal const string WorkbenchDefName =
            "ModularWorkbench_IntegratedWorkbench";

        static Bootstrap()
        {
            try
            {
                var harmony = new Harmony("gg.modularworkbench");
                ModularWorkbenchQualityCompatibility.Install(harmony);
                MethodInfo fillTab = AccessTools.Method(
                    typeof(ITab_Bills),
                    "FillTab");
                MethodInfo allRecipes = AccessTools.PropertyGetter(
                    typeof(ThingDef),
                    nameof(ThingDef.AllRecipes));
                if (fillTab == null || allRecipes == null)
                {
                    Log.Warning(
                        "[ModularWorkbench] Bill UI methods were not found; "
                        + "module recipes cannot be displayed.");
                    return;
                }

                harmony.Patch(
                    fillTab,
                    prefix: new HarmonyMethod(
                        typeof(BillTabRecipeContext),
                        nameof(BillTabRecipeContext.Prefix)),
                    finalizer: new HarmonyMethod(
                        typeof(BillTabRecipeContext),
                        nameof(BillTabRecipeContext.Finalizer)));
                harmony.Patch(
                    allRecipes,
                    postfix: new HarmonyMethod(
                        typeof(BillTabRecipeContext),
                        nameof(BillTabRecipeContext.AllRecipesPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[ModularWorkbench] Compatibility patches were skipped: "
                    + exception.GetBaseException().Message);
            }
        }
    }

    internal static class BillTabRecipeContext
    {
        [ThreadStatic]
        private static Building_ModularWorkbench current;

        internal static void Prefix()
        {
            current = Find.Selector?.SingleSelectedThing
                as Building_ModularWorkbench;
        }

        internal static Exception Finalizer(Exception __exception)
        {
            current = null;
            return __exception;
        }

        internal static void AllRecipesPostfix(
            ThingDef __instance,
            ref List<RecipeDef> __result)
        {
            if (current != null
                && __instance?.defName == Bootstrap.WorkbenchDefName)
            {
                __result = current.ModuleRecipes;
            }
        }
    }

    public sealed class Building_ModularWorkbench : Building_WorkTable,
        IThingHolder
    {
        private const int ModuleCapacity = 24;
        private const float IntakeRadius = 5f;

        private static readonly HashSet<string> SupportedWorkTypeDefNames =
            new HashSet<string>
            {
                "Cooking",
                "Smithing",
                "Tailoring",
                "Art",
                "Crafting"
            };

        private ThingOwner<Thing> modules;
        private List<RecipeDef> cachedRecipes;

        public List<RecipeDef> ModuleRecipes
        {
            get
            {
                cachedRecipes ??= BuildRecipeCache();
                return cachedRecipes;
            }
        }

        public Building_ModularWorkbench()
        {
            modules = new ThingOwner<Thing>(this);
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return modules;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(
                outChildren,
                modules);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref modules, "modules", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                modules ??= new ThingOwner<Thing>(this);
                InvalidateRecipes();
                SuspendUnsupportedBills();
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            RecalculatePowerDraw();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            var install = new Command_Action
            {
                defaultLabel = "ModularWorkbench_InstallModuleLabel".Translate(),
                defaultDesc = "ModularWorkbench_InstallModuleDesc".Translate(
                    IntakeRadius,
                    ModuleCapacity),
                icon = def.uiIcon,
                action = OpenInstallMenu
            };
            if (modules.Count >= ModuleCapacity)
            {
                install.Disable(
                    "ModularWorkbench_ModuleCapacityReached".Translate(
                        ModuleCapacity));
            }
            else if (!NearbyModules().Any())
            {
                install.Disable(
                    "ModularWorkbench_NoNearbyModule".Translate(
                        IntakeRadius));
            }

            yield return install;

            var eject = new Command_Action
            {
                defaultLabel = "ModularWorkbench_EjectModuleLabel".Translate(),
                defaultDesc = "ModularWorkbench_EjectModuleDesc".Translate(),
                icon = def.uiIcon,
                action = OpenEjectMenu
            };
            if (modules.Count == 0)
            {
                eject.Disable("ModularWorkbench_NoInstalledModule".Translate());
            }

            yield return eject;
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string moduleText = "ModularWorkbench_InstalledModules".Translate(
                modules.Count,
                ModuleCapacity,
                ModuleRecipes.Count);
            return text.NullOrEmpty() ? moduleText : text + "\n" + moduleText;
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned
                && (mode == DestroyMode.Deconstruct
                    || mode == DestroyMode.KillFinalize))
            {
                modules.TryDropAll(
                    Position,
                    Map,
                    ThingPlaceMode.Near);
            }

            base.Destroy(mode);
        }

        internal bool SupportsRecipeForWorkType(
            RecipeDef recipe,
            WorkTypeDef workType)
        {
            if (recipe == null || workType == null)
            {
                return false;
            }

            if (recipe.requiredGiverWorkType != null)
            {
                return recipe.requiredGiverWorkType == workType;
            }

            foreach (Thing module in modules)
            {
                if (module is not MinifiedThing minified
                    || minified.InnerThing is not Building_WorkTable table
                    || !table.def.AllRecipes.Contains(recipe))
                {
                    continue;
                }

                foreach (WorkGiverDef giver in
                    DefDatabase<WorkGiverDef>.AllDefsListForReading)
                {
                    if (giver.workType == workType
                        && giver.giverClass != null
                        && typeof(WorkGiver_DoBill).IsAssignableFrom(
                            giver.giverClass)
                        && giver.fixedBillGiverDefs?.Contains(table.def) == true)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private IEnumerable<MinifiedThing> NearbyModules()
        {
            if (!Spawned)
            {
                yield break;
            }

            float maxDistanceSquared = IntakeRadius * IntakeRadius;
            List<Thing> haulables =
                Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
            for (int index = 0; index < haulables.Count; index++)
            {
                if (haulables[index] is MinifiedThing minified
                    && minified.Spawned
                    && Position.DistanceToSquared(minified.Position)
                        <= maxDistanceSquared
                    && IsEligibleModule(minified))
                {
                    yield return minified;
                }
            }
        }

        internal IEnumerable<Building_WorkTable> ModulesForRecipe(RecipeDef recipe)
        {
            if (recipe == null) yield break;
            foreach (Thing module in modules)
            {
                if (module is MinifiedThing minified
                    && minified.InnerThing is Building_WorkTable table
                    && !table.Destroyed
                    && table.def.AllRecipes.Contains(recipe)
                    && IsEligibleRecipeForTable(recipe, table.def))
                {
                    yield return table;
                }
            }
        }

        private bool IsEligibleModule(MinifiedThing minified)
        {
            return minified?.InnerThing is Building_WorkTable table
                && table is not Building_WorkTableAutonomous
                && table.def != def
                && table.def.Minifiable
                && table.def.AllRecipes.Any(
                    recipe => IsEligibleRecipeForTable(recipe, table.def));
        }

        private static bool IsEligibleRecipeForTable(
            RecipeDef recipe,
            ThingDef tableDef)
        {
            if (recipe == null
                || recipe.IsSurgery
                || recipe.gestationCycles > 0
                || recipe.formingTicks > 0
                || recipe.mechResurrection)
            {
                return false;
            }

            if (recipe.requiredGiverWorkType != null)
            {
                return SupportedWorkTypeDefNames.Contains(
                    recipe.requiredGiverWorkType.defName);
            }

            return DefDatabase<WorkGiverDef>.AllDefsListForReading.Any(
                giver => giver.workType != null
                    && SupportedWorkTypeDefNames.Contains(
                        giver.workType.defName)
                    && giver.giverClass != null
                    && typeof(WorkGiver_DoBill).IsAssignableFrom(
                        giver.giverClass)
                    && giver.fixedBillGiverDefs?.Contains(tableDef) == true);
        }

        private List<RecipeDef> BuildRecipeCache()
        {
            var recipes = new List<RecipeDef>();
            var seen = new HashSet<RecipeDef>();
            foreach (Thing module in modules)
            {
                if (module is not MinifiedThing minified
                    || minified.InnerThing is not Building_WorkTable table)
                {
                    continue;
                }

                List<RecipeDef> sourceRecipes = table.def.AllRecipes;
                for (int index = 0; index < sourceRecipes.Count; index++)
                {
                    RecipeDef recipe = sourceRecipes[index];
                    if (IsEligibleRecipeForTable(recipe, table.def)
                        && seen.Add(recipe))
                    {
                        recipes.Add(recipe);
                    }
                }
            }

            recipes.Sort(
                (left, right) => left.displayPriority.CompareTo(
                    right.displayPriority));
            return recipes;
        }

        private void OpenInstallMenu()
        {
            List<MinifiedThing> choices = NearbyModules().ToList();
            if (choices.Count == 0)
            {
                return;
            }

            Find.WindowStack.Add(
                new FloatMenu(
                    choices.Select(
                        minified => new FloatMenuOption(
                            minified.LabelCap,
                            () => Install(minified))).ToList()));
        }

        private void Install(MinifiedThing minified)
        {
            if (modules.Count >= ModuleCapacity
                || !IsEligibleModule(minified)
                || !minified.Spawned
                || minified.Map != Map
                || Position.DistanceToSquared(minified.Position)
                    > IntakeRadius * IntakeRadius)
            {
                return;
            }

            minified.DeSpawn();
            if (!modules.TryAdd(minified, canMergeWithExistingStacks: false))
            {
                GenPlace.TryPlaceThing(
                    minified,
                    Position,
                    Map,
                    ThingPlaceMode.Near);
                return;
            }

            InvalidateRecipes();
            RecalculatePowerDraw();
            Messages.Message(
                "ModularWorkbench_ModuleInstalled".Translate(
                    minified.LabelCap),
                this,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }

        private void OpenEjectMenu()
        {
            if (modules.Count == 0)
            {
                return;
            }

            Find.WindowStack.Add(
                new FloatMenu(
                    modules.Select(
                        module => new FloatMenuOption(
                            module.LabelCap,
                            () => Eject(module))).ToList()));
        }

        private void Eject(Thing module)
        {
            if (!Spawned || module == null || !modules.Contains(module))
            {
                return;
            }

            if (!modules.TryDrop(
                    module,
                    Position,
                    Map,
                    ThingPlaceMode.Near,
                    module.stackCount,
                    out Thing _))
            {
                Messages.Message(
                    "ModularWorkbench_NoEjectSpace".Translate(),
                    this,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            InvalidateRecipes();
            SuspendUnsupportedBills();
            RecalculatePowerDraw();
            Messages.Message(
                "ModularWorkbench_ModuleEjected".Translate(module.LabelCap),
                this,
                MessageTypeDefOf.NeutralEvent,
                historical: false);
        }

        private void InvalidateRecipes()
        {
            cachedRecipes = null;
        }

        private void RecalculatePowerDraw()
        {
            CompPowerTrader power = GetComp<CompPowerTrader>();
            if (power == null)
            {
                return;
            }

            float watts = 100f;
            foreach (Thing module in modules)
            {
                if (module is MinifiedThing minified
                    && minified.InnerThing is Building_WorkTable table)
                {
                    CompPowerTrader sourcePower =
                        table.GetComp<CompPowerTrader>();
                    if (sourcePower != null)
                    {
                        watts += Math.Max(
                            0f,
                            sourcePower.Props.PowerConsumption);
                    }
                }
            }

            power.PowerOutput = -watts;
        }

        private void SuspendUnsupportedBills()
        {
            var supported = new HashSet<RecipeDef>(ModuleRecipes);
            for (int index = 0; index < billStack.Count; index++)
            {
                Bill bill = billStack[index];
                if (bill?.recipe != null && !supported.Contains(bill.recipe))
                {
                    bill.suspended = true;
                }
            }
        }
    }

    public sealed class WorkGiver_DoBill_ModularWorkbench : WorkGiver_DoBill
    {
        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            List<Thing> benches = pawn.Map.listerThings.ThingsOfDef(
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    Bootstrap.WorkbenchDefName));
            for (int benchIndex = 0;
                benchIndex < benches.Count;
                benchIndex++)
            {
                if (benches[benchIndex]
                        is not Building_ModularWorkbench bench)
                {
                    continue;
                }

                for (int billIndex = 0;
                    billIndex < bench.billStack.Count;
                    billIndex++)
                {
                    Bill bill = bench.billStack[billIndex];
                    if (bill.ShouldDoNow()
                        && bench.SupportsRecipeForWorkType(
                            bill.recipe,
                            def.workType))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public override Job JobOnThing(
            Pawn pawn,
            Thing thing,
            bool forced = false)
        {
            if (thing is not Building_ModularWorkbench bench)
            {
                return null;
            }

            var originalSuspension = new Dictionary<Bill, bool>();
            for (int index = 0; index < bench.billStack.Count; index++)
            {
                Bill bill = bench.billStack[index];
                originalSuspension[bill] = bill.suspended;
                if (!bench.SupportsRecipeForWorkType(
                        bill.recipe,
                        def.workType))
                {
                    bill.suspended = true;
                }
            }

            try
            {
                return base.JobOnThing(pawn, thing, forced);
            }
            finally
            {
                foreach (KeyValuePair<Bill, bool> pair in originalSuspension)
                {
                    pair.Key.suspended = pair.Value;
                }
            }
        }
    }
}
