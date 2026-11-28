using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GravshipGarden
{
    internal static class GardenConstructionScope
    {
        internal static bool Applies(Thing thing)
        {
            var terrain = thing?.def?.entityDefToBuild as TerrainDef;
            return (thing is Blueprint || thing is Frame) && terrain != null
                && Patch_GravshipSoilUnderGrid.OurTerrains.Contains(terrain.defName);
        }
    }

    // Revalidate pending blueprints/frames, not just the original placement click.
    [HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanConstruct),
        new[] { typeof(Thing), typeof(Pawn), typeof(bool), typeof(bool), typeof(JobDef) })]
    internal static class Patch_ConnectedGardenCanConstruct
    {
        private static void Postfix(Thing t, ref bool __result)
        {
            if (!__result || !GardenConstructionScope.Applies(t)) return;
            AcceptanceReport report = GravshipGardenArea.AllowsConstruction(t.Position, t.Map);
            if (!report.Accepted)
            {
                __result = false;
                JobFailReason.Is(report.Reason);
            }
        }
    }

    // Final transaction guard: keep the frame/materials; never delete old terrain,
    // crops or resources if a core/roof changed after a job was assigned.
    [HarmonyPatch(typeof(Frame), nameof(Frame.CompleteConstruction))]
    internal static class Patch_ConnectedGardenCompleteConstruction
    {
        private static bool Prefix(Frame __instance)
            => !GardenConstructionScope.Applies(__instance)
                || GravshipGardenArea.AllowsConstruction(__instance.Position, __instance.Map).Accepted;
    }
}
