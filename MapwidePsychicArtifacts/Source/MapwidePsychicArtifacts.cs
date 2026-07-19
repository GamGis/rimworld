using HarmonyLib;
using Verse;

namespace MapwidePsychicArtifacts
{
    [StaticConstructorOnStartup]
    public static class MapwidePsychicArtifactsBootstrap
    {
        public const string HarmonyId = "gg.mapwidepsychicartifacts";

        static MapwidePsychicArtifactsBootstrap()
        {
            new Harmony(HarmonyId).PatchAll(typeof(MapwidePsychicArtifactsBootstrap).Assembly);
        }
    }
}
