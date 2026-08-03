using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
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
            parms.points = roster.Sum(kind => kind?.combatPower ?? 0f);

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

        public static bool TrySpawnBudgetedEdgeAssault(
            Map map,
            Faction faction,
            PawnKindDef requiredKind,
            float totalPoints,
            TaggedString letterLabel,
            TaggedString letterText,
            out List<Pawn> spawnedPawns,
            out Pawn requiredPawn)
        {
            spawnedPawns = new List<Pawn>();
            requiredPawn = null;

            // 제거된 맵이 넘어오면 진입 칸을 찾는 단계에서 pathGrid 가 null 이라 NullReferenceException 이 난다.
            // 호출부가 캐시한 맵을 넘기므로 여기서도 한 번 더 막는다.
            if (!MaidnoidMapValidity.Exists(map)
                || faction == null
                || totalPoints <= 0f)
            {
                return false;
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    map);
            parms.faction = faction;
            parms.forced = true;
            parms.points = Mathf.Max(
                totalPoints,
                requiredKind?.combatPower ?? 0f);
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;

            if (!parms.raidArrivalMode.Worker
                .TryResolveRaidSpawnCenter(parms))
            {
                return false;
            }

            try
            {
                if (requiredKind != null)
                {
                    requiredPawn =
                        PawnGenerator.GeneratePawn(
                            requiredKind,
                            faction);
                    spawnedPawns.Add(requiredPawn);
                }

                float remainingPoints = Mathf.Max(
                    0f,
                    totalPoints
                        - (requiredKind?.combatPower ?? 0f));
                AddBudgetedRetinue(
                    faction,
                    parms,
                    requiredKind,
                    remainingPoints,
                    spawnedPawns);

                if (spawnedPawns.Count == 0)
                {
                    return false;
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
                requiredPawn = null;
                Log.Error(
                    "[Maidnoid Adventures] Budgeted raid spawn failed: "
                    + exception);
                return false;
            }
        }

        private static void AddBudgetedRetinue(
            Faction faction,
            IncidentParms incidentParms,
            PawnKindDef excludedKind,
            float points,
            List<Pawn> pawns)
        {
            if (points <= 0f)
            {
                return;
            }

            var groupParms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = incidentParms.target.Tile,
                faction = faction,
                // 종류별 최대 비용은 남은 예산이 아니라 원래 습격 규모로
                // 판정해야 한다. 실제 선택 예산은 아래 Choose 호출의 첫
                // 인자로 따로 전달한다.
                points = incidentParms.points,
                inhabitants = false,
                generateFightersOnly = true,
                dontUseSingleUseRocketLaunchers = false,
                raidStrategy = incidentParms.raidStrategy
            };

            if (!PawnGroupMakerUtility.TryGetRandomPawnGroupMaker(
                    groupParms,
                    out PawnGroupMaker sourceMaker,
                    true))
            {
                return;
            }

            List<PawnGenOption> filteredOptions =
                sourceMaker.options?
                    .Where(option =>
                        option?.kind != null
                        && option.kind != excludedKind
                        && !option.kind.factionLeader)
                    .ToList();
            if (filteredOptions.NullOrEmpty())
            {
                return;
            }

            foreach (PawnGenOptionWithXenotype option
                     in PawnGroupMakerUtility
                         .ChoosePawnGenOptionsByPoints(
                             points,
                             filteredOptions,
                             groupParms))
            {
                Pawn pawn =
                    PawnGenerator.GeneratePawn(
                        option.Option.kind,
                        faction);
                if (pawn != null)
                {
                    pawns.Add(pawn);
                }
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
