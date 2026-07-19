using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    /// <summary>
    /// Allows MechLovers mechanoid relationships to expose a safe opinion value.
    /// Important: do NOT call ThoughtHandler.TotalOpinionOffset(other) when either side is a mechanoid.
    /// Several vanilla social thought workers, such as ThoughtWorker_Joyous, assume ordinary humanlike/flesh pawns.
    /// </summary>
    public static class Patch_OpinionOf
    {
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, Pawn>("pawn");

        public static void Postfix(Pawn_RelationsTracker __instance, Pawn other, ref int __result)
        {
            Pawn me;
            try
            {
                me = PawnRef(__instance);
            }
            catch
            {
                return;
            }

            if (!MechSocialOpinionUtil.ShouldHandleOpinionPair(me, other)) return;

            // Override the vanilla zero/blocked result for mech pairs, but compute it without vanilla social thoughts.
            __result = MechSocialOpinionUtil.ComputeSafeOpinion(me, other);
        }
    }
}
