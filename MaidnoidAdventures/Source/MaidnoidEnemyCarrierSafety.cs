using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Campaign enemy rosters deliberately avoid carrier maidnoids. This
    /// guard also protects old saves and already-generated quest pawns: a
    /// hostile carrier belonging to either MA faction cannot execute the
    /// vanilla automatic release action. Player-owned and third-party
    /// carriers retain their original behavior.
    /// </summary>
    internal static class MaidnoidEnemyCarrierSafety
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";

        public static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(CompMechCarrier),
                nameof(CompMechCarrier.TrySpawnPawns));
            MethodInfo prefix = AccessTools.Method(
                typeof(MaidnoidEnemyCarrierSafety),
                nameof(TrySpawnPawnsPrefix));
            if (harmony == null || target == null || prefix == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Campaign enemy mech-carrier "
                    + "safety target was unavailable; the guard was "
                    + "skipped.");
                return;
            }

            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
        }

        private static bool TrySpawnPawnsPrefix(CompMechCarrier __instance)
        {
            Pawn carrier = __instance?.parent as Pawn;
            string factionDefName = carrier?.Faction?.def?.defName;
            return factionDefName != UnicaFactionDefName
                && factionDefName != ShenlongFactionDefName;
        }
    }
}
