using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace GGLoadDiagnostics.Compatibility
{
    [StaticConstructorOnStartup]
    internal static class EuterpeLovinCandidatesBootstrap
    {
        static EuterpeLovinCandidatesBootstrap() { EuterpeLovinCandidatesCompatibility.Install(); }
    }

    // Intimacy (LovelyDovey.Sex.WithEuterpe) 1.7 added a reachability filter to
    // SexUtilities.GetAllLovinCandidatesForPawn, but it removes items from the list it is
    // enumerating, so every call with a reachable colonist throws "Collection was modified" out of
    // the think tree. It also removes the reachable pawns instead of the unreachable ones, and the
    // list it edits is the map's shared FreeColonistsSpawned cache. The replacement builds its own
    // list of reachable colonists and then applies the mod's partner seeking setting unchanged.
    internal static class EuterpeLovinCandidatesCompatibility
    {
        internal const string Owner = "GG.LoadDiagnostics.EuterpeLovinCandidates";
        private const string PackageId = "LovelyDovey.Sex.WithEuterpe";

        private static FieldInfo settingsField;
        private static FieldInfo priorityField;

        internal static void Install()
        {
            if (!ModsConfig.IsActive(PackageId)) return;
            var harmony = new Harmony(Owner);
            MethodInfo target = null;
            try
            {
                Type utilities = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.SexUtilities");
                Type mod = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.IntimacyALovinExpansion");
                Type settings = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.IntimacySettings");
                if (utilities == null || mod == null || settings == null) return;

                target = AccessTools.Method(utilities, "GetAllLovinCandidatesForPawn", new[] { typeof(Pawn) });
                settingsField = AccessTools.Field(mod, "settings");
                priorityField = AccessTools.Field(settings, "lovinPartnerSeekingPriority");
                if (target == null || target.ReturnType != typeof(List<Pawn>)
                    || settingsField == null || !settingsField.IsStatic || priorityField == null || !priorityField.FieldType.IsEnum)
                    throw new NotSupportedException("Unexpected Intimacy lovin candidate shape.");
                if (Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true) return;

                harmony.Patch(target, prefix: new HarmonyMethod(typeof(EuterpeLovinCandidatesCompatibility), nameof(Prefix)));
            }
            catch (Exception exception)
            {
                if (target != null) harmony.Unpatch(target, HarmonyPatchType.All, Owner);
                Log.Warning("[GGLoadDiagnostics] Intimacy lovin candidate compatibility skipped: " + exception);
            }
        }

        // Same values as IntimacySettings.LovinPartnerSeekingPriorities: Best, Closest, Random.
        private static int SeekingPriority()
        {
            object settings = settingsField.GetValue(null);
            return settings == null ? 0 : Convert.ToInt32(priorityField.GetValue(settings));
        }

        internal static bool Prefix(Pawn asker, ref List<Pawn> __result)
        {
            var list = new List<Pawn>();
            List<Pawn> colonists = asker?.Map?.mapPawns.FreeColonistsSpawned;
            if (colonists != null)
                foreach (Pawn pawn in colonists)
                    if (pawn == asker || asker.CanReach(pawn, PathEndMode.Touch, Danger.Some))
                        list.Add(pawn);

            switch (SeekingPriority())
            {
                case 0:
                    list = list.OrderByDescending(p => asker.relations.OpinionOf(p)).ToList();
                    break;
                case 1:
                    list = list.OrderBy(p => p.Position.DistanceTo(asker.Position)).ToList();
                    break;
                case 2:
                    list.Shuffle();
                    break;
            }
            __result = list;
            return false;
        }
    }
}
