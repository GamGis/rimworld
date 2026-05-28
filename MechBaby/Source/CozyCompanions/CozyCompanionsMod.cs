using Verse;
using HarmonyLib;

namespace CozyCompanions
{
    [StaticConstructorOnStartup]
    public static class CozyCompanionsMod
    {
        static CozyCompanionsMod()
        {
            Harmony harmony = new Harmony("gamgi.cozycompanions");
            harmony.PatchAll();

            Log.Message("[CozyCompanions] Harmony patches applied.");
        }
    }
}
