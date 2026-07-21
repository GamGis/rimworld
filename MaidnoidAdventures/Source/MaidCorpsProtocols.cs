using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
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
        private const string SortieProtocolHediffDefName = "MaidnoidAdventures_SortieFrontlineProtocol";
        private const string VivianProtocolHediffDefName = "MaidnoidAdventures_VivianOptimizationProtocol";
        private const string StormProtocolHediffDefName = "MaidnoidAdventures_StormRouteNetworkProtocol";
        private const string AzurProtocolHediffDefName = "MaidnoidAdventures_AzurLogisticsProtocol";

        private static MaidCorpsProtocolDef config;
        private static HashSet<string> subordinateDefNames;
        private static HashSet<string> sortieFamily;
        private static HashSet<string> vivianFamily;
        private static HashSet<string> stormFamily;
        private static HashSet<string> azurFamily;
        private static bool familiesResolved;
        private static HediffDef sortieProtocolHediff;
        private static HediffDef vivianProtocolHediff;
        private static HediffDef stormProtocolHediff;
        private static HediffDef azurProtocolHediff;

        public static MaidCorpsProtocolDef Config => config
            ?? (config = DefDatabase<MaidCorpsProtocolDef>.GetNamedSilentFail(ConfigDefName));

        public static MaidCorpsProtocolWorldComponent Progress =>
            Find.World?.GetComponent<MaidCorpsProtocolWorldComponent>();

        private static HediffDef SortieProtocolHediff => sortieProtocolHediff
            ?? (sortieProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(SortieProtocolHediffDefName));

        private static HediffDef VivianProtocolHediff => vivianProtocolHediff
            ?? (vivianProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(VivianProtocolHediffDefName));

        private static HediffDef StormProtocolHediff => stormProtocolHediff
            ?? (stormProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(StormProtocolHediffDefName));

        private static HediffDef AzurProtocolHediff => azurProtocolHediff
            ?? (azurProtocolHediff = DefDatabase<HediffDef>.GetNamedSilentFail(AzurProtocolHediffDefName));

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
            if (!IsEligibleSubordinate(pawn))
            {
                return;
            }

            EnsureFamilies();
            string defName = pawn.def.defName;
            MaidCorpsProtocolWorldComponent progress = Progress;
            bool playerOwned = pawn.Faction == Faction.OfPlayer && !pawn.Dead;

            // 각 프로토콜은 자기 계열 하위 기체에게만 적용된다.
            EnsureHediff(pawn, SortieProtocolHediff,
                playerOwned && progress?.SortieProtocolUnlocked == true && sortieFamily.Contains(defName));
            EnsureHediff(pawn, VivianProtocolHediff,
                playerOwned && progress?.VivianProtocolUnlocked == true && vivianFamily.Contains(defName));
            EnsureHediff(pawn, StormProtocolHediff,
                playerOwned && progress?.StormProtocolUnlocked == true && stormFamily.Contains(defName));
            EnsureHediff(pawn, AzurProtocolHediff,
                playerOwned && progress?.AzurProtocolUnlocked == true && azurFamily.Contains(defName));
        }

        public static void ReconcileAll()
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                ReconcilePawn(pawn);
            }
        }

        private static void EnsureHediff(Pawn pawn, HediffDef hediffDef, bool shouldHave)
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
                    pawn.health.AddHediff(HediffMaker.MakeHediff(hediffDef, pawn));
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
            MaidCorpsProtocolDef config = MaidCorpsProtocolUtility.Config;
            if (config?.subordinateDefNames == null)
            {
                return;
            }

            for (int i = 0; i < config.subordinateDefNames.Count; i++)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(config.subordinateDefNames[i]);
                if (def?.race == null || !def.race.IsMechanoid)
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
        private bool sortieProtocolUnlocked;
        private bool vivianProtocolUnlocked;
        private bool stormProtocolUnlocked;
        private bool azurProtocolUnlocked;
        private bool needsInitialReconcile = true;

        public bool SortieProtocolUnlocked => sortieProtocolUnlocked;
        public bool VivianProtocolUnlocked => vivianProtocolUnlocked;
        public bool StormProtocolUnlocked => stormProtocolUnlocked;
        public bool AzurProtocolUnlocked => azurProtocolUnlocked;

        public MaidCorpsProtocolWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref sortieProtocolUnlocked, "maidCorpsSortieProtocolUnlocked", false);
            Scribe_Values.Look(ref vivianProtocolUnlocked, "maidCorpsVivianProtocolUnlocked", false);
            Scribe_Values.Look(ref stormProtocolUnlocked, "maidCorpsStormProtocolUnlocked", false);
            Scribe_Values.Look(ref azurProtocolUnlocked, "maidCorpsAzurProtocolUnlocked", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                needsInitialReconcile = true;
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
        }

        public void UnlockSortieProtocol()
        {
            Unlock(ref sortieProtocolUnlocked);
        }

        public void UnlockVivianProtocol()
        {
            Unlock(ref vivianProtocolUnlocked);
        }

        public void UnlockStormProtocol()
        {
            Unlock(ref stormProtocolUnlocked);
        }

        public void UnlockAzurProtocol()
        {
            Unlock(ref azurProtocolUnlocked);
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

        private void DiscoverExistingCompletions()
        {
            if (!sortieProtocolUnlocked || !vivianProtocolUnlocked)
            {
                foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
                {
                    if (pawn?.Faction != Faction.OfPlayer || pawn.Dead)
                    {
                        continue;
                    }

                    if (!sortieProtocolUnlocked
                        && SortieCoreUtility.GetProgress(pawn)?.FullyRestored == true)
                    {
                        sortieProtocolUnlocked = true;
                    }

                    if (!vivianProtocolUnlocked
                        && VivianResearchUtility.GetProgress(pawn)?.FullyCollaborating == true)
                    {
                        vivianProtocolUnlocked = true;
                    }

                    if (sortieProtocolUnlocked && vivianProtocolUnlocked)
                    {
                        break;
                    }
                }
            }

            MarinaFleetProgressWorldComponent fleetProgress = MarinaFleetProgressUtility.Progress;
            if (!stormProtocolUnlocked
                && fleetProgress?.StormRewardUnlocked == true
                && fleetProgress.PhantomsailRewardUnlocked)
            {
                stormProtocolUnlocked = true;
            }
        }
    }
}
