using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Lets Unica hire fighters from active humanoid race factions while
    /// preserving each borrowed PawnKind's original xenotype distribution.
    /// The imported pool receives up to 25% of organic roster weight
    /// regardless of how many race mods are active; each distinct race shares
    /// that pool, with an additional discount for elite-only race rosters.
    /// </summary>
    internal static class MaidnoidEnemyRaceMix
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const string ExcludedDragonianToken = "Dragonian";
        private const float ExternalOrganicShare = 0.25f;
        private const float MinimumCombatPower = 25f;
        private const float MaximumCombatPower = 350f;
        private const float FullRaceShareCombatPower = 250f;
        private const float MinimumRaceShareFactor = 0.5f;
        private const int MaximumEliteMercenariesPerRace = 1;

        private static readonly Dictionary<PawnKindDef, FactionDef>
            SourceFactionByImportedKind =
                new Dictionary<PawnKindDef, FactionDef>();

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            MethodInfo xenotypeMethod = AccessTools.Method(
                typeof(PawnGenerator),
                nameof(PawnGenerator.XenotypesAvailableFor),
                new[]
                {
                    typeof(PawnKindDef),
                    typeof(FactionDef),
                    typeof(Faction)
                });
            MethodInfo postfix = AccessTools.Method(
                typeof(MaidnoidEnemyRaceMix),
                nameof(XenotypesAvailableForPostfix));
            MethodInfo optionValidMethod = AccessTools.Method(
                typeof(PawnGroupMakerUtility),
                nameof(PawnGroupMakerUtility.PawnGenOptionValid),
                new[]
                {
                    typeof(PawnGenOption),
                    typeof(PawnGroupMakerParms),
                    typeof(List<PawnGenOptionWithXenotype>)
                });
            MethodInfo eliteCapPostfix = AccessTools.Method(
                typeof(MaidnoidEnemyRaceMix),
                nameof(PawnGenOptionValidPostfix));
            if (xenotypeMethod == null
                || postfix == null
                || optionValidMethod == null
                || eliteCapPostfix == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Alien mercenary adapter target "
                    + "was unavailable; no race-mod pawn kinds were "
                    + "imported.");
                return;
            }

            harmony.Patch(
                xenotypeMethod,
                postfix: new HarmonyMethod(postfix));
            harmony.Patch(
                optionValidMethod,
                postfix: new HarmonyMethod(eliteCapPostfix));

            FactionDef unica = DefDatabase<FactionDef>.GetNamedSilentFail(
                UnicaFactionDefName);
            if (unica == null || unica.pawnGroupMakers.NullOrEmpty())
            {
                return;
            }

            Dictionary<PawnKindDef, ImportedCandidate> candidates =
                CollectCandidates(unica);
            if (candidates.Count == 0)
            {
                return;
            }

            SourceFactionByImportedKind.Clear();
            int raceCount = 0;
            int kindCount = 0;
            for (int index = 0;
                 index < unica.pawnGroupMakers.Count;
                 index++)
            {
                PawnGroupMaker maker = unica.pawnGroupMakers[index];
                if (!UsesCampaignFighters(maker))
                {
                    continue;
                }

                InjectionResult result = InjectCandidates(
                    maker.options,
                    candidates.Values);
                raceCount = Mathf.Max(raceCount, result.raceCount);
                kindCount = Mathf.Max(kindCount, result.kindCount);
            }

            if (kindCount > 0)
            {
                Log.Message(
                    "[MaidnoidAdventures] Unica alien mercenary pool: "
                    + raceCount
                    + " races, "
                    + kindCount
                    + " pawn kinds, maximum organic share "
                    + ExternalOrganicShare.ToStringPercent()
                    + ".");
            }
        }

        private static Dictionary<PawnKindDef, ImportedCandidate>
            CollectCandidates(FactionDef unica)
        {
            var result =
                new Dictionary<PawnKindDef, ImportedCandidate>();
            List<FactionDef> factions =
                DefDatabase<FactionDef>.AllDefsListForReading;

            for (int factionIndex = 0;
                 factionIndex < factions.Count;
                 factionIndex++)
            {
                FactionDef source = factions[factionIndex];
                if (!IsEligibleSourceFaction(source, unica))
                {
                    continue;
                }

                for (int makerIndex = 0;
                     makerIndex < source.pawnGroupMakers.Count;
                     makerIndex++)
                {
                    PawnGroupMaker maker =
                        source.pawnGroupMakers[makerIndex];
                    if (maker?.kindDef != PawnGroupKindDefOf.Combat
                        || maker.options.NullOrEmpty())
                    {
                        continue;
                    }

                    for (int optionIndex = 0;
                         optionIndex < maker.options.Count;
                         optionIndex++)
                    {
                        PawnGenOption option = maker.options[optionIndex];
                        if (!IsEligibleMercenary(option?.kind))
                        {
                            continue;
                        }

                        float weight = Mathf.Clamp(
                            option.selectionWeight,
                            0.25f,
                            5f);
                        if (!result.TryGetValue(
                                option.kind,
                                out ImportedCandidate old)
                            || weight > old.sourceWeight)
                        {
                            result[option.kind] = new ImportedCandidate(
                                option.kind,
                                source,
                                weight);
                        }
                    }
                }
            }

            return result;
        }

        private static bool IsEligibleSourceFaction(
            FactionDef source,
            FactionDef unica)
        {
            return source != null
                && source != unica
                && source.defName != ShenlongFactionDefName
                && !source.isPlayer
                && !source.hidden
                && source.humanlikeFaction
                && !source.pawnGroupMakers.NullOrEmpty();
        }

        private static bool IsEligibleMercenary(PawnKindDef kind)
        {
            RaceProperties race = kind?.RaceProps;
            return kind?.race != null
                && kind.race != ThingDefOf.Human
                && kind.race.defName.IndexOf(
                    ExcludedDragonianToken,
                    StringComparison.OrdinalIgnoreCase) < 0
                && race?.Humanlike == true
                && race.IsFlesh
                && !race.IsMechanoid
                && kind.isFighter
                && !kind.factionLeader
                && !kind.isBoss
                && kind.mutant == null
                && kind.combatPower >= MinimumCombatPower
                && kind.combatPower <= MaximumCombatPower
                && (!kind.pawnGroupDevelopmentStage.HasValue
                    || kind.pawnGroupDevelopmentStage.Value
                        == DevelopmentalStage.Adult);
        }

        private static bool UsesCampaignFighters(PawnGroupMaker maker)
        {
            return maker?.options != null
                && (maker.kindDef == PawnGroupKindDefOf.Combat
                    || maker.kindDef?.defName == "Settlement");
        }

        private static InjectionResult InjectCandidates(
            List<PawnGenOption> target,
            IEnumerable<ImportedCandidate> allCandidates)
        {
            var existingKinds = new HashSet<PawnKindDef>(
                target.Where(option => option?.kind != null)
                    .Select(option => option.kind));
            List<IGrouping<ThingDef, ImportedCandidate>> raceGroups =
                allCandidates
                    .Where(candidate =>
                        !existingKinds.Contains(candidate.kind))
                    .GroupBy(candidate => candidate.kind.race)
                    .ToList();
            if (raceGroups.Count == 0)
            {
                return default(InjectionResult);
            }

            float humanWeight = target
                .Where(option => IsVanillaHuman(option?.kind))
                .Sum(option => Mathf.Max(0f, option.selectionWeight));
            if (humanWeight <= 0f)
            {
                return default(InjectionResult);
            }

            float importedTotalWeight = humanWeight
                * ExternalOrganicShare
                / (1f - ExternalOrganicShare);
            float weightPerRace =
                importedTotalWeight / raceGroups.Count;
            int kindCount = 0;

            for (int raceIndex = 0;
                 raceIndex < raceGroups.Count;
                 raceIndex++)
            {
                List<ImportedCandidate> raceCandidates =
                    raceGroups[raceIndex].ToList();
                float lowestCombatPower = raceCandidates.Min(
                    candidate => candidate.kind.combatPower);
                float raceShareFactor = Mathf.Clamp(
                    FullRaceShareCombatPower / lowestCombatPower,
                    MinimumRaceShareFactor,
                    1f);
                float adjustedWeightPerRace =
                    weightPerRace * raceShareFactor;
                float sourceWeight = raceCandidates.Sum(
                    candidate => candidate.sourceWeight);
                if (sourceWeight <= 0f)
                {
                    continue;
                }

                for (int kindIndex = 0;
                     kindIndex < raceCandidates.Count;
                     kindIndex++)
                {
                    ImportedCandidate candidate =
                        raceCandidates[kindIndex];
                    target.Add(new PawnGenOption
                    {
                        kind = candidate.kind,
                        selectionWeight = adjustedWeightPerRace
                            * candidate.sourceWeight / sourceWeight
                    });
                    SourceFactionByImportedKind[candidate.kind] =
                        candidate.sourceFaction;
                    kindCount++;
                }
            }

            return new InjectionResult(raceGroups.Count, kindCount);
        }

        private static bool IsVanillaHuman(PawnKindDef kind)
        {
            return kind?.race == ThingDefOf.Human
                && kind.RaceProps?.Humanlike == true
                && !kind.RaceProps.IsMechanoid;
        }

        private static void XenotypesAvailableForPostfix(
            PawnKindDef kind,
            FactionDef factionDef,
            Faction faction,
            ref Dictionary<XenotypeDef, float> __result)
        {
            FactionDef resolvedFaction = faction?.def ?? factionDef;
            if (resolvedFaction?.defName != UnicaFactionDefName
                || kind == null
                || !SourceFactionByImportedKind.TryGetValue(
                    kind,
                    out FactionDef sourceFaction))
            {
                return;
            }

            // PawnGenerator returns a shared temporary dictionary. Resolve the
            // source faction's distribution, then copy it before returning to
            // the outer Unica call so the borrowed race keeps its own genes.
            Dictionary<XenotypeDef, float> sourceDistribution =
                PawnGenerator.XenotypesAvailableFor(
                    kind,
                    sourceFaction,
                    null);
            float totalWeight = sourceDistribution?
                .Where(pair => pair.Key != null && pair.Value > 0f)
                .Sum(pair => pair.Value) ?? 0f;
            if (totalWeight > 0f)
            {
                __result = sourceDistribution
                    .Where(pair => pair.Key != null && pair.Value > 0f)
                    .ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value / totalWeight);
            }
        }

        private static void PawnGenOptionValidPostfix(
            PawnGenOption o,
            PawnGroupMakerParms groupParms,
            List<PawnGenOptionWithXenotype> chosenOptions,
            ref bool __result)
        {
            PawnKindDef kind = o?.kind;
            if (!__result
                || groupParms?.faction?.def?.defName
                    != UnicaFactionDefName
                || kind == null
                || kind.combatPower <= FullRaceShareCombatPower
                || chosenOptions == null
                || !SourceFactionByImportedKind.ContainsKey(kind))
            {
                return;
            }

            int selectedEliteCount = chosenOptions.Count(
                selected => selected.Option?.kind != null
                    && selected.Option.kind.race == kind.race
                    && selected.Option.kind.combatPower
                        > FullRaceShareCombatPower
                    && SourceFactionByImportedKind.ContainsKey(
                        selected.Option.kind));
            if (selectedEliteCount
                >= MaximumEliteMercenariesPerRace)
            {
                __result = false;
            }
        }

        private sealed class ImportedCandidate
        {
            public readonly PawnKindDef kind;
            public readonly FactionDef sourceFaction;
            public readonly float sourceWeight;

            public ImportedCandidate(
                PawnKindDef kind,
                FactionDef sourceFaction,
                float sourceWeight)
            {
                this.kind = kind;
                this.sourceFaction = sourceFaction;
                this.sourceWeight = sourceWeight;
            }
        }

        private struct InjectionResult
        {
            public readonly int raceCount;
            public readonly int kindCount;

            public InjectionResult(int raceCount, int kindCount)
            {
                this.raceCount = raceCount;
                this.kindCount = kindCount;
            }
        }
    }
}
