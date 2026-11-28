using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GGLoadDiagnostics.Compatibility
{
    [StaticConstructorOnStartup]
    internal static class GenetronLinkablesBootstrap
    {
        static GenetronLinkablesBootstrap() { GenetronLinkablesCompatibility.Install(); }
    }

    // VQE The Generator's CompPowerPlantGenetron overrides UpdateDesiredPowerOutput
    // without calling base, so Even More Linkables Reupload's own postfix on
    // CompPowerPlant.UpdateDesiredPowerOutput never reaches the ARC generators.
    // Icey's bridge mod (3412512275) was built against the original
    // MoreLinkablesAssembly and throws a TypeLoadException every tick against the
    // reupload's EvenMoreLinkables assembly. This replaces that bridge: it hands the
    // Genetron override to the reupload's own cached factor, so the multiplier and
    // its refresh rules stay owned by Even More Linkables.
    internal static class GenetronLinkablesCompatibility
    {
        internal const string Owner = "GG.LoadDiagnostics.GenetronLinkables";
        private const string GeneratorPackageId = "vanillaquestsexpanded.generator";
        private const string LinkablesPackageId = "hobbes.bamba.evenmorelinkables16";
        private const string IceyBridgePackageId = "Icey.IceysPatches.EvenMoreLinkablesVQEGeneratorPatch";

        private static Action<CompPowerPlant> applyFactor;

        internal static void Install()
        {
            if (!ModsConfig.IsActive(GeneratorPackageId) || !ModsConfig.IsActive(LinkablesPackageId)) return;
            var harmony = new Harmony(Owner);
            MethodInfo target = null;
            try
            {
                Type genetron = AccessTools.TypeByName("VanillaQuestsExpandedTheGenerator.CompPowerPlantGenetron");
                target = genetron == null ? null
                    : AccessTools.DeclaredMethod(genetron, "UpdateDesiredPowerOutput", Type.EmptyTypes);
                Type cache = AccessTools.TypeByName("Hobbes.MoreLinkablesPower.PowerOutputFactorCache");
                MethodInfo apply = cache == null ? null
                    : AccessTools.DeclaredMethod(cache, "ApplyTo", new[] { typeof(CompPowerPlant) });
                if (target == null || !typeof(CompPowerPlant).IsAssignableFrom(genetron)
                    || apply == null || !apply.IsStatic || apply.ReturnType != typeof(void))
                    throw new NotSupportedException("Genetron or Even More Linkables power API changed.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true) return;
                applyFactor = (Action<CompPowerPlant>)Delegate.CreateDelegate(typeof(Action<CompPowerPlant>), apply);
                harmony.Patch(target, postfix: new HarmonyMethod(
                    typeof(GenetronLinkablesCompatibility), nameof(ApplyLinkedFactor)));
                Log.Message("[GG Diagnostics] VQE Genetron output now uses Even More Linkables Reupload's linked power factor.");
                if (ModsConfig.IsActive(IceyBridgePackageId))
                    Log.Warning("[GG Diagnostics] Turn off 'VQE The Generator + Even More Linkables Compatibility Patch'. "
                        + "It targets the original Even More Linkables assembly, errors every tick with the reupload, "
                        + "and its job is now covered here.");
            }
            catch (Exception error)
            {
                applyFactor = null;
                if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Log.Warning("[GG Diagnostics] VQE Genetron linkables compatibility skipped: " + error);
            }
        }

        internal static void ApplyLinkedFactor(CompPowerPlant __instance)
        {
            if (applyFactor == null || __instance == null || __instance.PowerOutput == 0f) return;
            applyFactor(__instance);
        }
    }
}
