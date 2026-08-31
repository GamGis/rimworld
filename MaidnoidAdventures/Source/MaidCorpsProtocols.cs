using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public class MaidCorpsProtocolDef : Def
    {
        public int reconcileIntervalTicks = 600;

        // 부서(계열)별 하위 기체 목록. 각 프로토콜은 자기 계열에만 적용된다.
        public List<string> sortieSubordinates = new List<string>();
        public List<string> vivianSubordinates = new List<string>();
        public List<string> stormSubordinates = new List<string>();
        public List<string> azurSubordinates = new List<string>();

        // 넘버링 대표 기체(양산형이 아닌 본체). 계열 하위 목록과 합쳐 "플레이어 소유 메이드노이드 전체"
        // 집합을 이루며, 전역 프로토콜(비비안 / 버스터 10단계) 대상 판정에 쓴다.
        public List<string> numberedUnits = new List<string>();

        // 구버전 호환: 계열 구분 없이 쓰던 통합 목록.
        // 위 네 목록이 비어 있을 때만 사용되며, 이 경우 종전처럼 전 계열에 적용된다.
        public List<string> subordinateDefNames = new List<string>();

        public bool HasPerFamilyLists =>
            (sortieSubordinates != null && sortieSubordinates.Count > 0)
            || (vivianSubordinates != null && vivianSubordinates.Count > 0)
            || (stormSubordinates != null && stormSubordinates.Count > 0)
            || (azurSubordinates != null && azurSubordinates.Count > 0);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (reconcileIntervalTicks <= 0)
            {
                yield return "reconcileIntervalTicks must be greater than zero.";
            }

            if (!HasPerFamilyLists && (subordinateDefNames == null || subordinateDefNames.Count == 0))
            {
                yield return "At least one subordinate list must contain a defName.";
            }
        }
    }

    internal static class MaidCorpsProtocolUtility
    {
        private const string ConfigDefName = "MaidnoidAdventures_MaidCorpsProtocols";
        private const string EnergyRoutineHediffDefName = "MaidnoidAdventures_MaidCorpsEnergyRoutine";
        private const string SortieProtocolHediffDefName = "MaidnoidAdventures_SortieFrontlineProtocol";
        private const string VivianProtocolHediffDefName = "MaidnoidAdventures_VivianOptimizationProtocol";
        private const string StormProtocolHediffDefName = "MaidnoidAdventures_StormRouteNetworkProtocol";
        // 아주르 병참 프로토콜 정보용 헤디프 (아주르트레일 본체에만, 스탯 효과 없음).
        private const string AzurNetworkProtocolHediffDefName = "MaidnoidAdventures_AzurLogisticsNetworkProtocol";
        // 이전 적재량 프로토콜이 저장된 폰에서 헤디프를 안전하게 제거하기 위한 호환용 Def.
        private const string LegacyAzurProtocolHediffDefName = "MaidnoidAdventures_AzurLogisticsProtocol";

        private static MaidCorpsProtocolDef config;
        private static HashSet<string> subordinateDefNames;
        private static HashSet<string> numberedUnits;
        private static HashSet<string> sortieFamily;
        private static HashSet<string> vivianFamily;
        private static HashSet<string> stormFamily;
        private static HashSet<string> azurFamily;
        private static bool familiesResolved;
        private static HediffDef energyRoutineHediff;
        private static HediffDef sortieProtocolHediff;
        private static HediffDef vivianProtocolHediff;
        private static HediffDef stormProtocolHediff;
        private static HediffDef azurNetworkProtocolHediff;
        private static HediffDef legacyAzurProtocolHediff;

        public static MaidCorpsProtocolDef Config => config
            ?? (config = DefDatabase<MaidCorpsProtocolDef>.GetNamedSilentFail(ConfigDefName));

        public static MaidCorpsProtocolWorldComponent Progress =>
            Find.World?.GetComponent<MaidCorpsProtocolWorldComponent>();

        public static bool ScenarioActive =>
            MaidnoidCampaignUtility.Progress?.IsScenario == true;

        private static HediffDef EnergyRoutineHediff => energyRoutineHediff
            ?? (energyRoutineHediff = DefDatabase<HediffDef>.GetNamedSilentFail(EnergyRoutineHediffDefName));

        private static HediffDef SortieProtocolHediff => sortieProtocolHediff
            ?? (sortieProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(SortieProtocolHediffDefName));

        private static HediffDef VivianProtocolHediff => vivianProtocolHediff
            ?? (vivianProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(VivianProtocolHediffDefName));

        private static HediffDef StormProtocolHediff => stormProtocolHediff
            ?? (stormProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(StormProtocolHediffDefName));

        private static HediffDef AzurNetworkProtocolHediff => azurNetworkProtocolHediff
            ?? (azurNetworkProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(AzurNetworkProtocolHediffDefName));

        private static HediffDef LegacyAzurProtocolHediff => legacyAzurProtocolHediff
            ?? (legacyAzurProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(LegacyAzurProtocolHediffDefName));

        private static void AddAll(HashSet<string> set, List<string> names)
        {
            if (names == null)
            {
                return;
            }

            for (int i = 0; i < names.Count; i++)
            {
                if (!string.IsNullOrEmpty(names[i]))
                {
                    set.Add(names[i]);
                }
            }
        }

        public static bool IsEligibleSubordinate(Pawn pawn)
        {
            string defName = pawn?.def?.defName;

            if (subordinateDefNames == null)
            {
                subordinateDefNames = new HashSet<string>(StringComparer.Ordinal);
                MaidCorpsProtocolDef protocolDef = Config;
                if (protocolDef != null)
                {
                    // 계열 목록과 구버전 통합 목록을 모두 합쳐 "하위 기체인가" 판정에 쓴다.
                    AddAll(subordinateDefNames, protocolDef.subordinateDefNames);
                    AddAll(subordinateDefNames, protocolDef.sortieSubordinates);
                    AddAll(subordinateDefNames, protocolDef.vivianSubordinates);
                    AddAll(subordinateDefNames, protocolDef.stormSubordinates);
                    AddAll(subordinateDefNames, protocolDef.azurSubordinates);
                }
            }

            return defName != null && subordinateDefNames.Contains(defName);
        }

        // 전역 프로토콜(비비안 해금 시 / 버스터 10단계) 대상 = 플레이어 소유 메이드노이드 전체.
        // 계열 하위 기체(IsEligibleSubordinate) ∪ 넘버링 대표 기체. 일반 메카노이드는 제외.
        public static bool IsGlobalMaidnoidRecipient(Pawn pawn)
        {
            if (IsEligibleSubordinate(pawn))
            {
                return true;
            }

            string defName = pawn?.def?.defName;
            if (numberedUnits == null)
            {
                numberedUnits = new HashSet<string>(StringComparer.Ordinal);
                AddAll(numberedUnits, Config?.numberedUnits);
            }

            return defName != null && numberedUnits.Contains(defName);
        }

        // 부서별 목록 준비. 계열 목록이 하나도 없으면 구버전 통합 목록을
        // 네 계열 모두에 사용해 종전 동작을 유지한다.
        private static void EnsureFamilies()
        {
            if (familiesResolved)
            {
                return;
            }

            familiesResolved = true;
            MaidCorpsProtocolDef cfg = Config;

            if (cfg == null || !cfg.HasPerFamilyLists)
            {
                IsEligibleSubordinate(null); // 통합 목록 초기화
                sortieFamily = vivianFamily = stormFamily = azurFamily = subordinateDefNames;
                return;
            }

            sortieFamily = ToSet(cfg.sortieSubordinates);
            vivianFamily = ToSet(cfg.vivianSubordinates);
            stormFamily = ToSet(cfg.stormSubordinates);
            azurFamily = ToSet(cfg.azurSubordinates);
        }

        private static HashSet<string> ToSet(List<string> names)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            if (names != null)
            {
                for (int i = 0; i < names.Count; i++)
                {
                    if (!string.IsNullOrEmpty(names[i]))
                    {
                        set.Add(names[i]);
                    }
                }
            }

            return set;
        }

        public static void ReconcilePawn(Pawn pawn)
        {
            ReconcilePawn(pawn, CountPlayerMaidnoids());
        }

        private static void ReconcilePawn(Pawn pawn, int maidnoidCount)
        {
            if (pawn == null)
            {
                return;
            }

            // 군단 지원 효과는 MA 시나리오의 장기 진행 보상이다. 일반 모드에서
            // 원작 기체를 운용하거나 같은 수집품을 얻었다고 붙지 않으며, 이전
            // 버전에서 새어 들어간 헤디프도 로드 뒤 한 번 정리한다.
            if (!ScenarioActive)
            {
                RemoveProtocolHediffs(pawn);
                return;
            }

            bool playerOwned = pawn.Faction == Faction.OfPlayer && !pawn.Dead;

            // 수집 규모가 커지는 MA 시나리오의 기본 정비 지원. 현재 보유한
            // 메이드노이드 1기마다 최종 소모량을 1%씩 낮추고 데이터 처리를
            // 1%씩 높이며, 둘 다 20기에서 20%로 멈춘다. 원작의 개별 전력
            // 특성과 임신·수유 비용은 그대로 둔다.
            EnsureHediff(pawn, EnergyRoutineHediff,
                playerOwned && MaidnoidRaceUtil.IsMaidnoid(pawn),
                Mathf.Clamp(maidnoidCount, 1, 20));

            // 아주르 병참 프로토콜 — 아주르트레일 본체에만 정보용 헤디프를 표시(스탯 효과 없음).
            // 다른 계열과 달리 효과가 하위 기체 스탯 버프가 아니라 파견 보상 부스트라, 하위 기체 판정과 별개로 처리한다.
            if (pawn.def?.defName == AzurCauserMissionUtility.AzurCarrierDefName)
            {
                int azurTier = Progress?.AzurProtocolTier ?? 0;
                EnsureHediff(pawn, AzurNetworkProtocolHediff, playerOwned && azurTier > 0, Mathf.Max(1, azurTier));
            }

            if (!IsGlobalMaidnoidRecipient(pawn))
            {
                return;
            }

            EnsureFamilies();
            string defName = pawn.def.defName;
            MaidCorpsProtocolWorldComponent progress = Progress;

            // 솔티(버스터): 코어 1~9단계는 솔티 직속 계열에만, 10단계(완전 복구)부터
            // 버스터 전투 지휘가 메이드단 전체로 확장된다. (원작자 표현 "버스터 전체적용")
            int sortieTier = progress?.SortieProtocolTier ?? 0;
            bool sortieRecipient = sortieTier >= MaidCorpsProtocolWorldComponent.MaxSortieProtocolTier
                || sortieFamily.Contains(defName);
            EnsureHediff(pawn, SortieProtocolHediff,
                playerOwned && sortieTier > 0 && sortieRecipient, sortieTier);

            // 비비안: 해금 즉시 메이드단 전체 최적화(전역). 여기까지 왔으면 이미 전역 대상이다.
            EnsureHediff(pawn, VivianProtocolHediff,
                playerOwned && progress?.VivianProtocolUnlocked == true,
                progress?.VivianProtocolTier ?? 1);

            // 스톰: 개척 함대 하위 기체 계열 유지(비전역).
            int stormTier = progress?.StormProtocolTier ?? 0;
            EnsureHediff(pawn, StormProtocolHediff,
                playerOwned && stormTier > 0 && stormFamily.Contains(defName), stormTier);

            // Phase 1 이전 세이브에 남은 적재량 헤디프는 새 파견 보상 설계와 중첩되지 않게 제거한다.
            EnsureHediff(pawn, LegacyAzurProtocolHediff, false);
        }

        private static void RemoveProtocolHediffs(Pawn pawn)
        {
            EnsureHediff(pawn, EnergyRoutineHediff, false);
            EnsureHediff(pawn, SortieProtocolHediff, false);
            EnsureHediff(pawn, VivianProtocolHediff, false);
            EnsureHediff(pawn, StormProtocolHediff, false);
            EnsureHediff(pawn, AzurNetworkProtocolHediff, false);
            EnsureHediff(pawn, LegacyAzurProtocolHediff, false);
        }

        public static void ReconcileAll()
        {
            List<Pawn> pawns = PawnsFinder.AllMapsWorldAndTemporary_Alive;
            int maidnoidCount = CountPlayerMaidnoids(pawns);
            for (int index = 0; index < pawns.Count; index++)
            {
                ReconcilePawn(pawns[index], maidnoidCount);
            }
        }

        private static int CountPlayerMaidnoids(List<Pawn> pawns = null)
        {
            pawns ??= PawnsFinder.AllMapsWorldAndTemporary_Alive;
            int count = 0;
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == Faction.OfPlayer
                    && !pawn.Dead
                    && MaidnoidRaceUtil.IsMaidnoid(pawn))
                {
                    count++;
                }
            }

            return Mathf.Min(count, 20);
        }

        private static void EnsureHediff(Pawn pawn, HediffDef hediffDef, bool shouldHave, int severity = 1)
        {
            if (pawn?.health?.hediffSet == null || hediffDef == null)
            {
                return;
            }

            Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (shouldHave)
            {
                if (current == null)
                {
                    current = HediffMaker.MakeHediff(hediffDef, pawn);
                    current.Severity = severity;
                    pawn.health.AddHediff(current);
                }
                else if (current.Severity != severity)
                {
                    current.Severity = severity;
                }
                return;
            }

            if (current != null)
            {
                pawn.health.RemoveHediff(current);
            }
        }
    }

    [StaticConstructorOnStartup]
    internal static class MaidCorpsProtocolCompInjector
    {
        static MaidCorpsProtocolCompInjector()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!MaidnoidRaceUtil.IsMaidnoid(def))
                {
                    continue;
                }

                if (def.comps == null)
                {
                    def.comps = new List<CompProperties>();
                }

                bool alreadyAdded = false;
                for (int j = 0; j < def.comps.Count; j++)
                {
                    if (def.comps[j] is CompProperties_MaidCorpsProtocolReceiver)
                    {
                        alreadyAdded = true;
                        break;
                    }
                }

                if (!alreadyAdded)
                {
                    def.comps.Add(new CompProperties_MaidCorpsProtocolReceiver());
                }
            }
        }
    }

    public class CompProperties_MaidCorpsProtocolReceiver : CompProperties
    {
        public CompProperties_MaidCorpsProtocolReceiver()
        {
            compClass = typeof(Comp_MaidCorpsProtocolReceiver);
        }
    }

    public class Comp_MaidCorpsProtocolReceiver : ThingComp
    {
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MaidCorpsProtocolUtility.ReconcilePawn(parent as Pawn);
        }
    }

    public class MaidCorpsProtocolWorldComponent : WorldComponent
    {
        // 전 계열 단계형. 0 = 미해금(헤디프 없음), 1..Max = 해당 severity.
        // 비비안만 예외적으로 bool(unlocked)+tier 병행 — 기존 세이브/로직 호환 위해 유지.
        private int sortieProtocolTier;    // 라이온하트 코어 수 0~10
        private bool vivianProtocolUnlocked;
        private int vivianProtocolTier = 1;
        private int stormProtocolTier;     // 마리나/팬텀 퀘스트 완료 수 0~2
        private int azurProtocolTier;      // 컨디션 유발기 임무 완료 수 0~4 (효과 = 파견 보상 부스트, 하위 헤디프 없음)
        private bool needsInitialReconcile = true;

        // 아주르 유발기 소탕 임무 (Phase 3). 시설 인덱스는 AzurCauserMissionUtility.Facilities 순서 고정.
        private List<bool> azurFacilityCleared;   // 시설 4개 완료 비트 (완료 수 = azurProtocolTier)
        private int azurMissionQuestId = -1;      // 진행 중 임무의 Quest.id (-1 = 없음)
        private int azurMissionFacility = -1;     // 진행 중 임무의 시설 인덱스

        public const int MaxSortieProtocolTier = 10;   // 코어 10개 = 피해 -10%
        public const int MaxVivianProtocolTier = 5;    // 기록 50권 = 작업 +10%
        public const int MaxStormProtocolTier = 2;     // 두 퀘스트 = 이동 +10%
        public const int MaxAzurProtocolTier = 4;       // 시설 4개 = 파견 보상 +20%

        public int SortieProtocolTier => sortieProtocolTier;
        public bool VivianProtocolUnlocked => vivianProtocolUnlocked;
        public int VivianProtocolTier => vivianProtocolTier;
        public int StormProtocolTier => stormProtocolTier;
        public int AzurProtocolTier => azurProtocolTier;

        public MaidCorpsProtocolWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref sortieProtocolTier, "maidCorpsSortieProtocolTier", 0);
            Scribe_Values.Look(ref vivianProtocolUnlocked, "maidCorpsVivianProtocolUnlocked", false);
            Scribe_Values.Look(ref vivianProtocolTier, "maidCorpsVivianProtocolTier", 1);
            Scribe_Values.Look(ref stormProtocolTier, "maidCorpsStormProtocolTier", 0);
            Scribe_Values.Look(ref azurProtocolTier, "maidCorpsAzurProtocolTier", 0);
            Scribe_Collections.Look(ref azurFacilityCleared, "maidCorpsAzurFacilityCleared", LookMode.Value);
            Scribe_Values.Look(ref azurMissionQuestId, "maidCorpsAzurMissionQuestId", -1);
            Scribe_Values.Look(ref azurMissionFacility, "maidCorpsAzurMissionFacility", -1);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                MigrateLegacyUnlockFlags();
            }

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                sortieProtocolTier = Mathf.Clamp(sortieProtocolTier, 0, MaxSortieProtocolTier);
                vivianProtocolTier = Mathf.Clamp(vivianProtocolTier, 1, MaxVivianProtocolTier);
                stormProtocolTier = Mathf.Clamp(stormProtocolTier, 0, MaxStormProtocolTier);
                azurProtocolTier = Mathf.Clamp(azurProtocolTier, 0, MaxAzurProtocolTier);
                EnsureAzurFacilityList();
                needsInitialReconcile = true;
            }
        }

        private void EnsureAzurFacilityList()
        {
            if (azurFacilityCleared == null)
            {
                azurFacilityCleared = new List<bool>();
            }

            while (azurFacilityCleared.Count < MaxAzurProtocolTier)
            {
                azurFacilityCleared.Add(false);
            }
        }

        private void MigrateLegacyUnlockFlags()
        {
            bool legacySortieUnlocked = false;
            bool legacyStormUnlocked = false;
            Scribe_Values.Look(ref legacySortieUnlocked, "maidCorpsSortieProtocolUnlocked", false);
            Scribe_Values.Look(ref legacyStormUnlocked, "maidCorpsStormProtocolUnlocked", false);

            // 예전 bool은 각각 모든 조건을 완료했을 때만 true였으므로 최대 단계로 정확히 이관할 수 있다.
            if (legacySortieUnlocked)
            {
                sortieProtocolTier = Mathf.Max(sortieProtocolTier, MaxSortieProtocolTier);
            }

            if (legacyStormUnlocked)
            {
                stormProtocolTier = Mathf.Max(stormProtocolTier, MaxStormProtocolTier);
            }
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            MaidCorpsProtocolDef config = MaidCorpsProtocolUtility.Config;
            if (config == null || Find.TickManager == null)
            {
                return;
            }

            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                if (needsInitialReconcile)
                {
                    needsInitialReconcile = false;
                    MaidCorpsProtocolUtility.ReconcileAll();
                }
                return;
            }

            if (needsInitialReconcile)
            {
                needsInitialReconcile = false;
                DiscoverExistingCompletions();
                MaidCorpsProtocolUtility.ReconcileAll();
            }

            if (Find.TickManager.TicksGame % config.reconcileIntervalTicks == 0)
            {
                DiscoverExistingCompletions();
                MaidCorpsProtocolUtility.ReconcileAll();
            }

            // 아주르 임무 진행 중일 때만 가볍게 폴링 (250틱).
            if (azurMissionQuestId >= 0 && Find.TickManager.TicksGame % 250 == 0)
            {
                CheckAzurMission();
            }
        }

        public bool IsAzurFacilityCleared(int facility)
        {
            EnsureAzurFacilityList();
            return facility >= 0 && facility < azurFacilityCleared.Count && azurFacilityCleared[facility];
        }

        public bool HasActiveAzurMission => azurMissionQuestId >= 0;

        public int ActiveAzurMissionFacility => HasActiveAzurMission ? azurMissionFacility : -1;

        public void BeginAzurMission(int facility, Quest quest)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive || quest == null)
            {
                return;
            }

            azurMissionQuestId = quest.id;
            azurMissionFacility = facility;
        }

        private void CheckAzurMission()
        {
            Quest quest = FindQuestById(azurMissionQuestId);
            if (quest == null)
            {
                // 임무가 사라짐(디버그 삭제 등) — 재발주 가능하게 해제.
                azurMissionQuestId = -1;
                azurMissionFacility = -1;
                return;
            }

            QuestState state = quest.State;
            if (state == QuestState.Ongoing || state == QuestState.NotYetAccepted)
            {
                return;
            }

            int facility = azurMissionFacility;
            azurMissionQuestId = -1;
            azurMissionFacility = -1;

            if (state != QuestState.EndedSuccess)
            {
                return; // 실패/무효 — 시설 비트 없이 재발주만 허용.
            }

            EnsureAzurFacilityList();
            if (facility >= 0 && facility < azurFacilityCleared.Count && !azurFacilityCleared[facility])
            {
                azurFacilityCleared[facility] = true;
            }

            int cleared = 0;
            for (int i = 0; i < azurFacilityCleared.Count; i++)
            {
                if (azurFacilityCleared[i])
                {
                    cleared++;
                }
            }

            int before = azurProtocolTier;
            SetAzurProtocolTier(cleared);
            if (azurProtocolTier > before)
            {
                Messages.Message(
                    "MaidnoidAdventures_AzurProtocol_TierUp".Translate(azurProtocolTier, azurProtocolTier * 5),
                    MessageTypeDefOf.PositiveEvent);
            }
        }

        private static Quest FindQuestById(int id)
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return null;
            }

            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].id == id)
                {
                    return quests[i];
                }
            }

            return null;
        }

        public void SetSortieProtocolTier(int tier)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }
            RaiseTier(ref sortieProtocolTier, tier, MaxSortieProtocolTier);
        }

        public void UnlockVivianProtocol()
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }
            Unlock(ref vivianProtocolUnlocked);
        }

        // 기록 수가 늘어날 때마다 호출. 단계가 실제로 오를 때만 재적용한다.
        public void SetVivianProtocolTier(int tier)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }
            tier = Mathf.Clamp(tier, 1, MaxVivianProtocolTier);
            if (tier <= vivianProtocolTier)
            {
                return;
            }

            vivianProtocolTier = tier;
            if (vivianProtocolUnlocked)
            {
                MaidCorpsProtocolUtility.ReconcileAll();
            }
        }

        public void SetStormProtocolTier(int tier)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }
            RaiseTier(ref stormProtocolTier, tier, MaxStormProtocolTier);
        }

        // 아주르는 하위 헤디프가 없고 파견 보상 부스트(Phase 2 하모니 패치)가 이 tier를 실시간으로 읽는다.
        // 따라서 ReconcileAll이 필수는 아니지만, 일관성을 위해 RaiseTier를 함께 쓴다.
        public void SetAzurProtocolTier(int tier)
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }
            RaiseTier(ref azurProtocolTier, tier, MaxAzurProtocolTier);
        }

        private static void Unlock(ref bool unlocked)
        {
            if (unlocked)
            {
                return;
            }

            unlocked = true;
            MaidCorpsProtocolUtility.ReconcileAll();
        }

        private static void RaiseTier(ref int current, int tier, int max)
        {
            tier = Mathf.Clamp(tier, 0, max);
            if (tier <= current)
            {
                return;
            }

            current = tier;
            MaidCorpsProtocolUtility.ReconcileAll();
        }

        private void DiscoverExistingCompletions()
        {
            if (!MaidCorpsProtocolUtility.ScenarioActive)
            {
                return;
            }

            // 각 계열의 모든 플레이어 기체에서 가장 높은 진행도를 찾는다.
            // 전역 단계는 영구 진행도이므로 더 낮은 개별 기체나 소스 누락으로 감소시키지 않는다.
            if (sortieProtocolTier < MaxSortieProtocolTier
                || !vivianProtocolUnlocked || vivianProtocolTier < MaxVivianProtocolTier)
            {
                int discoveredSortieTier = sortieProtocolTier;
                int discoveredVivianTier = vivianProtocolTier;
                bool discoveredVivianUnlock = vivianProtocolUnlocked;

                foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
                {
                    if (pawn?.Faction != Faction.OfPlayer || pawn.Dead)
                    {
                        continue;
                    }

                    // 솔티: 회수한 코어 수 = 단계 (0~10)
                    Comp_SortieCoreProgress sortie = SortieCoreUtility.GetProgress(pawn);
                    if (sortie != null)
                    {
                        discoveredSortieTier = Mathf.Max(discoveredSortieTier,
                            Mathf.Clamp(sortie.RecoveredCores, 0, MaxSortieProtocolTier));
                    }

                    // 비비안: 기록 10권당 1단계 (bool+tier 병행 유지)
                    Comp_VivianResearchProgress vivian = VivianResearchUtility.GetProgress(pawn);
                    if (vivian != null)
                    {
                        if (!discoveredVivianUnlock
                            && vivian.SubmittedDossiers >= Comp_VivianResearchProgress.ProtocolUnlockDossiers)
                        {
                            discoveredVivianUnlock = true;
                        }

                        discoveredVivianTier = Mathf.Max(discoveredVivianTier,
                            Mathf.Clamp(
                                vivian.SubmittedDossiers / Comp_VivianResearchProgress.MilestoneInterval,
                                1, MaxVivianProtocolTier));
                    }

                    if (discoveredSortieTier >= MaxSortieProtocolTier
                        && discoveredVivianUnlock && discoveredVivianTier >= MaxVivianProtocolTier)
                    {
                        break;
                    }
                }

                sortieProtocolTier = discoveredSortieTier;
                vivianProtocolUnlocked = discoveredVivianUnlock;
                vivianProtocolTier = discoveredVivianTier;
            }

            // 스톰: 마리나 항법 인증 + 팬텀 돌격대장 인가 각 1단계 (0~2)
            MarinaFleetProgressWorldComponent fleetProgress = MarinaFleetProgressUtility.Progress;
            if (fleetProgress != null)
            {
                int stormCount = (fleetProgress.StormRewardUnlocked ? 1 : 0)
                                 + (fleetProgress.PhantomsailRewardUnlocked ? 1 : 0);
                stormProtocolTier = Mathf.Max(stormProtocolTier,
                    Mathf.Clamp(stormCount, 0, MaxStormProtocolTier));
            }
        }
    }
}
