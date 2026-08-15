using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Auto Drop Shield Belts displays a mote after moving a shield belt.
    /// Pawn equipment is also generated before a pawn is spawned, where no map
    /// exists yet. Keep the apparel behavior and suppress only that premature mote.
    /// </summary>
    internal static class AutoDropShieldBeltsCompatibility
    {
        private const string ExtensionsTypeName =
            "AutoDropShieldBelts.Utils.Extensions";

        public static void TryInstall(Harmony harmony)
        {
            Type extensionsType = AccessTools.TypeByName(ExtensionsTypeName);
            if (extensionsType == null)
            {
                return;
            }

            MethodInfo throwText = AccessTools.Method(
                extensionsType,
                "ThrowText",
                new[] { typeof(Pawn), typeof(string) });
            if (throwText == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Auto Drop Shield Belts is active, "
                    + "but its ThrowText(Pawn, string) method was not found. "
                    + "The pawn-generation compatibility guard was skipped.");
                return;
            }

            harmony.Patch(
                throwText,
                prefix: new HarmonyMethod(
                    typeof(AutoDropShieldBeltsCompatibility),
                    nameof(AllowThrowTextPrefix)));
        }

        private static bool AllowThrowTextPrefix(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && pawn.Map != null;
        }
    }
}
