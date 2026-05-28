using System.Reflection;
using HarmonyLib;
using Verse;

namespace MechBaby
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches
    {
        static HarmonyPatches()
        {
            Harmony harmony = new Harmony("GG.mechBaby");
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.Message("[MechBaby] Harmony 패치 적용 완료");
        }
    }
}
