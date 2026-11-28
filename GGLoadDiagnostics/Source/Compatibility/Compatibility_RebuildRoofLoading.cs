using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace SpeciesDiversity
{
    [StaticConstructorOnStartup]
    internal static class RebuildRoofLoadingBootstrap
    {
        static RebuildRoofLoadingBootstrap()
        {
            RebuildRoofLoadingCompatibility.Install();
        }
    }

    // RoofGrid.SetRoof also runs while Scribe is constructing that grid. ReBuild
    // must not query the map's components/grids at that point. Its glass-wall
    // PostSpawnSetup owns the initial cache build after deserialization; normal
    // roof edits keep the original callback. No second cache or update loop.
    internal static class RebuildRoofLoadingCompatibility
    {
        private const string HarmonyId = "GG.SpeciesDiversity.RebuildRoofLoading";
        private const string PackageId = "ReBuild.COTR.DoorsAndCorners";

        internal static void Install()
        {
            if (!ModsConfig.IsActive(PackageId)) return;
            var harmony = new Harmony(HarmonyId);
            MethodInfo target = null;
            try
            {
                Type type = AccessTools.TypeByName("ReBuildDoorsAndCorners.RoofGrid_SetRoof_Patch");
                target = type == null ? null : AccessTools.DeclaredMethod(type, "Postfix",
                    new[] { typeof(RoofGrid), typeof(IntVec3), typeof(RoofDef), typeof(Map) });
                if (target == null || !target.IsStatic || target.ReturnType != typeof(void))
                    throw new NotSupportedException("Unexpected ReBuild roof callback signature.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(HarmonyId) == true) return;
                harmony.Patch(target, prefix: new HarmonyMethod(
                    typeof(RebuildRoofLoadingCompatibility), nameof(ShouldRunRoofChanged)));
            }
            catch (Exception exception)
            {
                if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
                Log.Warning("[RimNeighbors] ReBuild roof-loading compatibility skipped: " + exception);
            }
        }

        internal static bool ShouldRunRoofChanged()
        {
            return Scribe.mode != LoadSaveMode.LoadingVars;
        }
    }
}
