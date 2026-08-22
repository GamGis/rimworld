using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Projects MA's saved exclusive bond into the pawn inspect text. The
    /// save owner remains MaidnoidAffinityWorldComponent; no PawnRelationDef
    /// is created, so human romance and servant-AI call sites stay closed.
    /// </summary>
    internal static class MaidnoidExclusiveBondPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.GetInspectString));
            MethodInfo postfix = AccessTools.Method(
                typeof(MaidnoidExclusiveBondPatches),
                nameof(GetInspectStringPostfix));
            if (target != null && postfix != null)
            {
                harmony.Patch(
                    target,
                    postfix: new HarmonyMethod(postfix));
            }
        }

        private static void GetInspectStringPostfix(
            Pawn __instance,
            ref string __result)
        {
            if (__instance == null
                || !MaidnoidAffinityProfiles.TryGet(
                    __instance,
                    out MaidnoidAffinityProfile profile))
            {
                return;
            }

            MaidnoidExclusiveBondRecord bond =
                MaidnoidAffinityUtility.Progress
                    ?.GetExclusiveBond(profile);
            if (bond == null)
            {
                return;
            }

            Pawn currentController =
                MechanitorUtility.GetOverseer(__instance);
            bool active = currentController != null
                && currentController.thingIDNumber
                    == bond.ColonistThingId;
            string controllerLabel = bond.ColonistLabel.NullOrEmpty()
                ? "MaidnoidAdventures_Exclusive_Unknown".Translate()
                : bond.ColonistLabel;
            string line = active
                ? "MaidnoidAdventures_Exclusive_Inspect_Active"
                    .Translate(controllerLabel)
                : "MaidnoidAdventures_Exclusive_Inspect_Inactive"
                    .Translate(controllerLabel);
            if (!__result.NullOrEmpty())
            {
                __result += "\n";
            }

            __result += line;
        }
    }
}
