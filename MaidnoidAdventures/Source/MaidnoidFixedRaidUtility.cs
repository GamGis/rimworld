using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MaidnoidAdventures
{
    internal enum MaidnoidRaidArrivalPolicy
    {
        EdgeWalkIn,
        EdgeDropGroups
    }

    internal static class MaidnoidRaidArrivalUtility
    {
        private const string EdgeDropGroupsDefName = "EdgeDropGroups";

        // A successful drop-pod incident owns pawns before they are Spawned.
        // Keep collection semantics shared by arrival and victory accounting.
        public static void CollectMapPawns(Map map, List<Pawn> pawns)
        {
            pawns.Clear();
            if (!MaidnoidMapValidity.Exists(map))
            {
                return;
            }
            ThingOwnerUtility.GetAllThingsRecursively(
                map, ThingRequest.ForGroup(ThingRequestGroup.Pawn), pawns,
                allowUnreal: true, passCheck: null, alsoGetSpawnedThings: true);
        }

        public static PawnsArrivalModeDef ResolveDef(
            MaidnoidRaidArrivalPolicy policy)
        {
            if (policy == MaidnoidRaidArrivalPolicy.EdgeDropGroups)
            {
                PawnsArrivalModeDef dropGroups =
                    DefDatabase<PawnsArrivalModeDef>.GetNamedSilentFail(
                        EdgeDropGroupsDefName);
                if (dropGroups != null)
                {
                    return dropGroups;
                }
            }

            return PawnsArrivalModeDefOf.EdgeWalkIn;
        }

        public static bool TryResolveForManualRaid(
            IncidentParms parms,
            MaidnoidRaidArrivalPolicy policy)
        {
            parms.raidArrivalMode = ResolveDef(policy);
            if (parms.raidArrivalMode?.Worker
                    ?.TryResolveRaidSpawnCenter(parms) == true)
            {
                return true;
            }

            if (parms.raidArrivalMode == PawnsArrivalModeDefOf.EdgeWalkIn)
            {
                return false;
            }

            parms.spawnCenter = IntVec3.Invalid;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            return parms.raidArrivalMode.Worker
                .TryResolveRaidSpawnCenter(parms);
        }
    }

    internal static class MaidnoidFixedRaidUtility
    {
        public static bool TrySpawnBudgetedDefendersWithExistingPawn(
            Map map,
            Faction faction,
            Pawn requiredPawn,
            float totalPoints,
            IntVec3 baseCenter,
            out List<Pawn> spawnedPawns)
        {
            spawnedPawns = new List<Pawn>();
            if (!MaidnoidMapValidity.Exists(map)
                || faction == null
                || requiredPawn == null
                || requiredPawn.Dead
                || requiredPawn.Destroyed
                || requiredPawn.Spawned
                || requiredPawn.Faction != faction
                || !baseCenter.InBounds(map))
            {
                return false;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(
                IncidentCategoryDefOf.ThreatBig,
                map);
            parms.faction = faction;
            parms.forced = true;
            parms.points = Mathf.Max(
                totalPoints,
                requiredPawn.kindDef?.combatPower ?? 0f);
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;

            bool removedFromWorld = false;
            try
            {
                if (Find.WorldPawns?.Contains(requiredPawn) == true)
                {
                    Find.WorldPawns.RemovePawn(requiredPawn);
                    removedFromWorld = true;
                }

                spawnedPawns.Add(requiredPawn);
                float remainingPoints = Mathf.Max(
                    0f,
                    parms.points
                        - (requiredPawn.kindDef?.combatPower ?? 0f));
                AddBudgetedRetinue(
                    faction,
                    parms,
                    requiredPawn.kindDef,
                    remainingPoints,
                    spawnedPawns);

                for (int index = 0; index < spawnedPawns.Count; index++)
                {
                    Pawn pawn = spawnedPawns[index];
                    IntVec3 cell = CellFinder.FindNoWipeSpawnLocNear(
                        baseCenter,
                        map,
                        pawn.def,
                        Rot4.Random,
                        14);
                    if (!cell.IsValid)
                    {
                        throw new InvalidOperationException(
                            "No valid joint-garrison spawn cell.");
                    }

                    GenSpawn.Spawn(
                        pawn,
                        cell,
                        map,
                        Rot4.Random,
                        WipeMode.Vanish);
                }

                LordMaker.MakeNewLord(
                    faction,
                    new LordJob_DefendBase(
                        faction,
                        baseCenter,
                        120000,
                        attackWhenPlayerBecameEnemy: false),
                    map,
                    spawnedPawns);
                return true;
            }
            catch (Exception exception)
            {
                for (int index = spawnedPawns.Count - 1; index >= 0; index--)
                {
                    Pawn pawn = spawnedPawns[index];
                    if (pawn == requiredPawn)
                    {
                        continue;
                    }

                    if (pawn != null && !pawn.Destroyed)
                    {
                        pawn.Destroy(DestroyMode.Vanish);
                    }
                }

                if (!requiredPawn.Destroyed && !requiredPawn.Dead)
                {
                    if (requiredPawn.Spawned)
                    {
                        requiredPawn.DeSpawn(DestroyMode.Vanish);
                    }

                    if ((removedFromWorld
                            || Find.WorldPawns?.Contains(requiredPawn) != true)
                        && Find.WorldPawns != null)
                    {
                        Find.WorldPawns.PassToWorld(
                            requiredPawn,
                            PawnDiscardDecideMode.KeepForever);
                    }
                }

                spawnedPawns.Clear();
                Log.Error(
                    "[Maidnoid Adventures] Joint garrison spawn failed: "
                    + exception);
                return false;
            }
        }

        public static bool TrySpawnBudgetedAssaultWithExistingPawn(
            Map map,
            Faction faction,
            Pawn requiredPawn,
            float totalPoints,
            MaidnoidRaidArrivalPolicy arrivalPolicy,
            out List<Pawn> spawnedPawns)
        {
            spawnedPawns = new List<Pawn>();
            if (!MaidnoidMapValidity.Exists(map)
                || faction == null
                || requiredPawn == null
                || requiredPawn.Dead
                || requiredPawn.Destroyed
                || requiredPawn.Spawned
                || requiredPawn.Faction != faction)
            {
                return false;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(
                IncidentCategoryDefOf.ThreatBig,
                map);
            parms.faction = faction;
            parms.forced = true;
            parms.points = Mathf.Max(
                totalPoints,
                requiredPawn.kindDef?.combatPower ?? 0f);
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.canKidnap = false;
            parms.canSteal = false;
            parms.canTimeoutOrFlee = false;
            PawnsArrivalModeDef requestedArrival =
                MaidnoidRaidArrivalUtility.ResolveDef(arrivalPolicy);
            if (!MaidnoidRaidArrivalUtility.TryResolveForManualRaid(
                    parms,
                    arrivalPolicy))
            {
                return false;
            }

            // 6장 대표는 "강하대와 함께 내려오는 인물"이라는 장면 자체가
            // 서사 조건이다. 일반 고정 습격의 안전 폴백과 달리, 이 경로는
            // 강하 위치를 못 잡으면 보행으로 바꾸지 않고 다음 주기에 재시도한다.
            if (arrivalPolicy == MaidnoidRaidArrivalPolicy.EdgeDropGroups
                && parms.raidArrivalMode != requestedArrival)
            {
                return false;
            }

            bool removedFromWorld = false;
            try
            {
                if (Find.WorldPawns?.Contains(requiredPawn) == true)
                {
                    Find.WorldPawns.RemovePawn(requiredPawn);
                    removedFromWorld = true;
                }

                spawnedPawns.Add(requiredPawn);
                float remainingPoints = Mathf.Max(
                    0f,
                    parms.points
                        - (requiredPawn.kindDef?.combatPower ?? 0f));
                AddBudgetedRetinue(
                    faction,
                    parms,
                    requiredPawn.kindDef,
                    remainingPoints,
                    spawnedPawns);

                parms.raidArrivalMode.Worker.Arrive(spawnedPawns, parms);
                parms.raidStrategy.Worker.MakeLords(parms, spawnedPawns);
                return true;
            }
            catch (Exception exception)
            {
                for (int index = spawnedPawns.Count - 1; index >= 0; index--)
                {
                    Pawn pawn = spawnedPawns[index];
                    if (pawn == requiredPawn)
                    {
                        continue;
                    }

                    if (pawn != null && !pawn.Destroyed)
                    {
                        pawn.Destroy(DestroyMode.Vanish);
                    }
                }

                if (!requiredPawn.Destroyed && !requiredPawn.Dead)
                {
                    if (requiredPawn.Spawned)
                    {
                        requiredPawn.DeSpawn(DestroyMode.Vanish);
                    }

                    if ((removedFromWorld
                            || Find.WorldPawns?.Contains(requiredPawn) != true)
                        && Find.WorldPawns != null)
                    {
                        Find.WorldPawns.PassToWorld(
                            requiredPawn,
                            PawnDiscardDecideMode.KeepForever);
                    }
                }

                spawnedPawns.Clear();
                Log.Error(
                    "[Maidnoid Adventures] Existing-leader raid spawn failed: "
                    + exception);
                return false;
            }
        }

        public static bool TrySpawnEdgeAssault(
            Map map,
            Faction faction,
            IReadOnlyList<PawnKindDef> roster,
            TaggedString letterLabel,
            TaggedString letterText,
            out List<Pawn> spawnedPawns)
        {
            return TrySpawnAssault(
                map,
                faction,
                roster,
                MaidnoidRaidArrivalPolicy.EdgeWalkIn,
                letterLabel,
                letterText,
                out spawnedPawns);
        }

        public static bool TrySpawnAssault(
            Map map,
            Faction faction,
            IReadOnlyList<PawnKindDef> roster,
            MaidnoidRaidArrivalPolicy arrivalPolicy,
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
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.points = roster.Sum(kind => kind?.combatPower ?? 0f);

            if (!MaidnoidRaidArrivalUtility.TryResolveForManualRaid(
                    parms,
                    arrivalPolicy))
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

            List<PawnGenOptionWithXenotype> selectedOptions =
                PawnGroupMakerUtility
                    .ChoosePawnGenOptionsByPoints(
                        points,
                        filteredOptions,
                        groupParms)
                    .ToList();
            List<PawnKindDef> selectedKinds = ExtractSelectedKinds(
                selectedOptions);
            for (int index = 0; index < selectedKinds.Count; index++)
            {
                Pawn pawn =
                    PawnGenerator.GeneratePawn(
                        selectedKinds[index],
                        faction);
                if (pawn != null)
                {
                    pawns.Add(pawn);
                }
            }
        }

        private static List<PawnKindDef> ExtractSelectedKinds(
            IReadOnlyList<PawnGenOptionWithXenotype> selectedOptions)
        {
            var result = new List<PawnKindDef>();
            if (selectedOptions == null)
            {
                return result;
            }

            for (int index = 0; index < selectedOptions.Count; index++)
            {
                PawnKindDef kind = selectedOptions[index].Option?.kind;
                if (kind != null)
                {
                    result.Add(kind);
                }
            }

            return result;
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
