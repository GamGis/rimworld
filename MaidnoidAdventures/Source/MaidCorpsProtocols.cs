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
        public List<string> subordinateDefNames = new List<string>();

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

            if (subordinateDefNames == null || subordinateDefNames.Count == 0)
            {
                yield return "subordinateDefNames must contain at least one defName.";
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

        public static bool IsEligibleSubordinate(Pawn pawn)
        {
            string defName = pawn?.def?.defName;
            if (defName == null)
            {
                return false;
            }

            if (subordinateDefNames == null)
            {
                subordinateDefNames = new HashSet<string>(StringComparer.Ordinal);
                MaidCorpsProtocolDef protocolDef = Config;
                if (protocolDef?.subordinateDefNames != null)
                {
                    for (int i = 0; i < protocolDef.subordinateDefNames.Count; i++)
                    {
                        string configuredDefName = protocolDef.subordinateDefNames[i];
                        if (!string.IsNullOrEmpty(configuredDefName))
                        {
                            subordinateDefNames.Add(configuredDefName);
                        }
                    }
                }
            }

            return subordinateDefNames.Contains(defName);
        }

        public static void ReconcilePawn(Pawn pawn)
        {
            if (!IsEligibleSubordinate(pawn))
            {
                return;
            }

            MaidCorpsProtocolWorldComponent progress = Progress;
            bool playerOwned = pawn.Faction == Faction.OfPlayer && !pawn.Dead;
            EnsureHediff(pawn, SortieProtocolHediff, playerOwned && progress?.SortieProtocolUnlocked == true);
            EnsureHediff(pawn, VivianProtocolHediff, playerOwned && progress?.VivianProtocolUnlocked == true);
            EnsureHediff(pawn, StormProtocolHediff, playerOwned && progress?.StormProtocolUnlocked == true);
            EnsureHediff(pawn, AzurProtocolHediff, playerOwned && progress?.AzurProtocolUnlocked == true);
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
