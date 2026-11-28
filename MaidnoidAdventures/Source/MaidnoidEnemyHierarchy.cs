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
    public sealed class GenStep_MaidnoidRankedOutpost
        : GenStep_MaidnoidStructuredOutpost
    {
        public PawnKindDef requiredKind;
        public PawnKindDef secondaryCommandKind;
        public bool houndAsRequiredOfficer;
        public bool houndAsSecondaryOfficer;
        public List<PawnKindDef> specialistKinds;
        public bool deployFactionLeader;
        public float minRetinuePoints = 60f;

        public override void Generate(
            Map map,
            GenStepParams parms)
        {
            Faction faction = ResolveFaction(map);
            Pawn existingLeader =
                deployFactionLeader ? faction?.leader : null;
            PawnKindDef houndKind =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    MaidnoidSortieForemanIdentity.HoundKindDefName);
            PawnKindDef reservedKind =
                existingLeader?.kindDef
                ?? (houndAsRequiredOfficer && houndKind != null
                    ? houndKind : requiredKind);
            float reservedCombatPower =
                reservedKind?.combatPower ?? 0f;
            reservedCombatPower +=
                (houndAsSecondaryOfficer && houndKind != null
                    ? houndKind : secondaryCommandKind)?.combatPower ?? 0f;
            if (specialistKinds != null)
            {
                for (int index = 0;
                     index < specialistKinds.Count;
                     index++)
                {
                    reservedCombatPower +=
                        specialistKinds[index]?.combatPower ?? 0f;
                }
            }

            float originalThreatPoints = -1f;
            if (parms.sitePart?.parms != null
                && reservedKind != null)
            {
                originalThreatPoints =
                    parms.sitePart.parms.threatPoints;
                parms.sitePart.parms.threatPoints = Mathf.Max(
                    minRetinuePoints,
                    originalThreatPoints
                        - reservedCombatPower);
            }

            try
            {
                base.Generate(map, parms);
            }
            finally
            {
                if (originalThreatPoints >= 0f)
                {
                    parms.sitePart.parms.threatPoints =
                        originalThreatPoints;
                }
            }

            if (map == null || faction == null)
            {
                return;
            }

            PawnKindDef officerKind = houndAsRequiredOfficer && houndKind != null
                ? houndKind : reservedKind;
            Pawn officer = FindExistingOfficer(
                map,
                faction,
                officerKind);
            if (officer == null)
            {
                officer = deployFactionLeader
                    ? TryDeployFactionLeader(
                        map,
                        faction,
                        existingLeader)
                    : houndAsRequiredOfficer && houndKind != null
                    ? TryDeploySortieHound(map, faction)
                    : TryGenerateOfficer(
                        map,
                        faction,
                        requiredKind);
            }

            if (officer == null && houndAsRequiredOfficer)
            {
                officer = TryGenerateOfficer(map, faction, requiredKind);
            }

            if (officer == null)
            {
                Log.Error(
                    "[Maidnoid Adventures] Ranked outpost could not "
                    + "deploy its required officer for faction "
                    + faction.ToStringSafe());
            }

            if (houndAsSecondaryOfficer && houndKind != null)
            {
                if (FindExistingOfficer(map, faction, houndKind) == null
                    && TryDeploySortieHound(map, faction) == null)
                {
                    DeployRequiredKind(
                        map, faction, secondaryCommandKind,
                        "secondary commander");
                }
            }
            else
            {
                DeployRequiredKind(
                    map, faction, secondaryCommandKind,
                    "secondary commander");
            }
            if (specialistKinds != null)
            {
                for (int index = 0;
                     index < specialistKinds.Count;
                     index++)
                {
                    DeployRequiredKind(
                        map,
                        faction,
                        specialistKinds[index],
                        "mission specialist");
                }
            }
        }

        private static Pawn TryDeploySortieHound(Map map, Faction faction)
        {
            Pawn pawn = null;
            try
            {
                pawn = MaidnoidSortieHoundRecurrence.Acquire(map, faction);
                if (pawn == null)
                {
                    return null;
                }

                if (pawn.Spawned)
                {
                    return pawn.Map == map ? pawn : null;
                }

                if (Find.WorldPawns?.Contains(pawn) == true)
                {
                    Find.WorldPawns.RemovePawn(pawn);
                }

                DeployPawnWithDefenders(
                    map, faction, pawn, preferInterior: true);
                Messages.Message(
                    "MaidnoidAdventures_SortieField_HoundReturned"
                        .Translate(),
                    pawn,
                    MessageTypeDefOf.CautionInput,
                    false);
                return pawn;
            }
            catch (Exception exception)
            {
                if (pawn?.Spawned == true)
                {
                    pawn.DeSpawn(DestroyMode.Vanish);
                }

                MaidnoidSortieHoundEscape.PreserveIfGone(pawn);
                Log.Error("[Maidnoid Adventures] Hound deployment failed: "
                    + exception);
                return null;
            }
        }

        private static void DeployRequiredKind(
            Map map,
            Faction faction,
            PawnKindDef kind,
            string role)
        {
            if (kind == null
                || FindExistingOfficer(map, faction, kind) != null)
            {
                return;
            }

            if (TryGenerateOfficer(map, faction, kind) == null)
            {
                Log.Error(
                    "[Maidnoid Adventures] Ranked outpost could not "
                    + "deploy its "
                    + role
                    + " kind "
                    + kind.defName);
            }
        }

        private Faction ResolveFaction(Map map)
        {
            if (overrideFaction != null)
            {
                return overrideFaction;
            }

            return map?.ParentFaction;
        }

        private static Pawn FindExistingOfficer(
            Map map,
            Faction faction,
            PawnKindDef kind)
        {
            if (kind == null)
            {
                return null;
            }

            IReadOnlyList<Pawn> pawns =
                map.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == faction
                    && pawn.kindDef == kind)
                {
                    return pawn;
                }
            }

            return null;
        }

        private static Pawn TryGenerateOfficer(
            Map map,
            Faction faction,
            PawnKindDef kind)
        {
            if (kind == null)
            {
                return null;
            }

            Pawn pawn = null;
            try
            {
                pawn = PawnGenerator.GeneratePawn(kind, faction);
                DeployPawnWithDefenders(map, faction, pawn);
                return pawn;
            }
            catch (Exception exception)
            {
                if (pawn != null && !pawn.Destroyed)
                {
                    pawn.Destroy(DestroyMode.Vanish);
                }

                Log.Error(
                    "[Maidnoid Adventures] Required outpost officer "
                    + "generation failed: "
                    + exception);
                return null;
            }
        }

        private static Pawn TryDeployFactionLeader(
            Map map,
            Faction faction,
            Pawn leader)
        {
            if (leader == null
                || leader.Dead
                || leader.Destroyed)
            {
                return null;
            }

            if (leader.Spawned)
            {
                return leader.Map == map ? leader : null;
            }

            if (Find.WorldPawns?.Contains(leader) != true)
            {
                return null;
            }

            Find.WorldPawns.RemovePawn(leader);
            try
            {
                DeployPawnWithDefenders(
                    map,
                    faction,
                    leader);
                return leader;
            }
            catch (Exception exception)
            {
                if (!leader.Spawned
                    && !leader.Destroyed
                    && Find.WorldPawns?.Contains(leader) != true)
                {
                    Find.WorldPawns?.PassToWorld(
                        leader,
                        PawnDiscardDecideMode.KeepForever);
                }

                Log.Error(
                    "[Maidnoid Adventures] Existing faction leader "
                    + "deployment failed: "
                    + exception);
                return null;
            }
        }

        private static void DeployPawnWithDefenders(
            Map map,
            Faction faction,
            Pawn pawn,
            bool preferInterior = false)
        {
            Pawn anchor = FindDefenderAnchor(map, faction);
            IntVec3 interiorCell = IntVec3.Invalid;
            if (preferInterior)
            {
                CellRect footprint = MaidnoidOutpostInterior.FindFootprint(
                    map, faction, requireFactionStructure: true);
                if (footprint.Area > 0)
                {
                    var candidates = new List<IntVec3>();
                    foreach (IntVec3 cell in footprint.ContractedBy(2))
                    {
                        if (cell.Roofed(map)
                            && MaidnoidMissionPlacementUtility.CanOccupy(
                                cell, map))
                        {
                            candidates.Add(cell);
                        }
                    }

                    if (!candidates.TryRandomElement(out interiorCell))
                    {
                        interiorCell = IntVec3.Invalid;
                    }
                }
            }

            IntVec3 center =
                (interiorCell.IsValid ? interiorCell : anchor?.Position)
                ?? CellFinder.RandomClosewalkCellNear(
                    map.Center,
                    map,
                    12);
            IntVec3 spawnCell =
                interiorCell.IsValid
                    ? interiorCell
                    : CellFinder.RandomClosewalkCellNear(
                        center,
                        map,
                        4);
            GenSpawn.Spawn(
                pawn,
                spawnCell.IsValid ? spawnCell : center,
                map,
                WipeMode.Vanish);

            Lord lord = anchor?.GetLord();
            if (lord != null)
            {
                lord.AddPawn(pawn);
                return;
            }

            LordMaker.MakeNewLord(
                faction,
                new LordJob_DefendBase(
                    faction,
                    center,
                    25000),
                map,
                new[] { pawn });
        }

        private static Pawn FindDefenderAnchor(
            Map map,
            Faction faction)
        {
            IReadOnlyList<Pawn> pawns =
                map.mapPawns.AllPawnsSpawned;
            Pawn fallback = null;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction != faction
                    || pawn.Dead
                    || pawn.Destroyed)
                {
                    continue;
                }

                fallback ??= pawn;
                if (pawn.GetLord() != null)
                {
                    return pawn;
                }
            }

            return fallback;
        }
    }

    internal static class MaidnoidEnemyHierarchyValidator
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";

        private static readonly string[][] RankPairs =
        {
            new[]
            {
                "MaidnoidAdventures_UnicaSalvageGunner",
                "MaidnoidAdventures_ShenlongRouteGuard"
            },
            new[]
            {
                "MaidnoidAdventures_UnicaSeizureEnforcer",
                "MaidnoidAdventures_ShenlongDeckBoarder"
            },
            new[]
            {
                "MaidnoidAdventures_UnicaFleetMarksman",
                "MaidnoidAdventures_ShenlongHeavyGunner"
            },
            new[]
            {
                "MaidnoidAdventures_UnicaRecoveryForeman",
                "MaidnoidAdventures_ShenlongRouteOverseer"
            },
            new[]
            {
                "MaidnoidAdventures_UnicaSeniorAppraiser",
                "MaidnoidAdventures_ShenlongArmedExecutive"
            },
            new[]
            {
                "MaidnoidAdventures_UnicaFleetDirector",
                "MaidnoidAdventures_ShenlongGuildmaster"
            }
        };

        private static readonly string[] ForbiddenRandomMechKinds =
        {
            "Mech_Seiren",
            "Mech_Porterline",
            "Mech_TriSera",
            "Mech_Lionetta",
            "Mech_Artemis",
            "Mech_Iskorka",
            "Mech_Phoenixia",
            "Mech_Thirtyfox",
            "Mech_Fulmina",
            "Mech_Honeywing",
            "Mech_Shurike"
        };

        public static void Validate()
        {
            ValidateFaction(
                UnicaFactionDefName,
                "MaidnoidAdventures_UnicaFleetDirector",
                "MaidnoidAdventures_UnicaSeniorAppraiser",
                new[]
                {
                    "MaidnoidAdventures_UnicaSalvageGunner",
                    "MaidnoidAdventures_UnicaSeizureEnforcer",
                    "MaidnoidAdventures_UnicaFleetMarksman",
                    "MaidnoidAdventures_UnicaRecoveryForeman"
                });
            ValidateFaction(
                ShenlongFactionDefName,
                "MaidnoidAdventures_ShenlongGuildmaster",
                "MaidnoidAdventures_ShenlongArmedExecutive",
                new[]
                {
                    "MaidnoidAdventures_ShenlongRouteGuard",
                    "MaidnoidAdventures_ShenlongDeckBoarder",
                    "MaidnoidAdventures_ShenlongHeavyGunner",
                    "MaidnoidAdventures_ShenlongRouteOverseer"
                });
            ValidateRankPairs();
            ValidateFieldMaidnoidRoster();
        }

        private static void ValidateFaction(
            string factionDefName,
            string leaderKindDefName,
            string managerKindDefName,
            IReadOnlyList<string> randomKindDefNames)
        {
            FactionDef faction =
                DefDatabase<FactionDef>.GetNamedSilentFail(
                    factionDefName);
            PawnKindDef leader =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    leaderKindDefName);
            PawnKindDef manager =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    managerKindDefName);
            if (faction == null || leader == null || manager == null)
            {
                Log.Error(
                    "[Maidnoid Adventures] Enemy hierarchy is missing "
                    + "a faction, leader, or manager def for "
                    + factionDefName);
                return;
            }

            bool hasCombat = faction.pawnGroupMakers?.Any(
                maker =>
                    maker.kindDef == PawnGroupKindDefOf.Combat)
                == true;
            bool hasSettlement = faction.pawnGroupMakers?.Any(
                maker =>
                    maker.kindDef == PawnGroupKindDefOf.Settlement)
                == true;
            if (!hasCombat || !hasSettlement)
            {
                Log.Error(
                    "[Maidnoid Adventures] "
                    + factionDefName
                    + " must define both Combat and Settlement "
                    + "pawn group makers.");
            }

            for (int index = 0;
                 index < randomKindDefNames.Count;
                 index++)
            {
                PawnKindDef kind =
                    DefDatabase<PawnKindDef>.GetNamedSilentFail(
                        randomKindDefNames[index]);
                bool inCombat = faction.pawnGroupMakers?.Any(
                    maker =>
                        maker.kindDef
                            == PawnGroupKindDefOf.Combat
                        && maker.options?.Any(option =>
                            option.kind == kind) == true)
                    == true;
                bool inSettlement = faction.pawnGroupMakers?.Any(
                    maker =>
                        maker.kindDef
                            == PawnGroupKindDefOf.Settlement
                        && maker.options?.Any(option =>
                            option.kind == kind) == true)
                    == true;
                if (kind == null || !inCombat || !inSettlement)
                {
                    Log.Error(
                        "[Maidnoid Adventures] Random enemy rank "
                        + randomKindDefNames[index]
                        + " must exist in both Combat and Settlement "
                        + "rosters for "
                        + factionDefName);
                }
            }

            if (faction.fixedLeaderKinds?.Contains(leader) != true)
            {
                Log.Error(
                    "[Maidnoid Adventures] "
                    + leaderKindDefName
                    + " is not the fixed leader of "
                    + factionDefName);
            }

            IEnumerable<PawnGenOption> randomOptions =
                faction.pawnGroupMakers?
                    .Where(maker =>
                        maker.kindDef
                            == PawnGroupKindDefOf.Combat
                        || maker.kindDef
                            == PawnGroupKindDefOf.Settlement)
                    .SelectMany(maker =>
                        maker.options
                        ?? new List<PawnGenOption>())
                ?? Enumerable.Empty<PawnGenOption>();
            if (randomOptions.Any(option =>
                    option.kind == leader
                    || option.kind == manager))
            {
                Log.Error(
                    "[Maidnoid Adventures] A manager or faction "
                    + "leader leaked into a random pawn roster "
                    + "for "
                    + factionDefName);
            }
        }

        private static void ValidateRankPairs()
        {
            for (int index = 0;
                 index < RankPairs.Length;
                 index++)
            {
                PawnKindDef left =
                    DefDatabase<PawnKindDef>.GetNamedSilentFail(
                        RankPairs[index][0]);
                PawnKindDef right =
                    DefDatabase<PawnKindDef>.GetNamedSilentFail(
                        RankPairs[index][1]);
                if (left == null
                    || right == null
                    || Math.Abs(
                        left.combatPower
                            - right.combatPower) > 0.01f)
                {
                    Log.Error(
                        "[Maidnoid Adventures] Enemy rank CP pair "
                        + index
                        + " is missing or asymmetric.");
                }

                if (index >= 3
                    && (left?.maxPerGroup != 1
                        || right?.maxPerGroup != 1))
                {
                    Log.Error(
                        "[Maidnoid Adventures] Enemy command rank "
                        + index
                        + " must have maxPerGroup 1.");
                }
            }
        }

        private static void ValidateFieldMaidnoidRoster()
        {
            FactionDef unica = DefDatabase<FactionDef>.GetNamedSilentFail(
                UnicaFactionDefName);
            FactionDef shenlong = DefDatabase<FactionDef>.GetNamedSilentFail(
                ShenlongFactionDefName);
            if (unica == null || shenlong == null)
            {
                return;
            }

            var combatRosters = new[] { unica, shenlong }
                .SelectMany(faction => faction.pawnGroupMakers
                    ?.Where(maker =>
                        maker.kindDef == PawnGroupKindDefOf.Combat
                        || maker.kindDef == PawnGroupKindDefOf.Settlement)
                    .SelectMany(maker =>
                        maker.options ?? new List<PawnGenOption>())
                    ?? Enumerable.Empty<PawnGenOption>())
                .ToList();

            for (int index = 0;
                 index < ForbiddenRandomMechKinds.Length;
                 index++)
            {
                string defName = ForbiddenRandomMechKinds[index];
                if (combatRosters.Any(option =>
                        option.kind?.defName == defName))
                {
                    Log.Error(
                        "[Maidnoid Adventures] High-tier or unarmed "
                        + "maidnoid leaked into a random enemy roster: "
                        + defName);
                }
            }

            ValidateArmedCopy(
                shenlong,
                "Mech_Honeywing",
                "MaidnoidAdventures_EnemyHoneywing",
                75f);
            ValidateArmedCopy(
                shenlong,
                "Mech_Shurike",
                "MaidnoidAdventures_EnemyShurike",
                90f);
            ValidateCampaignCopy(
                unica,
                "MaidnoidAdventures_EnemyArtemis",
                125f,
                2,
                "AssaultRifle");
            ValidateCampaignCopy(
                shenlong,
                "MaidnoidAdventures_EnemyIskorka",
                160f,
                1,
                "SniperRifle");
        }

        private static void ValidateCampaignCopy(
            FactionDef faction,
            string kindDefName,
            float expectedCombatPower,
            int expectedMaxPerGroup,
            string expectedWeaponTag)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>
                .GetNamedSilentFail(kindDefName);
            if (kind == null)
            {
                // The source character mod is an optional dependency.
                return;
            }

            int rosterCount = faction.pawnGroupMakers?
                .Count(maker =>
                    (maker.kindDef == PawnGroupKindDefOf.Combat
                        || maker.kindDef == PawnGroupKindDefOf.Settlement)
                    && maker.options?.Any(option => option.kind == kind)
                        == true) ?? 0;
            if (rosterCount != 2
                || Math.Abs(kind.combatPower - expectedCombatPower) > 0.01f
                || kind.maxPerGroup != expectedMaxPerGroup
                || kind.weaponTags?.Contains(expectedWeaponTag) != true
                || kind.abilities?.Count > 0)
            {
                Log.Error(
                    "[Maidnoid Adventures] Campaign-gated combat copy "
                    + "contract is invalid for "
                    + kindDefName);
            }
        }

        private static void ValidateArmedCopy(
            FactionDef faction,
            string originalKindDefName,
            string armedKindDefName,
            float expectedCombatPower)
        {
            // 원작 선택 모드가 없으면 파생 PawnKind도 MayRequire로 빠진다.
            if (DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    originalKindDefName) == null)
            {
                return;
            }

            PawnKindDef armed = DefDatabase<PawnKindDef>
                .GetNamedSilentFail(armedKindDefName);
            bool inBothRosters = faction.pawnGroupMakers?
                .Where(maker =>
                    maker.kindDef == PawnGroupKindDefOf.Combat
                    || maker.kindDef == PawnGroupKindDefOf.Settlement)
                .GroupBy(maker => maker.kindDef)
                .Count(group => group.Any(maker =>
                    maker.options?.Any(option => option.kind == armed)
                        == true)) == 2;
            if (armed == null
                || !inBothRosters
                || armed.weaponTags?.Contains("PumpShotgun") != true
                || Math.Abs(armed.combatPower - expectedCombatPower) > 0.01f
                || armed.maxPerGroup != 8)
            {
                Log.Error(
                    "[Maidnoid Adventures] Armed field copy contract "
                    + "is invalid for "
                    + armedKindDefName);
            }
        }
    }
}
