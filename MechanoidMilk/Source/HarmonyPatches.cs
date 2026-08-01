using HarmonyLib;
using Verse;

namespace MechanoidMilk
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            var harmony = new Harmony("gamgi.mechanoidmilk");
            harmony.PatchAll();
            Log.Message("[MechanoidMilk] Harmony patches applied.");
        }
    }

    /// <summary>
    /// Postfix on Pawn.GetInspectString to show milking status on registered mechanoids.
    /// Shows "Next milking: X.X days" or "Ready to milk" on the inspect panel.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    public static class Patch_Pawn_GetInspectString
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, ref string __result)
        {
            string status = MilkingStatusUtility.GetStatus(__instance);
            if (status.NullOrEmpty())
            {
                return;
            }

            __result = __result.NullOrEmpty() ? status : __result + "\n" + status;
        }
    }
}
