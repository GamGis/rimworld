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
        private const string CampaignArtemisKindDefName =
            "MaidnoidAdventures_EnemyArtemis";
        private const string CampaignIskorkaKindDefName =
            "MaidnoidAdventures_EnemyIskorka";

        private static readonly Dictionary<PawnKindDef, FactionDef>
            SourceFactionByImportedKind =
                new Dictionary<PawnKindDef, FactionDef>();

        // Name generation passes only the race and culture into
        // GenerateFullPawnName. Keep the actual pawn for that one call so an
        // imported kind can use its source faction's culture without changing
        // the faction, ideology, or names of already generated pawns.
        [ThreadStatic]
        private static Pawn pawnBeingNamed;

        // 빌려온 kind 의 원 소속 유전자 분포. 한 번 계산하면 바뀌지 않는다.
        //
        // [왜 캐시가 필수인가]
        //   바닐라 `SitePartWorker_Outpost.GetPostProcessedThreatLabel` 은 매 프레임
        //   `GetEnemiesCount` 를 부르고, 그것이 `GeneratePawnKindsExample` 로 폰 그룹 생성을
        //   처음부터 다시 돌린다. 캐시가 없다. 세계 지도에서 사이트를 선택해 둔 동안 계속이다.
        //
        //   유니카에는 다른 종족 kind 를 대량 주입했으므로 그 순회가 프레임당 3만 번을 넘었다
        //   (사용자 프로파일러: 30428 calls/frame). 셴롱은 같은 워커를 쓰지만 자기 kind 만
        //   있어서 문제가 없었다. 유니카 전초기지만 렉이 걸린 이유가 이것이다.
        //
        //   여기서 캐시가 없으면 그 3만 번마다 `XenotypesAvailableFor` 를 한 번 더 부르게 되고,
        //   그 재호출에 AlienRace 와 RPEF 의 패치가 그대로 얹혀 온다. 프로파일러에서 세 항목의
        //   호출 수가 정확히 같았던 이유다(우리 55ms + HAR 51ms + RPEF 35ms).
        //   우리 계산이 무거운 것이 아니라, 우리가 남의 무거운 패치를 3만 번 태우고 있었다.
        private static readonly Dictionary<PawnKindDef,
            Dictionary<XenotypeDef, float>> ImportedXenotypeCache =
                new Dictionary<PawnKindDef, Dictionary<XenotypeDef, float>>();

        // `PawnGenerator.tmpXenotypeChances`. 바닐라가 결과를 담아 두는 정적 공유 버퍼다.
        // `GenerateXenotype` 이 반환값 대신 이것을 읽으므로 우리도 여기에 써야 한다.
        // 필드 이름이 바뀌면 null 이 되고, 그때는 반환값 경로만 동작한다(옵션 가중치는 유지되고
        // 생성되는 유전자만 유니카 기준으로 돌아간다). 조용히 크래시하지는 않는다.
        private static readonly FieldInfo TmpXenotypeChancesField =
            AccessTools.Field(typeof(PawnGenerator), "tmpXenotypeChances");

        private static object SharedXenotypeBuffer =>
            TmpXenotypeChancesField?.GetValue(null);

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }
            TryInstallCombatXenotypeGuard(harmony);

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
            MethodInfo generatePawnName = AccessTools.Method(
                typeof(PawnBioAndNameGenerator),
                nameof(PawnBioAndNameGenerator.GeneratePawnName));
            MethodInfo generateFullPawnName = AccessTools.Method(
                typeof(PawnBioAndNameGenerator),
                nameof(PawnBioAndNameGenerator.GenerateFullPawnName));
            if (xenotypeMethod == null
                || postfix == null
                || optionValidMethod == null
                || eliteCapPostfix == null
                || generatePawnName == null
                || generateFullPawnName == null)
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
            harmony.Patch(
                generatePawnName,
                prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(MaidnoidEnemyRaceMix),
                        nameof(GeneratePawnNamePrefix))),
                finalizer: new HarmonyMethod(
                    AccessTools.Method(typeof(MaidnoidEnemyRaceMix),
                        nameof(GeneratePawnNameFinalizer))));
            harmony.Patch(
                generateFullPawnName,
                prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(MaidnoidEnemyRaceMix),
                        nameof(GenerateFullPawnNamePrefix))));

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

        private static void GeneratePawnNamePrefix(
            Pawn pawn,
            out Pawn __state)
        {
            __state = pawnBeingNamed;
            pawnBeingNamed = pawn;
        }

        private static void GeneratePawnNameFinalizer(Pawn __state)
        {
            pawnBeingNamed = __state;
        }

        private static void GenerateFullPawnNamePrefix(
            ThingDef genFor,
            ref CultureDef primaryCulture)
        {
            Pawn pawn = pawnBeingNamed;
            if (pawn?.def != genFor
                || pawn.Faction?.def?.defName != UnicaFactionDefName
                || !SourceFactionByImportedKind.TryGetValue(
                    pawn.kindDef, out FactionDef sourceFaction))
            {
                return;
            }

            // PawnKind and race name makers still take precedence in vanilla.
            // The source faction culture is used only at the culture fallback.
            // An absent source culture means vanilla's ordinary name fallback,
            // never Unica's corporate surname/nickname combination.
            List<CultureDef> sourceCultures = sourceFaction?.allowedCultures;
            primaryCulture = sourceCultures.NullOrEmpty()
                ? null
                : sourceCultures.RandomElement();
        }

        private static void TryInstallCombatXenotypeGuard(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GetOptions),
                new[] { typeof(PawnGroupMakerParms), typeof(FactionDef), typeof(List<PawnGenOption>),
                    typeof(float), typeof(float), typeof(float?), typeof(List<PawnGenOptionWithXenotype>), typeof(bool) });
            if (target == null)
            {
                Log.Warning("[MaidnoidAdventures] Combat xenotype option guard target was unavailable.");
                return;
            }
            try
            {
                harmony.Patch(target, postfix: new HarmonyMethod(
                    typeof(MaidnoidEnemyRaceMix), nameof(CombatXenotypeOptionsPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning("[MaidnoidAdventures] Combat xenotype option guard was unavailable: " + exception.Message);
            }
        }

        private static void CombatXenotypeOptionsPostfix(
            PawnGroupMakerParms groupParms, FactionDef faction,
            List<PawnGenOptionWithXenotype> __result)
        {
            FactionDef resolvedFaction = groupParms?.faction?.def ?? faction;
            if (__result == null
                || (resolvedFaction?.defName != UnicaFactionDefName
                    && resolvedFaction?.defName != ShenlongFactionDefName)
                || (groupParms?.groupKind != PawnGroupKindDefOf.Combat
                    && groupParms?.generateFightersOnly != true))
            {
                return;
            }
            // The group worker forces the selected xenotype into GeneratePawn,
            // bypassing its ordinary MustBeCapableOfViolence xenotype filter.
            // Keep non-combatant xenotypes available for civilian generation.
            __result.RemoveAll(option => option.Xenotype != null
                && !option.Xenotype.canGenerateAsCombatant);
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

            Dictionary<XenotypeDef, float> normalized =
                ResolveImportedDistribution(kind, sourceFaction);
            if (normalized == null)
            {
                return;
            }

            // 두 곳에 모두 써야 한다.
            //
            // [반환값을 갈아 끼우는 것만으로는 부족하다]
            //   `PawnGroupMakerUtility.ChoosePawnGenOptionsByPoints` 와 `AnyOptionValid` 는
            //   반환값을 foreach 로 읽는다. 그쪽은 __result 로 해결된다.
            //   그런데 실제 유전자를 뽑는 `PawnGenerator.GenerateXenotype` 은 반환값을 받지 않고
            //   정적 필드 `tmpXenotypeChances` 를 직접 읽는다(1.6 기준 확인).
            //   따라서 __result 만 바꾸면 옵션 가중치는 소속 세력 분포를 쓰고
            //   정작 생성되는 폰은 유니카 분포를 쓰는 불일치가 생긴다.
            //
            //   이전 구현은 이 경로를 우연히 만족시키고 있었다. 안쪽 재호출이
            //   그 정적 버퍼를 소속 세력 분포로 덮어써 두었기 때문이다. 의도가 아니라 부작용이었고,
            //   재호출을 캐시로 없애는 순간 함께 사라지는 동작이었다. 그래서 명시적으로 쓴다.
            CopyInto(__result, normalized);
            if (SharedXenotypeBuffer is Dictionary<XenotypeDef, float> shared
                && !ReferenceEquals(shared, __result))
            {
                CopyInto(shared, normalized);
            }
        }

        // kind 하나당 한 번만 계산한다. 주입이 끝난 뒤에는 값이 변하지 않는다.
        // 빈 분포도 null 로 기억해 매 프레임 재시도하지 않는다.
        private static Dictionary<XenotypeDef, float> ResolveImportedDistribution(
            PawnKindDef kind,
            FactionDef sourceFaction)
        {
            if (ImportedXenotypeCache.TryGetValue(
                    kind,
                    out Dictionary<XenotypeDef, float> cached))
            {
                return cached;
            }

            // 이 호출은 같은 정적 버퍼를 소속 세력 분포로 덮어쓴다. 위에서 어차피
            // 다시 채우므로 상관없다. kind 당 한 번만 일어난다.
            Dictionary<XenotypeDef, float> sourceDistribution =
                PawnGenerator.XenotypesAvailableFor(kind, sourceFaction, null);
            float totalWeight = sourceDistribution?
                .Where(pair => pair.Key != null && pair.Value > 0f)
                .Sum(pair => pair.Value) ?? 0f;
            Dictionary<XenotypeDef, float> normalized = totalWeight > 0f
                ? sourceDistribution
                    .Where(pair => pair.Key != null && pair.Value > 0f)
                    .ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value / totalWeight)
                : null;

            ImportedXenotypeCache[kind] = normalized;
            return normalized;
        }

        // 캐시한 사전을 그대로 넘기지 않고 내용만 옮긴다.
        // 바닐라 호출자 중 하나가 `RemoveAll` 로 버퍼를 직접 수정하므로
        // (MustBeCapableOfViolence 처리) 우리 인스턴스를 넘기면 캐시가 영구히 오염된다.
        private static void CopyInto(
            Dictionary<XenotypeDef, float> target,
            Dictionary<XenotypeDef, float> source)
        {
            if (target == null)
            {
                return;
            }

            target.Clear();
            foreach (KeyValuePair<XenotypeDef, float> pair in source)
            {
                target[pair.Key] = pair.Value;
            }
        }

        private static void PawnGenOptionValidPostfix(
            PawnGenOption o,
            PawnGroupMakerParms groupParms,
            List<PawnGenOptionWithXenotype> chosenOptions,
            ref bool __result)
        {
            PawnKindDef kind = o?.kind;
            if (__result
                && IsCampaignRosterLocked(kind, groupParms?.faction))
            {
                __result = false;
                return;
            }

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

        private static bool IsCampaignRosterLocked(
            PawnKindDef kind,
            Faction faction)
        {
            if (kind == null
                || (faction?.def?.defName != UnicaFactionDefName
                    && faction?.def?.defName != ShenlongFactionDefName))
            {
                return false;
            }

            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true)
            {
                return false;
            }

            if (kind.defName == CampaignArtemisKindDefName)
            {
                return !campaign.HasMilestone(
                    MaidnoidMilestone.AzurChapterTwoCompleted);
            }

            if (kind.defName == CampaignIskorkaKindDefName)
            {
                return !campaign.HasMilestone(
                    MaidnoidMilestone.MagnaChapterTwoCompleted);
            }

            return false;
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
