using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace GGLoadDiagnostics.Compatibility
{
    [StaticConstructorOnStartup]
    internal static class ElderDragonLoverGuardBootstrap
    {
        static ElderDragonLoverGuardBootstrap() { ElderDragonLoverGuardCompatibility.Install(); }
    }

    // Guard the optional mod's callback, not the vanilla romance/damage systems.
    // Mechs without a relation tracker cannot have a partner to protect. All
    // tracked victims, including non-humanlike mod pawns, retain the original.
    internal static class ElderDragonLoverGuardCompatibility
    {
        internal const string Owner = "GG.LoadDiagnostics.ElderDragonLoverGuard";
        private const string PackageId = "Minaduk1.ElderDragonMaid";

        internal static void Install()
        {
            if (!ModsConfig.IsActive(PackageId)) return;
            var harmony = new Harmony(Owner);
            MethodInfo target = null;
            try
            {
                Type type = AccessTools.TypeByName("ElderDragonMaid.Patch_LoverGuard");
                target = type == null ? null : AccessTools.DeclaredMethod(type, "Postfix",
                    new[] { typeof(Pawn), typeof(DamageInfo), typeof(float) });
                if (target == null || !target.IsStatic || target.ReturnType != typeof(void))
                    throw new NotSupportedException("Optional Elder Dragon Maid lover-guard callback changed.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true) return;
                harmony.Patch(target, prefix: new HarmonyMethod(
                    typeof(ElderDragonLoverGuardCompatibility), nameof(HasRelationshipTracker)));
                Log.Message("[GG Diagnostics] Elder Dragon Maid lover protection skips victims without relationship data.");
            }
            catch (Exception error)
            {
                if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Log.Warning("[GG Diagnostics] Elder Dragon Maid lover-guard compatibility skipped: " + error);
            }
        }

        internal static bool HasRelationshipTracker(Pawn __0) => __0?.relations != null;
    }
}
