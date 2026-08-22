using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    [HarmonyPatch(
        typeof(Building_MechGestator),
        nameof(Building_MechGestator.Notify_FormingCompleted))]
    internal static class Patch_BuildingMechGestator_ShepherdiOriginal
    {
        private const string RecipeDefName =
            "MaidnoidAdventures_GestateOriginalShepherdi";

        private static void Prefix(
            Building_MechGestator __instance,
            out bool __state)
        {
            __state = __instance?.ActiveMechBill?.recipe?.defName
                == RecipeDefName;
        }

        private static void Postfix(
            Building_MechGestator __instance,
            bool __state)
        {
            if (!__state)
            {
                return;
            }

            Pawn shepherdi = __instance?.GestatingMech;
            if (shepherdi == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] Original Shepherdi gestation "
                    + "completed without a generated pawn.");
                return;
            }

            MaidnoidChapterSixUtility.NotifyOriginalGestationCompleted(
                __instance,
                shepherdi);
        }
    }
}
