using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // Called only when a scripted outpost map is generated. This is not a
    // global pawn scan or a new owner for Hound's persistent identity.
    internal static class MaidnoidSortieHoundRecurrence
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";

        public static Pawn Acquire(Map map, Faction faction)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (map == null || faction?.def?.defName != UnicaFactionDefName
                || progress?.IsScenario != true || Find.WorldPawns == null)
            {
                return null;
            }

            Pawn hound = progress.SortieHound ?? FindLegacyHound();
            if (hound != null)
            {
                // A prisoner belongs to the player's existing story. Never
                // steal or silently duplicate him for an enemy outpost.
                if (hound.Dead || hound.Destroyed
                    || hound.IsPrisonerOfColony
                    || hound.Faction != faction
                    || (hound.Spawned && hound.Map != map)
                    || (!hound.Spawned
                        && !Find.WorldPawns.Contains(hound)))
                {
                    return null;
                }

                if (!hound.Spawned)
                {
                    HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(
                        hound);
                    if (hound.Downed)
                    {
                        // Only the off-map hostile is reset if exceptional
                        // injuries still prevent a later scripted battle.
                        hound.health.Reset();
                    }
                }

                MaidnoidSortieForemanIdentity.Assign(hound);
                EnsureTough(hound);
                MaidnoidEnemyCommandUtility.EnsureEnemyCommandImplant(hound);
                MaidnoidSortieHoundEscape.ProtectAndRemember(hound);
                // Death drops the old outfit and weapon on the battlefield.
                // Re-arm the same pawn only when he returns without gear.
                var gearRequest = new PawnGenerationRequest(
                    hound.kindDef, faction);
                if (hound.apparel?.WornApparelCount == 0)
                {
                    PawnApparelGenerator.GenerateStartingApparelFor(
                        hound, gearRequest);
                }
                if (hound.equipment?.Primary == null)
                {
                    PawnWeaponGenerator.TryGenerateWeaponFor(
                        hound, gearRequest);
                }
                return hound;
            }

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(
                MaidnoidSortieForemanIdentity.HoundKindDefName);
            if (kind == null)
            {
                return null;
            }

            hound = PawnGenerator.GeneratePawn(kind, faction);
            MaidnoidSortieForemanIdentity.Assign(hound);
            MaidnoidSortieHoundEscape.ProtectAndRemember(hound);
            return hound;
        }

        private static Pawn FindLegacyHound()
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (MaidnoidSortieForemanIdentity.IsNamedHound(pawn))
                {
                    return pawn;
                }
            }

            return null;
        }

        private static void EnsureTough(Pawn pawn)
        {
            TraitDef tough = DefDatabase<TraitDef>.GetNamedSilentFail("Tough");
            if (tough != null && pawn.story?.traits != null
                && !pawn.story.traits.HasTrait(tough))
            {
                pawn.story.traits.GainTrait(
                    new Trait(tough, 0, true),
                    suppressConflicts: true);
            }
        }
    }
}
