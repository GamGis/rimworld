using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidFixedRaidUtility
    {
        public static bool TrySpawnEdgeAssault(
            Map map,
            Faction faction,
            IReadOnlyList<PawnKindDef> roster,
            TaggedString letterLabel,
            TaggedString letterText,
            out List<Pawn> spawnedPawns)
        {
            spawnedPawns = new List<Pawn>();
            if (map == null
                || faction == null
                || roster == null
                || roster.Count == 0)
            {
                return false;
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    map);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;

            if (!parms.raidArrivalMode.Worker
                .TryResolveRaidSpawnCenter(parms))
            {
                return false;
            }

            try
            {
                for (int index = 0; index < roster.Count; index++)
                {
                    PawnKindDef kind = roster[index];
                    if (kind == null)
                    {
                        CleanupGeneratedPawns(spawnedPawns);
                        spawnedPawns.Clear();
                        return false;
                    }

                    spawnedPawns.Add(
                        PawnGenerator.GeneratePawn(kind, faction));
                }

                parms.raidArrivalMode.Worker.Arrive(
                    spawnedPawns,
                    parms);
                parms.raidStrategy.Worker.MakeLords(
                    parms,
                    spawnedPawns);

                Find.LetterStack?.ReceiveLetter(
                    letterLabel,
                    letterText,
                    LetterDefOf.ThreatBig,
                    new TargetInfo(parms.spawnCenter, map));
                return true;
            }
            catch (Exception exception)
            {
                CleanupGeneratedPawns(spawnedPawns);
                spawnedPawns.Clear();
                Log.Error(
                    "[Maidnoid Adventures] Fixed raid spawn failed: "
                    + exception);
                return false;
            }
        }

        private static void CleanupGeneratedPawns(List<Pawn> pawns)
        {
            for (int index = pawns.Count - 1; index >= 0; index--)
            {
                Pawn pawn = pawns[index];
                if (pawn != null && !pawn.Destroyed)
                {
                    pawn.Destroy(DestroyMode.Vanish);
                }
            }
        }
    }
}
