using HarmonyLib;
using Verse;

namespace GravshipGarden
{
    // Harmony 부트스트랩. 게임 시작 시 모든 패치 적용.
    [StaticConstructorOnStartup]
    public static class GravshipGardenMod
    {
        static GravshipGardenMod()
        {
            new Harmony("GG.gravshipGarden").PatchAll();
        }
    }
}
