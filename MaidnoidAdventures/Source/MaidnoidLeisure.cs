using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Optional character mods occasionally issue automatic jobs through
    /// APIs intended for direct player orders. That bypasses JobDef's
    /// casualInterruptible contract. Keep the appointment as the owner of
    /// both pawns until it finishes, while still allowing drafted/manual
    /// orders and every job outside MA leisure to behave normally.
    /// </summary>
    internal static class MaidnoidLeisureInterruptionGuard
    {
        private const string MarinaTuneWorkGiverTypeName =
            "StormMarina.WorkGiver_TuneGravEngine";

        private static readonly FieldInfo PawnField =
            AccessTools.Field(typeof(Pawn_JobTracker), "pawn");

        public static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            MethodInfo orderedJob = AccessTools.Method(
                typeof(Pawn_JobTracker),
                nameof(Pawn_JobTracker.TryTakeOrderedJob),
                new[]
                {
                    typeof(Job),
                    typeof(JobTag?),
                    typeof(bool)
                });
            MethodInfo orderedPrefix = AccessTools.Method(
                typeof(MaidnoidLeisureInterruptionGuard),
                nameof(TryTakeOrderedJobPrefix));
            if (orderedJob != null && orderedPrefix != null)
            {
                harmony.Patch(
                    orderedJob,
                    prefix: new HarmonyMethod(orderedPrefix));
            }

            Type marinaWorkGiver = AccessTools.TypeByName(
                MarinaTuneWorkGiverTypeName);
            if (marinaWorkGiver == null)
            {
                return;
            }

            MethodInfo shouldSkip = AccessTools.Method(
                marinaWorkGiver,
                nameof(WorkGiver.ShouldSkip));
            MethodInfo hasJob = AccessTools.Method(
                marinaWorkGiver,
                nameof(WorkGiver_Scanner.HasJobOnThing));
            MethodInfo skipPrefix = AccessTools.Method(
                typeof(MaidnoidLeisureInterruptionGuard),
                nameof(MarinaShouldSkipPrefix));
            MethodInfo hasJobPrefix = AccessTools.Method(
                typeof(MaidnoidLeisureInterruptionGuard),
                nameof(MarinaHasJobOnThingPrefix));
            if (shouldSkip != null && skipPrefix != null)
            {
                harmony.Patch(
                    shouldSkip,
                    prefix: new HarmonyMethod(skipPrefix));
            }

            if (hasJob != null && hasJobPrefix != null)
            {
                harmony.Patch(
                    hasJob,
                    prefix: new HarmonyMethod(hasJobPrefix));
            }
        }

        private static bool TryTakeOrderedJobPrefix(
            Pawn_JobTracker __instance,
            Job job,
            ref bool __result)
        {
            Pawn pawn = PawnField?.GetValue(__instance) as Pawn;
            if (!IsLeisureJob(pawn?.CurJob)
                || job?.def != JobDefOf.Wait_Combat)
            {
                return true;
            }

            // SteelVivian's automatic charger uses TryTakeOrderedJob with
            // Wait_Combat to hold its target. That API marks the job as a
            // player order internally, so casualInterruptible alone cannot
            // distinguish it. A real player can still draft the pawn or give
            // any other explicit order to cancel the appointment.
            __result = false;
            return false;
        }

        private static bool MarinaShouldSkipPrefix(
            Pawn pawn,
            bool forced,
            ref bool __result)
        {
            if (forced || !IsLeisureJob(pawn?.CurJob))
            {
                return true;
            }

            __result = true;
            return false;
        }

        private static bool MarinaHasJobOnThingPrefix(
            Pawn pawn,
            bool forced,
            ref bool __result)
        {
            if (forced || !IsLeisureJob(pawn?.CurJob))
            {
                return true;
            }

            __result = false;
            return false;
        }

        private static bool IsLeisureJob(Job job)
        {
            return job?.def
                    == MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_SpendTimeWithMaidnoid
                || job?.def
                    == MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_JoinMaidnoidLeisure;
        }
    }

    internal enum MaidnoidLeisureActivity
    {
        Meal = 1,
        Walk = 2,
        Nap = 3,
        VivianChess = 10,
        VivianTelevision = 11,
        VivianStargazing = 12,
        GraceCrafting = 20,
        GraceSalvage = 21,
        CinderPaperwork = 30,
        CinderTeaBreak = 31,
        ReginaRulesReview = 40,
        ReginaMiningSurvey = 41,
        MagnaArtilleryPlotting = 50,
        MagnaWeaponMaintenance = 51,
        SortiePhotoSession = 60,
        SortieDecorating = 61,
        BusterTacticalReview = 70,
        BusterFiringDrill = 71,
        AzurRouteMapping = 80,
        AzurSupplySorting = 81,
        ShepherdiInfirmaryRound = 90,
        ShepherdiEvacuationPlanning = 91,
        RavenOverwatch = 100,
        RavenTargetPractice = 101,
        MarinaNavigationChart = 110,
        MarinaEngineInspection = 111,
        PhantomFishing = 120,
        PhantomCooking = 121,
        SeirenFlightSimulation = 130,
        SeirenCounseling = 131
    }

    internal enum MaidnoidLeisureDestination
    {
        General,
        Outdoors,
        Dining,
        Rest,
        Recreation,
        Television,
        Telescope,
        Workshop,
        Water,
        Medical,
        Tactical
    }

    internal sealed class MaidnoidLeisureDefinition
    {
        public readonly MaidnoidLeisureActivity Activity;
        public readonly int RequiredAffinity;
        public readonly MaidnoidLeisureDestination Destination;

        public MaidnoidLeisureDefinition(
            MaidnoidLeisureActivity activity,
            int requiredAffinity,
            MaidnoidLeisureDestination destination)
        {
            Activity = activity;
            RequiredAffinity = requiredAffinity;
            Destination = destination;
        }

        public string Label =>
            ("MaidnoidAdventures_Leisure_"
                + Activity
                + "_Label").Translate();

        public string GroupInvitation
        {
            get
            {
                string suffix = Activity switch
                {
                    MaidnoidLeisureActivity.Meal => "Meal",
                    MaidnoidLeisureActivity.Walk => "Walk",
                    MaidnoidLeisureActivity.Nap => "Nap",
                    _ => "Generic"
                };
                return ("MaidnoidAdventures_Leisure_GroupInvitation_"
                    + suffix).Translate();
            }
        }

        public string StoryKey(string dialogueKey)
        {
            if (Activity == MaidnoidLeisureActivity.Meal
                || Activity == MaidnoidLeisureActivity.Walk
                || Activity == MaidnoidLeisureActivity.Nap)
            {
                return "MaidnoidAdventures_Leisure_"
                    + dialogueKey
                    + "_"
                    + Activity
                    + "_Story";
            }

            return "MaidnoidAdventures_Leisure_"
                + Activity
                + "_Story";
        }
    }

    internal static class MaidnoidLeisureRegistry
    {
        private static readonly MaidnoidLeisureDefinition Meal =
            new MaidnoidLeisureDefinition(
                MaidnoidLeisureActivity.Meal,
                0,
                MaidnoidLeisureDestination.Dining);

        private static readonly MaidnoidLeisureDefinition Walk =
            new MaidnoidLeisureDefinition(
                MaidnoidLeisureActivity.Walk,
                0,
                MaidnoidLeisureDestination.Outdoors);

        private static readonly MaidnoidLeisureDefinition Nap =
            new MaidnoidLeisureDefinition(
                MaidnoidLeisureActivity.Nap,
                30,
                MaidnoidLeisureDestination.Rest);

        private static readonly Dictionary<string, MaidnoidLeisureDefinition[]>
            PersonalActivities =
                new Dictionary<string, MaidnoidLeisureDefinition[]>
                {
                    {
                        "Vivian",
                        new[]
                        {
                            Define(MaidnoidLeisureActivity.VivianChess, 30, MaidnoidLeisureDestination.Recreation),
                            Define(MaidnoidLeisureActivity.VivianTelevision, 30, MaidnoidLeisureDestination.Television),
                            Define(MaidnoidLeisureActivity.VivianStargazing, 70, MaidnoidLeisureDestination.Telescope)
                        }
                    },
                    {
                        "Grace",
                        Pair(
                            MaidnoidLeisureActivity.GraceCrafting,
                            MaidnoidLeisureDestination.Workshop,
                            MaidnoidLeisureActivity.GraceSalvage,
                            MaidnoidLeisureDestination.Workshop)
                    },
                    {
                        "CinderChariot",
                        Pair(
                            MaidnoidLeisureActivity.CinderPaperwork,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.CinderTeaBreak,
                            MaidnoidLeisureDestination.Dining)
                    },
                    {
                        "TechRegina",
                        Pair(
                            MaidnoidLeisureActivity.ReginaRulesReview,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.ReginaMiningSurvey,
                            MaidnoidLeisureDestination.Outdoors)
                    },
                    {
                        "Magna",
                        Pair(
                            MaidnoidLeisureActivity.MagnaArtilleryPlotting,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.MagnaWeaponMaintenance,
                            MaidnoidLeisureDestination.Workshop)
                    },
                    {
                        "Sortie",
                        Pair(
                            MaidnoidLeisureActivity.SortiePhotoSession,
                            MaidnoidLeisureDestination.Outdoors,
                            MaidnoidLeisureActivity.SortieDecorating,
                            MaidnoidLeisureDestination.Workshop)
                    },
                    {
                        "SortieBuster",
                        Pair(
                            MaidnoidLeisureActivity.BusterTacticalReview,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.BusterFiringDrill,
                            MaidnoidLeisureDestination.Outdoors)
                    },
                    {
                        "Azur",
                        Pair(
                            MaidnoidLeisureActivity.AzurRouteMapping,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.AzurSupplySorting,
                            MaidnoidLeisureDestination.Workshop)
                    },
                    {
                        "Shepherdi",
                        Pair(
                            MaidnoidLeisureActivity.ShepherdiInfirmaryRound,
                            MaidnoidLeisureDestination.Medical,
                            MaidnoidLeisureActivity.ShepherdiEvacuationPlanning,
                            MaidnoidLeisureDestination.Tactical)
                    },
                    {
                        "DaggerRaven",
                        Pair(
                            MaidnoidLeisureActivity.RavenOverwatch,
                            MaidnoidLeisureDestination.Outdoors,
                            MaidnoidLeisureActivity.RavenTargetPractice,
                            MaidnoidLeisureDestination.Outdoors)
                    },
                    {
                        "Marina",
                        Pair(
                            MaidnoidLeisureActivity.MarinaNavigationChart,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.MarinaEngineInspection,
                            MaidnoidLeisureDestination.Workshop)
                    },
                    {
                        "Phantom",
                        Pair(
                            MaidnoidLeisureActivity.PhantomFishing,
                            MaidnoidLeisureDestination.Water,
                            MaidnoidLeisureActivity.PhantomCooking,
                            MaidnoidLeisureDestination.Dining)
                    },
                    {
                        "Seiren",
                        Pair(
                            MaidnoidLeisureActivity.SeirenFlightSimulation,
                            MaidnoidLeisureDestination.Tactical,
                            MaidnoidLeisureActivity.SeirenCounseling,
                            MaidnoidLeisureDestination.Rest)
                    }
                };

        private static MaidnoidLeisureDefinition Define(
            MaidnoidLeisureActivity activity,
            int affinity,
            MaidnoidLeisureDestination destination)
        {
            return new MaidnoidLeisureDefinition(
                activity,
                affinity,
                destination);
        }

        private static MaidnoidLeisureDefinition[] Pair(
            MaidnoidLeisureActivity first,
            MaidnoidLeisureDestination firstDestination,
            MaidnoidLeisureActivity second,
            MaidnoidLeisureDestination secondDestination)
        {
            return new[]
            {
                Define(first, 30, firstDestination),
                Define(second, 70, secondDestination)
            };
        }

        public static IEnumerable<MaidnoidLeisureDefinition> For(
            MaidnoidAffinityProfile profile)
        {
            yield return Meal;
            yield return Walk;
            yield return Nap;

            if (profile != null
                && PersonalActivities.TryGetValue(
                    profile.DialogueKey,
                    out MaidnoidLeisureDefinition[] personal))
            {
                foreach (MaidnoidLeisureDefinition definition in personal)
                {
                    yield return definition;
                }
            }
        }

        public static MaidnoidLeisureDefinition Get(
            MaidnoidLeisureActivity activity)
        {
            if (activity == MaidnoidLeisureActivity.Meal)
            {
                return Meal;
            }

            if (activity == MaidnoidLeisureActivity.Walk)
            {
                return Walk;
            }

            if (activity == MaidnoidLeisureActivity.Nap)
            {
                return Nap;
            }

            foreach (MaidnoidLeisureDefinition[] definitions
                in PersonalActivities.Values)
            {
                MaidnoidLeisureDefinition found =
                    Array.Find(definitions, item => item.Activity == activity);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }

    internal static class MaidnoidLeisureBedUtility
    {
        private const int DefaultHaremBedCapacity = 8;
        private const string HaremBedCompTypeName =
            "HaremBed.Comp_HaremBed";
        private const string HaremBedUtilityTypeName =
            "HaremBed.HaremBedUtil";
        private static bool reflectionResolved;
        private static Type haremBedCompType;
        private static FieldInfo haremBedEnabledField;
        private static PropertyInfo haremBedCapacityProperty;

        public static int CapacityFor(Building_Bed bed)
        {
            if (bed == null)
            {
                return 0;
            }

            return IsHaremBed(bed)
                ? Math.Max(
                    bed.SleepingSlotsCount,
                    ReadHaremBedCapacity())
                : bed.SleepingSlotsCount;
        }

        public static List<IntVec3> BuildSleepingPositions(
            Building_Bed bed,
            int count)
        {
            var positions = new List<IntVec3>();
            if (bed == null
                || count <= 0
                || bed.SleepingSlotsCount <= 0)
            {
                return positions;
            }

            bool pileUp = IsHaremBed(bed);
            int available = CapacityFor(bed);
            int actualCount = Math.Min(count, available);
            for (int index = 0; index < actualCount; index++)
            {
                int slotIndex = pileUp
                    ? index % bed.SleepingSlotsCount
                    : index;
                positions.Add(bed.GetSleepingSlotPos(slotIndex));
            }

            return positions;
        }

        public static bool IsHaremBed(Building_Bed bed)
        {
            if (bed == null)
            {
                return false;
            }

            ResolveReflection();
            if (haremBedCompType == null
                || haremBedEnabledField == null
                || bed.AllComps == null)
            {
                return false;
            }

            try
            {
                foreach (ThingComp comp in bed.AllComps)
                {
                    if (comp != null
                        && haremBedCompType.IsInstanceOfType(comp)
                        && haremBedEnabledField.GetValue(comp)
                            is bool enabled)
                    {
                        return enabled;
                    }
                }
            }
            catch
            {
                // Harem Bed is optional. Reflection failure falls back to
                // the bed's ordinary sleeping slot count.
            }

            return false;
        }

        public static Toil MakeBedNapToil(
            TargetIndex bedIndex,
            int durationTicks)
        {
            Toil nap = ToilMaker.MakeToil("MaidnoidBedNap");
            nap.initAction = delegate
            {
                Pawn actor = nap.actor;
                actor.pather?.StopDead();
                actor.jobs.posture = PawnPosture.LayingInBed;
                PortraitsCache.SetDirty(actor);
            };
            nap.defaultCompleteMode = ToilCompleteMode.Delay;
            nap.defaultDuration = durationTicks;
            nap.AddFinishAction(delegate
            {
                Pawn actor = nap.actor;
                if (actor == null || actor.Destroyed)
                {
                    return;
                }

                actor.jobs.posture = actor.Downed
                    ? PawnPosture.LayingOnGroundNormal
                    : PawnPosture.Standing;
                PortraitsCache.SetDirty(actor);
            });
            nap.FailOnDespawnedOrNull(bedIndex);
            return nap;
        }

        private static void ResolveReflection()
        {
            if (reflectionResolved)
            {
                return;
            }

            reflectionResolved = true;
            haremBedCompType =
                AccessTools.TypeByName(HaremBedCompTypeName);
            haremBedEnabledField = haremBedCompType == null
                ? null
                : AccessTools.Field(
                    haremBedCompType,
                    "isHaremBed");

            Type utilityType =
                AccessTools.TypeByName(HaremBedUtilityTypeName);
            haremBedCapacityProperty = utilityType == null
                ? null
                : AccessTools.Property(
                    utilityType,
                    "ConfiguredCapacity");
        }

        private static int ReadHaremBedCapacity()
        {
            ResolveReflection();
            try
            {
                if (haremBedCapacityProperty?.GetValue(null)
                    is int reflectedCapacity
                    && reflectedCapacity > 1)
                {
                    return reflectedCapacity;
                }
            }
            catch
            {
                // Harem Bed is optional. Old or incompatible versions retain
                // MA's conservative eight-person fallback.
            }

            return DefaultHaremBedCapacity;
        }
    }

    internal static class MaidnoidLeisureCoordinator
    {
        private const int ActivityTicks = 1500;
        private const int CompanionExtraTicks = 120;
        private const int RendezvousTimeoutTicks = 7500;
        private const int MaximumExtraCompanionsOutsideWalk = 2;

        public static void OpenActivityMenu(
            Pawn colonist,
            Pawn namedMaidnoid,
            MaidnoidAffinityProfile profile)
        {
            if (!CanStart(colonist, namedMaidnoid, profile))
            {
                return;
            }

            int affinity =
                MaidnoidAffinityUtility.Progress?.GetAffinity(
                    profile,
                    colonist) ?? 0;
            bool canSpendTime =
                MaidnoidAffinityUtility.Progress?.CanSpendTimeToday(
                    profile,
                    colonist) != false;
            var options = new List<FloatMenuOption>();

            foreach (MaidnoidLeisureDefinition definition
                in MaidnoidLeisureRegistry.For(profile))
            {
                MaidnoidLeisureDefinition captured = definition;
                string label = captured.Label;
                if (!canSpendTime)
                {
                    options.Add(
                        new FloatMenuOption(
                            label
                                + " ("
                                + "MaidnoidAdventures_Leisure_DailyUsed"
                                    .Translate()
                                + ")",
                            null));
                    continue;
                }

                if (affinity < captured.RequiredAffinity)
                {
                    options.Add(
                        new FloatMenuOption(
                            label
                                + " ("
                                + "MaidnoidAdventures_Leisure_Locked"
                                    .Translate(captured.RequiredAffinity)
                                + ")",
                            null));
                    continue;
                }

                options.Add(
                    new FloatMenuOption(
                        label,
                        () => PlanActivity(
                            colonist,
                            namedMaidnoid,
                            profile,
                            captured),
                        MenuOptionPriority.Default,
                        null,
                        namedMaidnoid));
            }

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        private static void PlanActivity(
            Pawn colonist,
            Pawn namedMaidnoid,
            MaidnoidAffinityProfile profile,
            MaidnoidLeisureDefinition definition)
        {
            if (!CanStart(colonist, namedMaidnoid, profile))
            {
                return;
            }

            Thing mealSource = null;
            if (definition.Activity == MaidnoidLeisureActivity.Meal)
            {
                if (colonist.needs?.food == null
                    || colonist.needs.food.NutritionWanted <= 0.05f)
                {
                    Messages.Message(
                        "MaidnoidAdventures_Leisure_NotHungry"
                            .Translate(),
                        colonist,
                        MessageTypeDefOf.RejectInput,
                        false);
                    return;
                }

                if (!FoodUtility.TryFindBestFoodSourceFor(
                        colonist,
                        colonist,
                        false,
                        out mealSource,
                        out _,
                        canRefillDispenser: true,
                        canUseInventory: true,
                        allowCorpse: false))
                {
                    Messages.Message(
                        "MaidnoidAdventures_Leisure_NoFood"
                            .Translate(),
                        colonist,
                        MessageTypeDefOf.RejectInput,
                        false);
                    return;
                }
            }

            List<IntVec3> walkingRoute = null;
            Building_Bed napBed = null;
            IntVec3 destination;
            bool destinationFound;
            if (definition.Activity == MaidnoidLeisureActivity.Walk)
            {
                destinationFound = TryFindWalkingRoute(
                    colonist,
                    out walkingRoute);
                destination = destinationFound
                    ? walkingRoute[0]
                    : IntVec3.Invalid;
            }
            else if (definition.Activity
                == MaidnoidLeisureActivity.Nap)
            {
                destinationFound = TryFindNapBed(
                    colonist,
                    namedMaidnoid,
                    out napBed);
                destination = destinationFound
                    ? napBed.Position
                    : IntVec3.Invalid;
            }
            else
            {
                destinationFound = TryFindDestination(
                    colonist,
                    definition.Destination,
                    out destination);
            }

            if (!destinationFound)
            {
                Messages.Message(
                    "MaidnoidAdventures_Leisure_NoDestination"
                        .Translate(),
                    colonist,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            List<Pawn> interested =
                FindInterestedCompanions(
                    colonist,
                    namedMaidnoid,
                    definition.Activity
                        == MaidnoidLeisureActivity.Walk
                        ? int.MaxValue
                        : definition.Activity
                            == MaidnoidLeisureActivity.Nap
                            ? Math.Max(
                                0,
                                MaidnoidLeisureBedUtility
                                    .CapacityFor(napBed)
                                    - 2)
                            : MaximumExtraCompanionsOutsideWalk,
                    napBed);
            if (interested.Count == 0)
            {
                StartActivity(
                    colonist,
                    namedMaidnoid,
                    definition,
                    destination,
                    walkingRoute,
                    napBed,
                    mealSource,
                    new List<Pawn>());
                return;
            }

            string names = interested
                .Select(DisplayNameFor)
                .ToCommaList(true);
            Find.WindowStack?.Add(
                new Dialog_MessageBox(
                    "MaidnoidAdventures_Leisure_GroupPrompt"
                        .Translate(
                            namedMaidnoid.LabelShortCap,
                            names,
                            definition.GroupInvitation),
                    "MaidnoidAdventures_Leisure_Together".Translate(),
                    () => StartActivity(
                        colonist,
                        namedMaidnoid,
                        definition,
                        destination,
                        walkingRoute,
                        napBed,
                        mealSource,
                        interested),
                    "MaidnoidAdventures_Leisure_Alone".Translate(),
                    () => StartActivity(
                        colonist,
                        namedMaidnoid,
                        definition,
                        destination,
                        walkingRoute,
                        napBed,
                        mealSource,
                        new List<Pawn>()),
                    "MaidnoidAdventures_Leisure_GroupTitle".Translate()));
        }

        private static List<Pawn> FindInterestedCompanions(
            Pawn colonist,
            Pawn selected,
            int maximumExtraCompanions,
            Building_Bed napBed)
        {
            var candidates = new List<Pawn>();
            if (colonist?.Map == null)
            {
                return candidates;
            }

            foreach (Pawn pawn in colonist.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == selected
                    || pawn?.Faction != Faction.OfPlayer
                    || pawn.Downed
                    || pawn.InMentalState
                    || !MaidnoidAffinityUtility.IsControllerOf(
                        colonist,
                        pawn)
                    || !MaidnoidAffinityProfiles.TryGet(
                        pawn,
                        out MaidnoidAffinityProfile profile)
                    || MaidnoidAffinityUtility.Progress
                        ?.CanSpendTimeToday(profile, colonist) == false
                    || (MaidnoidAffinityUtility.Progress?.GetAffinity(
                            profile,
                            colonist) ?? 0) < 30
                    || !colonist.CanReach(
                        pawn,
                        PathEndMode.Touch,
                        Danger.Some)
                    || napBed != null
                        && !pawn.CanReach(
                            napBed,
                            PathEndMode.OnCell,
                            Danger.Some))
                {
                    continue;
                }

                candidates.Add(pawn);
            }

            candidates.Sort(
                (left, right) =>
                {
                    MaidnoidAffinityProfiles.TryGet(
                        left,
                        out MaidnoidAffinityProfile leftProfile);
                    MaidnoidAffinityProfiles.TryGet(
                        right,
                        out MaidnoidAffinityProfile rightProfile);
                    int leftAffinity =
                        MaidnoidAffinityUtility.Progress?.GetAffinity(
                            leftProfile,
                            colonist) ?? 0;
                    int rightAffinity =
                        MaidnoidAffinityUtility.Progress?.GetAffinity(
                            rightProfile,
                            colonist) ?? 0;
                    int comparison =
                        rightAffinity.CompareTo(leftAffinity);
                    return comparison != 0
                        ? comparison
                        : left.thingIDNumber.CompareTo(
                            right.thingIDNumber);
                });

            if (candidates.Count > maximumExtraCompanions)
            {
                candidates.RemoveRange(
                    maximumExtraCompanions,
                    candidates.Count
                        - maximumExtraCompanions);
            }

            return candidates;
        }

        private static void StartActivity(
            Pawn colonist,
            Pawn selected,
            MaidnoidLeisureDefinition definition,
            IntVec3 destination,
            List<IntVec3> walkingRoute,
            Building_Bed napBed,
            Thing mealSource,
            List<Pawn> extras)
        {
            if (!CanStart(
                    colonist,
                    selected,
                    GetProfile(selected)))
            {
                return;
            }

            var participants = new List<Pawn> { selected };
            if (extras != null)
            {
                participants.AddRange(
                    extras.Where(
                        pawn => pawn != null
                            && pawn != selected
                            && pawn.Spawned
                            && pawn.Map == colonist.Map
                            && MaidnoidAffinityProfiles.TryGet(
                                pawn,
                                out MaidnoidAffinityProfile extraProfile)
                            && MaidnoidAffinityUtility.Progress
                                ?.CanSpendTimeToday(
                                    extraProfile,
                                    colonist) != false));
            }

            bool walking =
                definition.Activity == MaidnoidLeisureActivity.Walk;
            bool napping =
                definition.Activity == MaidnoidLeisureActivity.Nap;
            if (napping)
            {
                int maximumMaidnoids = Math.Max(
                    0,
                    MaidnoidLeisureBedUtility.CapacityFor(napBed) - 1);
                if (participants.Count > maximumMaidnoids)
                {
                    participants.RemoveRange(
                        maximumMaidnoids,
                        participants.Count - maximumMaidnoids);
                }
            }

            List<IntVec3> positions = null;
            List<IntVec3> napPositions = null;
            if (napping)
            {
                napPositions =
                    MaidnoidLeisureBedUtility.BuildSleepingPositions(
                        napBed,
                        participants.Count + 1);
            }
            else if (!walking)
            {
                positions = FindParticipantCells(
                    colonist,
                    destination,
                    participants);
            }

            if (napping
                && (napBed == null
                    || napPositions.Count
                        < participants.Count + 1)
                || !walking
                    && !napping
                    && positions.Count < participants.Count)
            {
                Messages.Message(
                    "MaidnoidAdventures_Leisure_NoDestination"
                        .Translate(),
                    colonist,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job mainJob;
            if (definition.Activity == MaidnoidLeisureActivity.Meal)
            {
                if (mealSource == null
                    || mealSource.Destroyed
                    || mealSource is not Building_NutrientPasteDispenser
                        && !mealSource.IngestibleNow)
                {
                    Messages.Message(
                        "MaidnoidAdventures_Leisure_NoFood"
                            .Translate(),
                        colonist,
                        MessageTypeDefOf.RejectInput,
                        false);
                    return;
                }

                mainJob = JobMaker.MakeJob(
                    MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_SpendTimeWithMaidnoid,
                    mealSource,
                    selected,
                    destination);
            }
            else
            {
                mainJob = JobMaker.MakeJob(
                    MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_SpendTimeWithMaidnoid,
                    napping ? napPositions[0] : destination,
                    selected);
            }
            mainJob.count = (int)definition.Activity;
            mainJob.playerForced = true;
            if (walking)
            {
                mainJob.locomotionUrgency =
                    LocomotionUrgency.Walk;
            }
            if (napping)
            {
                mainJob.targetC = napBed;
            }
            mainJob.targetQueueB = participants
                .Select(pawn => new LocalTargetInfo(pawn))
                .ToList();
            if (walkingRoute != null && walkingRoute.Count > 1)
            {
                mainJob.targetQueueA = walkingRoute
                    .Skip(1)
                    .Select(cell => new LocalTargetInfo(cell))
                    .ToList();
            }

            colonist.jobs.TryTakeOrderedJob(mainJob, JobTag.Misc);

            for (int index = 0; index < participants.Count; index++)
            {
                Pawn participant = participants[index];
                Job companionJob = JobMaker.MakeJob(
                    MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_JoinMaidnoidLeisure,
                    walking
                        ? destination
                        : napping
                            ? napPositions[index + 1]
                            : positions[index],
                    colonist);
                companionJob.count = (int)definition.Activity;
                companionJob.locomotionUrgency =
                    LocomotionUrgency.Walk;
                if (napping)
                {
                    companionJob.targetC = napBed;
                }

                companionJob.expiryInterval =
                    ActivityTicks
                    + CompanionExtraTicks
                    + RendezvousTimeoutTicks
                    + 2500;
                companionJob.playerForced = true;
                participant.jobs.TryTakeOrderedJob(
                    companionJob,
                    JobTag.Misc);
            }
        }

        private static string DisplayNameFor(Pawn pawn)
        {
            return pawn?.LabelShortCap ?? string.Empty;
        }

        private static bool CanStart(
            Pawn colonist,
            Pawn namedMaidnoid,
            MaidnoidAffinityProfile profile)
        {
            return profile != null
                && colonist?.Spawned == true
                && namedMaidnoid?.Spawned == true
                && colonist.Map == namedMaidnoid.Map
                && colonist.Faction == Faction.OfPlayer
                && namedMaidnoid.Faction == Faction.OfPlayer
                && MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    namedMaidnoid)
                && !colonist.Downed
                && !colonist.InMentalState
                && !namedMaidnoid.Downed
                && !namedMaidnoid.InMentalState;
        }

        private static MaidnoidAffinityProfile GetProfile(Pawn pawn)
        {
            MaidnoidAffinityProfiles.TryGet(
                pawn,
                out MaidnoidAffinityProfile profile);
            return profile;
        }

        private static List<IntVec3> FindParticipantCells(
            Pawn colonist,
            IntVec3 center,
            IReadOnlyList<Pawn> participants)
        {
            var result = new List<IntVec3>();
            if (colonist?.Map == null || participants == null)
            {
                return result;
            }

            Map map = colonist.Map;
            List<IntVec3> candidates =
                GenRadial.RadialCellsAround(center, 4.9f, true)
                    .Where(cell => cell != center
                        && cell.InBounds(map)
                        && cell.Walkable(map)
                        && GenSight.LineOfSight(center, cell, map))
                    .ToList();
            foreach (Pawn participant in participants)
            {
                IntVec3 best = IntVec3.Invalid;
                float bestDistance = float.MaxValue;
                foreach (IntVec3 cell in candidates)
                {
                    if (result.Contains(cell)
                        || participant?.Map != map
                        || !participant.CanReach(
                            cell,
                            PathEndMode.OnCell,
                            Danger.Some))
                    {
                        continue;
                    }

                    float distance =
                        participant.Position.DistanceToSquared(cell);
                    if (distance < bestDistance)
                    {
                        best = cell;
                        bestDistance = distance;
                    }
                }

                if (!best.IsValid)
                {
                    break;
                }

                result.Add(best);
            }

            return result;
        }

        private static bool TryFindNapBed(
            Pawn colonist,
            Pawn selected,
            out Building_Bed result)
        {
            result = null;
            if (colonist?.Map == null || selected?.Map != colonist.Map)
            {
                return false;
            }

            Building_Bed ownedBed = colonist.ownership?.OwnedBed;
            if (IsUsableNapBed(ownedBed, colonist, selected))
            {
                result = ownedBed;
                return true;
            }

            float bestDistance = float.MaxValue;
            foreach (Building_Bed bed
                in colonist.Map.listerBuildings
                    .AllBuildingsColonistOfClass<Building_Bed>())
            {
                if (!IsUsableNapBed(bed, colonist, selected))
                {
                    continue;
                }

                float distance =
                    colonist.Position.DistanceToSquared(bed.Position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    result = bed;
                }
            }

            return result != null;
        }

        private static bool IsUsableNapBed(
            Building_Bed bed,
            Pawn colonist,
            Pawn selected)
        {
            if (bed?.Spawned != true
                || bed.Map != colonist.Map
                || bed.Medical
                || bed.ForPrisoners
                || bed.def?.building?.bed_humanlike != true
                || MaidnoidLeisureBedUtility.CapacityFor(bed) < 2
                || bed.CurOccupants.Any()
                || bed.OwnersForReading.Count > 0
                    && !bed.OwnersForReading.Contains(colonist)
                || !colonist.CanReach(
                    bed,
                    PathEndMode.OnCell,
                    Danger.Some)
                || !selected.CanReach(
                    bed,
                    PathEndMode.OnCell,
                    Danger.Some))
            {
                return false;
            }

            int capacity =
                MaidnoidLeisureBedUtility.CapacityFor(bed);
            return colonist.CanReserve(
                    bed,
                    capacity,
                    0,
                    null,
                    false)
                && selected.CanReserve(
                    bed,
                    capacity,
                    0,
                    null,
                    false);
        }

        private static bool TryFindDestination(
            Pawn colonist,
            MaidnoidLeisureDestination destination,
            out IntVec3 result)
        {
            result = IntVec3.Invalid;
            if (colonist?.Map == null)
            {
                return false;
            }

            if (destination == MaidnoidLeisureDestination.Dining)
            {
                return TryFindDiningDestination(colonist, out result);
            }

            string[] tokens = TokensFor(destination);
            if (tokens.Length > 0
                && TryFindBuildingDestination(
                    colonist,
                    tokens,
                    out result))
            {
                return true;
            }

            if (RequiresMatchingFeature(destination))
            {
                return false;
            }

            bool needsOutdoors =
                destination == MaidnoidLeisureDestination.Outdoors
                || destination == MaidnoidLeisureDestination.Water;
            bool needsWater =
                destination == MaidnoidLeisureDestination.Water;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(
                colonist.Position,
                24.9f,
                false))
            {
                if (!cell.InBounds(colonist.Map)
                    || !cell.Walkable(colonist.Map)
                    || !colonist.CanReach(
                        cell,
                        PathEndMode.OnCell,
                        Danger.Some)
                    || needsOutdoors
                        && cell.GetRoof(colonist.Map) != null
                    || needsWater
                        && !HasAdjacentWater(cell, colonist.Map))
                {
                    continue;
                }

                result = cell;
                return true;
            }

            return false;
        }

        private static bool TryFindDiningDestination(
            Pawn colonist,
            out IntVec3 result)
        {
            result = IntVec3.Invalid;
            float bestDistance = float.MaxValue;
            foreach (Building building
                in colonist.Map.listerBuildings.allBuildingsColonist)
            {
                if (building?.Spawned != true
                    || building.def?.building?.isSittable != true
                    || building.IsForbidden(colonist)
                    || building.IsBurning()
                    || !Toils_Ingest.TryFindFreeSittingSpotOnThing(
                        building,
                        colonist,
                        out IntVec3 candidate)
                    || candidate.Fogged(colonist.Map)
                    || !HasAdjacentEatSurface(candidate, colonist.Map)
                    || !colonist.CanReach(
                        candidate,
                        PathEndMode.OnCell,
                        Danger.Some))
                {
                    continue;
                }

                float distance =
                    colonist.Position.DistanceToSquared(candidate);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    result = candidate;
                }
            }

            return result.IsValid;
        }

        private static bool HasAdjacentEatSurface(
            IntVec3 cell,
            Map map)
        {
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                Building edifice = (cell + direction).GetEdifice(map);
                if (edifice?.def?.surfaceType == SurfaceType.Eat)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryFindWalkingRoute(
            Pawn colonist,
            out List<IntVec3> route)
        {
            route = new List<IntVec3>();
            if (colonist?.Map == null)
            {
                return false;
            }

            IntVec3 start = colonist.Position;
            if (!TryFindOutdoorWaypoint(
                    colonist,
                    start,
                    6,
                    12,
                    cell => cell.DistanceToSquared(start) >= 36,
                    out IntVec3 first)
                || !TryFindOutdoorWaypoint(
                    colonist,
                    first,
                    6,
                    12,
                    cell => cell.DistanceToSquared(start) <= 400,
                    out IntVec3 second)
                || !TryFindOutdoorWaypoint(
                    colonist,
                    second,
                    6,
                    12,
                    cell => cell.DistanceToSquared(start) <= 400
                        && cell != first,
                    out IntVec3 third)
                || !TryFindOutdoorWaypoint(
                    colonist,
                    start,
                    2,
                    6,
                    cell => cell != first
                        && cell != second
                        && cell != third,
                    out IntVec3 homeward))
            {
                route.Clear();
                return false;
            }

            route.Add(first);
            route.Add(second);
            route.Add(third);
            route.Add(homeward);
            return true;
        }

        private static bool TryFindOutdoorWaypoint(
            Pawn colonist,
            IntVec3 center,
            int minimumRadius,
            int maximumRadius,
            Predicate<IntVec3> extraValidator,
            out IntVec3 result)
        {
            Map map = colonist.Map;
            return CellFinder.TryFindRandomCellNear(
                center,
                map,
                maximumRadius,
                cell => cell.InBounds(map)
                    && cell.DistanceToSquared(center)
                        >= minimumRadius * minimumRadius
                    && cell.Walkable(map)
                    && cell.GetRoof(map) == null
                    && !cell.Fogged(map)
                    && colonist.CanReach(
                        cell,
                        PathEndMode.OnCell,
                        Danger.Some)
                    && (extraValidator == null
                        || extraValidator(cell)),
                out result);
        }

        private static bool RequiresMatchingFeature(
            MaidnoidLeisureDestination destination)
        {
            return destination
                    == MaidnoidLeisureDestination.Recreation
                || destination
                    == MaidnoidLeisureDestination.Television
                || destination
                    == MaidnoidLeisureDestination.Telescope
                || destination
                    == MaidnoidLeisureDestination.Workshop
                || destination
                    == MaidnoidLeisureDestination.Medical;
        }

        private static bool TryFindBuildingDestination(
            Pawn colonist,
            string[] tokens,
            out IntVec3 result)
        {
            result = IntVec3.Invalid;
            Building best = null;
            float bestDistance = float.MaxValue;
            foreach (Building building
                in colonist.Map.listerBuildings.allBuildingsColonist)
            {
                if (building?.Spawned != true
                    || !ContainsAny(
                        building.def?.defName,
                        tokens))
                {
                    continue;
                }

                IntVec3 candidate = building.InteractionCell;
                if (!candidate.IsValid
                    || !candidate.InBounds(colonist.Map)
                    || !candidate.Walkable(colonist.Map)
                    || !colonist.CanReach(
                        candidate,
                        PathEndMode.OnCell,
                        Danger.Some))
                {
                    continue;
                }

                float distance =
                    colonist.Position.DistanceToSquared(candidate);
                if (distance < bestDistance)
                {
                    best = building;
                    bestDistance = distance;
                    result = candidate;
                }
            }

            return best != null;
        }

        private static bool ContainsAny(
            string value,
            string[] tokens)
        {
            if (value.NullOrEmpty())
            {
                return false;
            }

            foreach (string token in tokens)
            {
                if (value.IndexOf(
                        token,
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasAdjacentWater(
            IntVec3 cell,
            Map map)
        {
            for (int deltaX = -1; deltaX <= 1; deltaX++)
            {
                for (int deltaZ = -1; deltaZ <= 1; deltaZ++)
                {
                    if (deltaX == 0 && deltaZ == 0)
                    {
                        continue;
                    }

                    IntVec3 adjacent =
                        new IntVec3(
                            cell.x + deltaX,
                            cell.y,
                            cell.z + deltaZ);
                    if (!adjacent.InBounds(map))
                    {
                        continue;
                    }

                    string terrainName =
                        map.terrainGrid.TerrainAt(adjacent)?.defName;
                    if (terrainName?.IndexOf(
                            "Water",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string[] TokensFor(
            MaidnoidLeisureDestination destination)
        {
            return destination switch
            {
                MaidnoidLeisureDestination.Dining =>
                    new[] { "Table" },
                MaidnoidLeisureDestination.Rest =>
                    new[] { "Bed", "Cushion" },
                MaidnoidLeisureDestination.Recreation =>
                    new[] { "Chess", "GameOfUr", "Poker" },
                MaidnoidLeisureDestination.Television =>
                    new[] { "Television" },
                MaidnoidLeisureDestination.Telescope =>
                    new[] { "Telescope" },
                MaidnoidLeisureDestination.Workshop =>
                    new[]
                    {
                        "Machining",
                        "Fabrication",
                        "CraftingSpot",
                        "Smithy"
                    },
                MaidnoidLeisureDestination.Medical =>
                    new[] { "HospitalBed", "Bed" },
                MaidnoidLeisureDestination.Tactical =>
                    new[]
                    {
                        "CommsConsole",
                        "ResearchBench",
                        "ShootingTarget"
                    },
                _ => Array.Empty<string>()
            };
        }

        public static bool CompleteActivity(
            Pawn colonist,
            Pawn selected,
            MaidnoidLeisureActivity activity)
        {
            MaidnoidLeisureDefinition definition =
                MaidnoidLeisureRegistry.Get(activity);
            if (definition == null
                || colonist == null
                || selected == null
                || !MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    selected)
                || !MaidnoidAffinityProfiles.TryGet(
                    selected,
                    out MaidnoidAffinityProfile selectedProfile))
            {
                return false;
            }

            var participants = new List<Pawn>();
            if (colonist.CurJob?.targetQueueB != null)
            {
                foreach (LocalTargetInfo target
                    in colonist.CurJob.targetQueueB)
                {
                    Pawn pawn = target.Pawn;
                    if (pawn == null
                        || participants.Contains(pawn)
                        || !IsActiveParticipant(
                            pawn,
                            colonist,
                            activity,
                            36f))
                    {
                        continue;
                    }

                    participants.Add(pawn);
                }
            }

            // The named maidnoid owns the appointment. If she never reached
            // it or left midway, there was no shared activity to reward.
            // Extra invitees may leave without cancelling the core pair.
            if (!participants.Contains(selected))
            {
                return false;
            }

            var identityKeys = new HashSet<string>();
            int totalGain = 0;
            foreach (Pawn participant in participants)
            {
                if (!MaidnoidAffinityProfiles.TryGet(
                        participant,
                        out MaidnoidAffinityProfile profile)
                    || !identityKeys.Add(profile.IdentityKey))
                {
                    continue;
                }

                totalGain +=
                    MaidnoidAffinityUtility.Progress?.CompleteLeisure(
                        profile,
                        colonist) ?? 0;
            }

            bool catfight = HasRivalry(participants);
            int thoughtStage = participants.Count > 1
                ? catfight ? 5 : 4
                : activity == MaidnoidLeisureActivity.Meal
                    ? 0
                    : activity == MaidnoidLeisureActivity.Walk
                        ? 1
                        : activity == MaidnoidLeisureActivity.Nap
                            ? 2
                            : 3;
            ThoughtDef thoughtDef =
                MaidnoidAdventuresDefOf
                    .MaidnoidAdventures_NamedMaidnoidLeisure;
            if (thoughtDef != null
                && colonist.needs?.mood?.thoughts?.memories != null)
            {
                Thought_Memory thought =
                    ThoughtMaker.MakeThought(
                        thoughtDef,
                        thoughtStage) as Thought_Memory;
                if (thought != null)
                {
                    colonist.needs.mood.thoughts.memories
                        .TryGainMemory(thought);
                }
            }

            string extraNames = participants
                .Skip(1)
                .Select(DisplayNameFor)
                .ToCommaList(true);
            string story;
            if (participants.Count > 1)
            {
                story = GroupStoryKey(
                        participants,
                        catfight)
                    .Translate(
                        colonist.LabelShortCap,
                        selectedProfile.DisplayName,
                        extraNames,
                        definition.Label);
            }
            else
            {
                story = definition
                    .StoryKey(selectedProfile.DialogueKey)
                    .Translate(
                        colonist.LabelShortCap,
                        selectedProfile.DisplayName);
            }

            MaidnoidDialogueMemoryUtility.Record(
                "leisure."
                    + selectedProfile.IdentityKey
                    + "."
                    + colonist.thingIDNumber,
                selected.def.defName,
                (int)activity,
                catfight
                    ? MaidnoidDialogueTone.Playful
                    : MaidnoidDialogueTone.Warm);

            if (activity == MaidnoidLeisureActivity.Walk)
            {
                foreach (Pawn participant in participants)
                {
                    Job participantJob = participant?.CurJob;
                    if (participantJob?.def
                            == MaidnoidAdventuresDefOf
                                .MaidnoidAdventures_JoinMaidnoidLeisure
                        && (MaidnoidLeisureActivity)participantJob.count
                            == MaidnoidLeisureActivity.Walk
                        && participantJob.GetTarget(TargetIndex.B).Pawn
                            == colonist)
                    {
                        participant.jobs.EndCurrentJob(
                            JobCondition.Succeeded);
                    }
                }
            }

            Find.WindowStack?.Add(
                new Dialog_MaidnoidLeisureResult(
                    participants,
                    definition.Label,
                    story,
                    totalGain));
            return true;
        }

        internal static void CleanupParticipantJobs(
            Pawn colonist,
            Job activityJob)
        {
            if (colonist == null || activityJob?.targetQueueB == null)
            {
                return;
            }

            foreach (LocalTargetInfo target
                in activityJob.targetQueueB.ToList())
            {
                Pawn participant = target.Pawn;
                Job participantJob = participant?.CurJob;
                if (participantJob?.def
                        != MaidnoidAdventuresDefOf
                            .MaidnoidAdventures_JoinMaidnoidLeisure
                    || participantJob.GetTarget(TargetIndex.B).Pawn
                        != colonist)
                {
                    continue;
                }

                participant.jobs.EndCurrentJob(
                    JobCondition.Succeeded);
            }
        }

        private static bool HasRivalry(List<Pawn> participants)
        {
            var keys = new HashSet<string>();
            foreach (Pawn pawn in participants)
            {
                if (MaidnoidAffinityProfiles.TryGet(
                    pawn,
                    out MaidnoidAffinityProfile profile))
                {
                    keys.Add(profile.IdentityKey);
                }
            }

            return keys.Contains("SortieLion")
                    && keys.Contains("MagnaFortress")
                || keys.Contains("Vivian")
                    && keys.Contains("SortieLion")
                || keys.Contains("Vivian")
                    && keys.Contains("Stormmarina");
        }

        private static string GroupStoryKey(
            List<Pawn> participants,
            bool catfight)
        {
            var keys = new HashSet<string>();
            foreach (Pawn pawn in participants)
            {
                if (MaidnoidAffinityProfiles.TryGet(
                    pawn,
                    out MaidnoidAffinityProfile profile))
                {
                    keys.Add(profile.IdentityKey);
                }
            }

            if (keys.Contains("Stormmarina")
                && keys.Contains("Phantomsail"))
            {
                return "MaidnoidAdventures_Leisure_Group_MarinaPhantom";
            }

            if (keys.Contains("SortieLion")
                && keys.Contains("MagnaFortress"))
            {
                return "MaidnoidAdventures_Leisure_Group_SortieMagna";
            }

            if (keys.Contains("Vivian")
                && keys.Contains("SortieLion"))
            {
                return "MaidnoidAdventures_Leisure_Group_VivianSortie";
            }

            if (keys.Contains("Vivian")
                && participants.Count >= 3)
            {
                return "MaidnoidAdventures_Leisure_Group_VivianDivision";
            }

            return catfight
                ? "MaidnoidAdventures_Leisure_Group_GenericCatfight"
                : "MaidnoidAdventures_Leisure_Group_GenericShared";
        }

        internal static int DurationTicks => ActivityTicks;
        internal static int CompanionDurationTicks =>
            ActivityTicks + CompanionExtraTicks;
        internal static int RendezvousTicks => RendezvousTimeoutTicks;

        internal static bool IsActiveParticipant(
            Pawn participant,
            Pawn colonist,
            MaidnoidLeisureActivity activity,
            float maximumDistanceSquared)
        {
            Job participantJob = participant?.CurJob;
            return participant?.Spawned == true
                && colonist?.Spawned == true
                && participant.Map == colonist.Map
                && MaidnoidAffinityUtility.IsControllerOf(
                    colonist,
                    participant)
                && participantJob?.def
                    == MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_JoinMaidnoidLeisure
                && (MaidnoidLeisureActivity)participantJob.count
                    == activity
                && participantJob.GetTarget(TargetIndex.B).Pawn
                    == colonist
                && participant.Position.DistanceToSquared(
                    colonist.Position) <= maximumDistanceSquared
                && GenSight.LineOfSight(
                    participant.Position,
                    colonist.Position,
                    colonist.Map);
        }
    }

    internal sealed class Dialog_MaidnoidLeisureResult : Window
    {
        private readonly List<MaidnoidAffinityProfile>
            participantProfiles;
        private readonly string activityLabel;
        private readonly string story;
        private readonly int affinityGain;
        private readonly Dictionary<string, Texture2D> portraits =
            new Dictionary<string, Texture2D>();
        private Vector2 scrollPosition;
        private Vector2 participantScrollPosition;

        public override Vector2 InitialSize => new Vector2(820f, 590f);

        public Dialog_MaidnoidLeisureResult(
            IEnumerable<Pawn> participants,
            string activityLabel,
            string story,
            int affinityGain)
        {
            participantProfiles = new List<MaidnoidAffinityProfile>();
            if (participants != null)
            {
                foreach (Pawn participant in participants)
                {
                    if (MaidnoidAffinityProfiles.TryGet(
                            participant,
                            out MaidnoidAffinityProfile profile))
                    {
                        participantProfiles.Add(profile);
                    }
                }
            }

            this.activityLabel = activityLabel;
            this.story = story;
            this.affinityGain = affinityGain;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnAccept = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 38f),
                "MaidnoidAdventures_Leisure_ResultTitle"
                    .Translate(activityLabel));

            Rect portraitRect = new Rect(
                inRect.x,
                inRect.y + 50f,
                300f,
                inRect.height - 50f);
            Widgets.DrawMenuSection(portraitRect);
            DrawParticipantPortraits(portraitRect.ContractedBy(12f));

            Rect contentRect = new Rect(
                portraitRect.xMax + 18f,
                portraitRect.y,
                inRect.xMax - portraitRect.xMax - 18f,
                portraitRect.height);
            Widgets.DrawMenuSection(contentRect);
            Rect inner = contentRect.ContractedBy(18f);
            Text.Font = GameFont.Small;
            string gainText = affinityGain > 0
                ? "MaidnoidAdventures_Leisure_Gained"
                    .Translate(affinityGain)
                : "MaidnoidAdventures_Leisure_NoGain".Translate();
            string body = story + "\n\n" + gainText;
            float footerHeight = 46f;
            Rect bodyRect = new Rect(
                inner.x,
                inner.y,
                inner.width,
                inner.height - footerHeight - 12f);
            float viewWidth = Math.Max(1f, bodyRect.width - 18f);
            float viewHeight = Math.Max(
                bodyRect.height,
                Text.CalcHeight(body, viewWidth) + 8f);
            Widgets.BeginScrollView(
                bodyRect,
                ref scrollPosition,
                new Rect(0f, 0f, viewWidth, viewHeight));
            Widgets.Label(
                new Rect(0f, 0f, viewWidth, viewHeight),
                body);
            Widgets.EndScrollView();

            Rect closeRect = new Rect(
                inner.xMax - 210f,
                inner.yMax - footerHeight,
                210f,
                footerHeight);
            if (Widgets.ButtonText(
                closeRect,
                "MaidnoidAdventures_Leisure_Close".Translate()))
            {
                Close(false);
            }
        }

        private void DrawParticipantPortraits(Rect rect)
        {
            if (participantProfiles.Count == 0)
            {
                return;
            }

            if (participantProfiles.Count == 1)
            {
                DrawPortrait(
                    rect,
                    participantProfiles[0],
                    drawLabel: false);
                return;
            }

            const float gap = 8f;
            int columns = participantProfiles.Count <= 3 ? 1 : 2;
            int rows = (participantProfiles.Count + columns - 1)
                / columns;
            float cardWidth =
                (rect.width - gap * (columns - 1) - 18f)
                / columns;
            float cardHeight = columns == 1
                ? Math.Min(
                    170f,
                    (rect.height - gap * (rows - 1)) / rows)
                : 150f;
            float viewHeight = Math.Max(
                rect.height,
                rows * cardHeight + gap * (rows - 1));
            Rect viewRect = new Rect(
                0f,
                0f,
                Math.Max(1f, rect.width - 18f),
                viewHeight);
            Widgets.BeginScrollView(
                rect,
                ref participantScrollPosition,
                viewRect);
            for (int index = 0;
                index < participantProfiles.Count;
                index++)
            {
                int row = index / columns;
                int column = index % columns;
                Rect cardRect = new Rect(
                    column * (cardWidth + gap),
                    row * (cardHeight + gap),
                    cardWidth,
                    cardHeight);
                Widgets.DrawMenuSection(cardRect);
                DrawPortrait(
                    cardRect.ContractedBy(7f),
                    participantProfiles[index],
                    drawLabel: true);
            }
            Widgets.EndScrollView();
        }

        private void DrawPortrait(
            Rect rect,
            MaidnoidAffinityProfile profile,
            bool drawLabel)
        {
            if (!portraits.TryGetValue(
                    profile.PortraitPath,
                    out Texture2D portrait))
            {
                portrait = ContentFinder<Texture2D>.Get(
                    profile.PortraitPath,
                    false);
                portraits[profile.PortraitPath] = portrait;
            }

            float labelHeight = drawLabel ? 26f : 0f;
            Rect imageRect = new Rect(
                rect.x,
                rect.y,
                rect.width,
                Math.Max(1f, rect.height - labelHeight));
            if (portrait != null)
            {
                GUI.DrawTexture(
                    imageRect,
                    portrait,
                    ScaleMode.ScaleToFit,
                    true);
            }

            if (!drawLabel)
            {
                return;
            }

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(
                    rect.x,
                    rect.yMax - labelHeight,
                    rect.width,
                    labelHeight),
                profile.DisplayName);
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
        }
    }

    public sealed class JobDriver_SpendTimeWithMaidnoid : JobDriver
    {
        private bool activityCompletedSuccessfully;

        private Pawn NamedMaidnoid =>
            job.GetTarget(TargetIndex.B).Pawn;
        private Thing MealSource =>
            job.GetTarget(TargetIndex.A).Thing;
        private Building_Bed NapBed =>
            job.GetTarget(TargetIndex.C).Thing as Building_Bed;

        public override void Notify_Starting()
        {
            base.Notify_Starting();
            if ((MaidnoidLeisureActivity)job.count
                    != MaidnoidLeisureActivity.Walk
                || job.targetQueueB == null)
            {
                return;
            }

            locomotionUrgencySameAs = job.targetQueueB
                .Select(target => target.Pawn)
                .Where(participant => participant?.Spawned == true)
                .OrderByDescending(
                    participant => participant.TicksPerMoveCardinal)
                .FirstOrDefault();
        }

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            if ((MaidnoidLeisureActivity)job.count
                    == MaidnoidLeisureActivity.Meal
                && MealSource != null)
            {
                if (pawn.Faction != null
                    && MealSource
                        is not Building_NutrientPasteDispenser
                    && !(pawn.inventory?.Contains(MealSource) ?? false)
                    && !pawn.Reserve(
                        MealSource,
                        job,
                        10,
                        1,
                        null,
                        errorOnFailed))
                {
                    return false;
                }

                return pawn.ReserveSittableOrSpot(
                    job.GetTarget(TargetIndex.C).Cell,
                    job,
                    errorOnFailed);
            }

            if ((MaidnoidLeisureActivity)job.count
                    == MaidnoidLeisureActivity.Nap
                && NapBed != null)
            {
                return pawn.Reserve(
                    NapBed,
                    job,
                    MaidnoidLeisureBedUtility.CapacityFor(NapBed),
                    0,
                    null,
                    errorOnFailed);
            }

            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref activityCompletedSuccessfully,
                "activityCompletedSuccessfully",
                false);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            AddFinishAction(
                condition =>
                {
                    MaidnoidLeisureCoordinator.CleanupParticipantJobs(
                        pawn,
                        job);
                    if ((condition != JobCondition.Succeeded
                            || !activityCompletedSuccessfully)
                        && pawn?.Faction == Faction.OfPlayer)
                    {
                        Messages.Message(
                            "MaidnoidAdventures_Leisure_InterruptedRetry"
                                .Translate(),
                            MessageTypeDefOf.NeutralEvent,
                            historical: false);
                    }
                });

            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(
                () => NamedMaidnoid == null
                    || !MaidnoidAffinityUtility.IsControllerOf(
                        pawn,
                        NamedMaidnoid)
                    || NamedMaidnoid.Downed
                    || NamedMaidnoid.InMentalState);

            MaidnoidLeisureActivity activity =
                (MaidnoidLeisureActivity)job.count;
            if (activity == MaidnoidLeisureActivity.Meal)
            {
                if (MealSource is Building_NutrientPasteDispenser)
                {
                    yield return Toils_Goto.GotoThing(
                            TargetIndex.A,
                            PathEndMode.InteractionCell)
                        .FailOnDespawnedNullOrForbidden(
                            TargetIndex.A);
                    yield return Toils_Ingest.TakeMealFromDispenser(
                        TargetIndex.A,
                        pawn);
                }
                else
                {
                    this.FailOn(
                        () => MealSource != null
                            && !MealSource.Destroyed
                            && !MealSource.IngestibleNow);
                    if (pawn.inventory?.Contains(MealSource) ?? false)
                    {
                        yield return
                            Toils_Misc.TakeItemFromInventoryToCarrier(
                                pawn,
                                TargetIndex.A);
                    }
                    else
                    {
                        yield return Toils_Goto.GotoThing(
                                TargetIndex.A,
                                PathEndMode.ClosestTouch)
                            .FailOnDespawnedNullOrForbidden(
                                TargetIndex.A);
                        yield return Toils_Ingest.PickupIngestible(
                            TargetIndex.A,
                            pawn);
                    }
                }

                yield return Toils_Goto.GotoCell(
                    TargetIndex.C,
                    PathEndMode.OnCell);
                yield return Toils_Ingest.FindAdjacentEatSurface(
                    TargetIndex.C,
                    TargetIndex.A);
                yield return MakeWaitForParticipants(36f);
                float chewDurationMultiplier =
                    MealSource?.def?.ingestible
                            ?.useEatingSpeedStat == false
                        ? 1f
                        : 1f / pawn.GetStatValue(
                            StatDefOf.EatingSpeed);
                yield return Toils_Ingest.ChewIngestible(
                    pawn,
                    chewDurationMultiplier,
                    TargetIndex.A,
                    TargetIndex.C);
                yield return Toils_Ingest.FinalizeIngest(
                    pawn,
                    TargetIndex.A);
                yield return MakeWaypointPause(180);
            }
            else if (activity == MaidnoidLeisureActivity.Nap)
            {
                this.FailOnDespawnedOrNull(TargetIndex.C);
                yield return Toils_Goto.GotoCell(
                    TargetIndex.A,
                    PathEndMode.OnCell);
                yield return MakeWaitForParticipants(36f);
                yield return MaidnoidLeisureBedUtility
                    .MakeBedNapToil(
                        TargetIndex.C,
                        MaidnoidLeisureCoordinator.DurationTicks);
            }
            else if (activity == MaidnoidLeisureActivity.Walk)
            {
                yield return MakeWaitForWalkParticipants();
                yield return Toils_Goto.GotoCell(
                    TargetIndex.A,
                    PathEndMode.OnCell);
                yield return MakeWaitForWalkParticipants();
                yield return MakeWaypointPause(90);

                if (job.targetQueueA != null
                    && job.targetQueueA.Count > 0)
                {
                    Toil extract =
                        Toils_JobTransforms.ExtractNextTargetFromQueue(
                            TargetIndex.A);
                    yield return extract;
                    yield return Toils_Goto.GotoCell(
                        TargetIndex.A,
                        PathEndMode.OnCell);
                    yield return MakeWaitForWalkParticipants();
                    yield return MakeWaypointPause(90);
                    yield return Toils_Jump.JumpIfHaveTargetInQueue(
                        TargetIndex.A,
                        extract);
                }

                yield return MakeWaypointPause(180);
            }
            else
            {
                yield return Toils_Goto.GotoCell(
                    TargetIndex.A,
                    PathEndMode.OnCell);
                yield return MakeWaitForParticipants(36f);
                Toil spendTime = Toils_General.Wait(
                    MaidnoidLeisureCoordinator.DurationTicks,
                    TargetIndex.B);
                spendTime.handlingFacing = true;
                spendTime.tickAction = delegate
                {
                    if (!MaidnoidLeisureCoordinator
                            .IsActiveParticipant(
                                NamedMaidnoid,
                                pawn,
                                activity,
                                36f))
                    {
                        EndJobWith(JobCondition.Incompletable);
                    }
                    else
                    {
                        pawn.rotationTracker.FaceTarget(
                            NamedMaidnoid);
                    }
                };
                yield return spendTime;
            }

            Toil finish = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant,
                initAction = delegate
                {
                    activityCompletedSuccessfully =
                        MaidnoidLeisureCoordinator.CompleteActivity(
                            pawn,
                            NamedMaidnoid,
                            (MaidnoidLeisureActivity)job.count);
                }
            };
            yield return finish;
        }

        private Toil MakeWaypointPause(int ticks)
        {
            Toil pause = Toils_General.Wait(
                ticks,
                TargetIndex.B);
            pause.handlingFacing = true;
            pause.tickAction = delegate
            {
                if (NamedMaidnoid != null)
                {
                    pawn.rotationTracker.FaceTarget(NamedMaidnoid);
                }
            };
            return pause;
        }

        private Toil MakeWaitForParticipants(
            float maximumDistanceSquared)
        {
            int waitedTicks = 0;
            Toil wait = ToilMaker.MakeToil(
                "WaitForMaidnoidLeisureParticipants");
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.handlingFacing = true;
            wait.initAction = delegate
            {
                pawn.pather.StopDead();
            };
            wait.tickIntervalAction = delegate(int delta)
            {
                waitedTicks += delta;
                if (!pawn.IsHashIntervalTick(15, delta))
                {
                    return;
                }

                MaidnoidLeisureActivity activity =
                    (MaidnoidLeisureActivity)job.count;
                bool namedIsJoining = IsJoiningActivity(
                    NamedMaidnoid,
                    activity);
                if (!namedIsJoining)
                {
                    // Companion jobs are issued immediately after the
                    // controller job. A small setup grace keeps the first
                    // tick from cancelling an otherwise valid appointment.
                    if (waitedTicks >= 120)
                    {
                        EndJobWith(JobCondition.Incompletable);
                    }

                    return;
                }

                if (AllJoiningParticipantsAreNearby(
                        activity,
                        maximumDistanceSquared))
                {
                    ReadyForNextToil();
                    return;
                }

                if (waitedTicks
                    >= MaidnoidLeisureCoordinator.RendezvousTicks)
                {
                    if (!MaidnoidLeisureCoordinator
                            .IsActiveParticipant(
                                NamedMaidnoid,
                                pawn,
                                activity,
                                maximumDistanceSquared))
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }

                    DropLateExtraParticipants(
                        activity,
                        maximumDistanceSquared);
                    ReadyForNextToil();
                    return;
                }

                pawn.rotationTracker.FaceTarget(NamedMaidnoid);
            };
            return wait;
        }

        private bool AllJoiningParticipantsAreNearby(
            MaidnoidLeisureActivity activity,
            float maximumDistanceSquared)
        {
            if (job.targetQueueB == null)
            {
                return false;
            }

            foreach (LocalTargetInfo target in job.targetQueueB)
            {
                Pawn participant = target.Pawn;
                if (!IsJoiningActivity(participant, activity))
                {
                    if (participant == NamedMaidnoid)
                    {
                        return false;
                    }

                    continue;
                }

                if (!MaidnoidLeisureCoordinator
                        .IsActiveParticipant(
                            participant,
                            pawn,
                            activity,
                            maximumDistanceSquared))
                {
                    return false;
                }
            }

            return true;
        }

        private void DropLateExtraParticipants(
            MaidnoidLeisureActivity activity,
            float maximumDistanceSquared)
        {
            if (job.targetQueueB == null)
            {
                return;
            }

            for (int index = job.targetQueueB.Count - 1;
                index >= 0;
                index--)
            {
                Pawn participant = job.targetQueueB[index].Pawn;
                if (participant == null
                    || participant == NamedMaidnoid
                    || MaidnoidLeisureCoordinator
                        .IsActiveParticipant(
                            participant,
                            pawn,
                            activity,
                            maximumDistanceSquared))
                {
                    continue;
                }

                job.targetQueueB.RemoveAt(index);
                if (IsJoiningActivity(participant, activity))
                {
                    participant.jobs.EndCurrentJob(
                        JobCondition.Succeeded);
                }
            }
        }

        private Toil MakeWaitForWalkParticipants()
        {
            Toil wait = ToilMaker.MakeToil(
                "WaitForMaidnoidWalkParticipants");
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.handlingFacing = true;
            wait.initAction = delegate
            {
                pawn.pather.StopDead();
            };
            wait.tickIntervalAction = delegate(int delta)
            {
                if (!pawn.IsHashIntervalTick(15, delta))
                {
                    return;
                }

                if (!IsJoiningWalk(NamedMaidnoid))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (WalkParticipantsAreNearby())
                {
                    ReadyForNextToil();
                    return;
                }

                pawn.rotationTracker.FaceTarget(NamedMaidnoid);
            };
            return wait;
        }

        private bool WalkParticipantsAreNearby()
        {
            if (job.targetQueueB == null)
            {
                return false;
            }

            foreach (LocalTargetInfo target in job.targetQueueB)
            {
                Pawn participant = target.Pawn;
                if (!IsJoiningWalk(participant))
                {
                    continue;
                }

                if (participant.Position.DistanceToSquared(
                            pawn.Position) > 4f
                    || !GenSight.LineOfSight(
                        participant.Position,
                        pawn.Position,
                        pawn.Map))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsJoiningWalk(Pawn participant)
        {
            return IsJoiningActivity(
                participant,
                MaidnoidLeisureActivity.Walk);
        }

        private bool IsJoiningActivity(
            Pawn participant,
            MaidnoidLeisureActivity activity)
        {
            Job participantJob = participant?.CurJob;
            return participant?.Spawned == true
                && participant.Map == pawn.Map
                && participantJob?.def
                    == MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_JoinMaidnoidLeisure
                && (MaidnoidLeisureActivity)participantJob.count
                    == activity
                && participantJob.GetTarget(TargetIndex.B).Pawn
                    == pawn;
        }
    }

    public sealed class JobDriver_JoinMaidnoidLeisure : JobDriver
    {
        private Pawn Colonist =>
            job.GetTarget(TargetIndex.B).Pawn;
        private Building_Bed NapBed =>
            job.GetTarget(TargetIndex.C).Thing as Building_Bed;

        public override bool TryMakePreToilReservations(
            bool errorOnFailed)
        {
            if ((MaidnoidLeisureActivity)job.count
                    == MaidnoidLeisureActivity.Nap
                && NapBed != null)
            {
                return pawn.Reserve(
                    NapBed,
                    job,
                    MaidnoidLeisureBedUtility.CapacityFor(NapBed),
                    0,
                    null,
                    errorOnFailed);
            }

            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(
                () => Colonist == null
                    || !MaidnoidAffinityUtility.IsControllerOf(
                        Colonist,
                        pawn));

            MaidnoidLeisureActivity activity =
                (MaidnoidLeisureActivity)job.count;
            if (activity == MaidnoidLeisureActivity.Nap)
            {
                this.FailOnDespawnedOrNull(TargetIndex.C);
                yield return Toils_Goto.GotoCell(
                    TargetIndex.A,
                    PathEndMode.OnCell);
                yield return MaidnoidLeisureBedUtility
                    .MakeBedNapToil(
                        TargetIndex.C,
                        MaidnoidLeisureCoordinator
                            .CompanionDurationTicks);
            }
            else if (activity == MaidnoidLeisureActivity.Walk)
            {
                yield return MakePersistentWalkFollower();
            }
            else
            {
                yield return Toils_Goto.GotoCell(
                    TargetIndex.A,
                    PathEndMode.OnCell);

                Toil join = ToilMaker.MakeToil(
                    "WaitForMaidnoidLeisure");
                join.defaultCompleteMode = ToilCompleteMode.Never;
                join.handlingFacing = true;
                join.tickIntervalAction = delegate(int delta)
                {
                    if (!ColonistIsDoingActivity(activity))
                    {
                        EndJobWith(JobCondition.Succeeded);
                        return;
                    }

                    if (Colonist != null
                        && pawn.IsHashIntervalTick(30, delta))
                    {
                        pawn.rotationTracker.FaceTarget(Colonist);
                    }
                };
                yield return join;
            }
        }

        private Toil MakePersistentWalkFollower()
        {
            Toil follow = ToilMaker.MakeToil(
                "FollowMaidnoidLeisureWalk");
            follow.defaultCompleteMode = ToilCompleteMode.Never;
            // 이동 중에는 Pawn_PathFollower가 회전을 맡아야 한다. true면
            // 연구대에서 유지하던 방향으로 뒤로 걷는 것처럼 보일 수 있다.
            follow.handlingFacing = false;
            follow.tickIntervalAction = delegate(int delta)
            {
                if (!ColonistIsDoingActivity(
                        MaidnoidLeisureActivity.Walk))
                {
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }

                if (!pawn.IsHashIntervalTick(30, delta))
                {
                    return;
                }

                if (pawn.Position.DistanceToSquared(Colonist.Position)
                        <= 4f
                    && GenSight.LineOfSight(
                        pawn.Position,
                        Colonist.Position,
                        pawn.Map))
                {
                    if (pawn.pather.Moving)
                    {
                        pawn.pather.StopDead();
                    }

                    pawn.rotationTracker.FaceTarget(Colonist);
                    return;
                }

                if (!pawn.CanReach(
                        Colonist,
                        PathEndMode.Touch,
                        Danger.Some))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (!pawn.pather.Moving
                    || pawn.pather.Destination != Colonist)
                {
                    pawn.pather.StartPath(
                        Colonist,
                        PathEndMode.Touch);
                }
            };
            return follow;
        }

        private bool ColonistIsDoingActivity(
            MaidnoidLeisureActivity activity)
        {
            Job colonistJob = Colonist?.CurJob;
            return colonistJob?.def
                    == MaidnoidAdventuresDefOf
                        .MaidnoidAdventures_SpendTimeWithMaidnoid
                && (MaidnoidLeisureActivity)colonistJob.count
                    == activity
                && colonistJob.targetQueueB != null
                && colonistJob.targetQueueB.Any(
                    target => target.Pawn == pawn);
        }
    }
}
