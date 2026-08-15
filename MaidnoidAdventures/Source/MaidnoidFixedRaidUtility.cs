using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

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

    internal sealed class MaidnoidRaidRosterPolicy
    {
        private readonly Dictionary<string, int> maximumCounts;
        private readonly string[] overflowFillerDefNames;

        public static MaidnoidRaidRosterPolicy UnicaRecoveryTeam { get; } =
            new MaidnoidRaidRosterPolicy(
                new Dictionary<string, int>
                {
                    { "Mech_Harvester", 1 }
                },
                "Mech_Marinecrew",
                "MaidnoidAdventures_UnicaSalvageGunner");

        private MaidnoidRaidRosterPolicy(
            Dictionary<string, int> maximumCounts,
            params string[] overflowFillerDefNames)
        {
            this.maximumCounts = maximumCounts;
            this.overflowFillerDefNames = overflowFillerDefNames;
        }

        public int MaximumCount(PawnKindDef kind)
        {
            if (kind != null
                && maximumCounts.TryGetValue(
                    kind.defName,
                    out int maximum))
            {
                return maximum;
            }

            return int.MaxValue;
        }

        public PawnGenOption FindOverflowFiller(
            IReadOnlyList<PawnGenOption> options)
        {
            if (options == null)
            {
                return null;
            }

            for (int nameIndex = 0;
                 nameIndex < overflowFillerDefNames.Length;
                 nameIndex++)
            {
                string defName = overflowFillerDefNames[nameIndex];
                for (int optionIndex = 0;
                     optionIndex < options.Count;
                     optionIndex++)
                {
                    PawnGenOption option = options[optionIndex];
                    if (option?.kind?.defName == defName)
                    {
                        return option;
                    }
                }
            }

            return options
                .Where(option =>
                    option?.kind != null
                    && MaximumCount(option.kind) == int.MaxValue)
                .OrderBy(option => option.Cost)
                .FirstOrDefault();
        }
    }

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
            MaidnoidRaidRosterPolicy rosterPolicy,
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
                    rosterPolicy,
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
            MaidnoidRaidRosterPolicy rosterPolicy,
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
            List<PawnKindDef> selectedKinds = ApplyRosterPolicy(
                selectedOptions,
                filteredOptions,
                rosterPolicy);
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

        private static List<PawnKindDef> ApplyRosterPolicy(
            IReadOnlyList<PawnGenOptionWithXenotype> selectedOptions,
            IReadOnlyList<PawnGenOption> availableOptions,
            MaidnoidRaidRosterPolicy policy)
        {
            var result = new List<PawnKindDef>();
            if (selectedOptions == null)
            {
                return result;
            }

            var counts = new Dictionary<PawnKindDef, int>();
            PawnGenOption filler = policy?.FindOverflowFiller(
                availableOptions);
            for (int index = 0; index < selectedOptions.Count; index++)
            {
                PawnKindDef kind = selectedOptions[index].Option?.kind;
                if (kind == null)
                {
                    continue;
                }

                counts.TryGetValue(kind, out int count);
                int maximum = policy?.MaximumCount(kind)
                    ?? int.MaxValue;
                if (count < maximum)
                {
                    result.Add(kind);
                    counts[kind] = count + 1;
                    continue;
                }

                // 고급 기체의 초과 예산은 버리지 않고 양산 기체 여러 기로
                // 환산한다. 원본 PawnKindDef의 전역 maxPerGroup을 바꾸지
                // 않으므로 다른 세력·퀘스트의 편성에는 영향을 주지 않는다.
                float overflowBudget = kind.combatPower;
                while (filler?.kind != null
                    && filler.Cost > 0f
                    && overflowBudget >= filler.Cost)
                {
                    result.Add(filler.kind);
                    overflowBudget -= filler.Cost;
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
