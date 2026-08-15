using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    // 릿지는 영양을 얻으려고 마시는 것이 아니라 미각 센서로 맛을 즐기고
    // 다음 제작을 위한 감각 교정을 한다. 완성품 릿지에몽은 ingestible이
    // 아닌 전용 ThingDef라 이 잡만 소비할 수 있다. 인간용 고주스의 전투
    // 버프·의존성·과다복용 경로는 호출하지 않는다.
    [StaticConstructorOnStartup]
    internal static class RidgeChocolateDrinkUtility
    {
        internal const string GraceDefName = "Mech_Grace";
        internal const string GoJuiceDefName = "GoJuice";
        internal const string ChocolateDefName = "Chocolate";
        internal const string RidgeEmongDefName =
            "MaidnoidAdventures_RidgeEmong";
        internal const string ChocolateTexturePath =
            "UI/RidgeChocolateDrink";

        private const int DrinkTicks = 240;
        internal const int ChocolateCount = 2;
        private const int AvailabilityCacheTicks = 60;
        private static Texture2D chocolateIcon;

        // GetGizmos는 선택 중 매 프레임 호출된다. 그때마다 지도 전체 음료와
        // 재료, 의자를 훑지 않도록 릿지별 결과를 짧게 캐시한다. 실제 명령을 누른
        // 순간에는 다시 탐색하므로 1초 이내의 낡은 UI 결과가 작업을 잘못
        // 시작시키지는 않는다.
        private static readonly Dictionary<int, AvailabilityCache>
            AvailabilityByPawn = new Dictionary<int, AvailabilityCache>();

        internal static bool IsEligibleGrace(Pawn pawn)
        {
            if (pawn?.def?.defName != GraceDefName
                || pawn.Faction != Faction.OfPlayer
                || pawn.Dead)
            {
                return false;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario != true || progress.IsOriginal(pawn);
        }

        internal static bool HasCharge(Pawn pawn)
        {
            HediffDef charge = RidgeChocolateDrinkDefOf
                .MaidnoidAdventures_RidgeChocolateFocus;
            return charge != null
                && pawn?.health?.hediffSet?.HasHediff(charge) == true;
        }

        internal static Thing FindPreparedDrink(Pawn pawn)
        {
            ThingDef ridgeEmong = RidgeChocolateDrinkDefOf
                .MaidnoidAdventures_RidgeEmong;
            return FindIngredient(pawn, ridgeEmong, 1);
        }

        internal static Thing FindGoJuice(Pawn pawn)
        {
            ThingDef goJuice = DefDatabase<ThingDef>.GetNamedSilentFail(
                GoJuiceDefName);
            return FindIngredient(pawn, goJuice, 1);
        }

        internal static Thing FindChocolate(Pawn pawn)
        {
            ThingDef chocolate = DefDatabase<ThingDef>.GetNamedSilentFail(
                ChocolateDefName);
            return FindIngredient(pawn, chocolate, ChocolateCount);
        }

        private static Thing FindIngredient(
            Pawn pawn,
            ThingDef ingredient,
            int count)
        {
            if (pawn?.Map == null || ingredient == null)
            {
                return null;
            }

            Thing best = null;
            float bestDistance = float.MaxValue;
            List<Thing> candidates =
                pawn.Map.listerThings.ThingsOfDef(ingredient);
            for (int index = 0; index < candidates.Count; index++)
            {
                Thing candidate = candidates[index];
                if (candidate?.Spawned != true
                    || candidate.stackCount < count
                    || candidate.IsForbidden(pawn)
                    || !pawn.CanReserveAndReach(
                        candidate,
                        PathEndMode.ClosestTouch,
                        Danger.Some,
                        1,
                        count))
                {
                    continue;
                }

                float distance = pawn.Position.DistanceToSquared(
                    candidate.Position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        internal static Building FindDiningSeat(Pawn pawn)
        {
            if (pawn?.Map == null)
            {
                return null;
            }

            Building best = null;
            float bestDistance = float.MaxValue;
            List<Building> buildings =
                pawn.Map.listerBuildings.allBuildingsColonist;
            for (int index = 0; index < buildings.Count; index++)
            {
                Building candidate = buildings[index];
                if (candidate?.Spawned != true
                    || candidate.def?.building?.isSittable != true
                    || candidate.IsForbidden(pawn)
                    || candidate.IsBurning()
                    || !Toils_Ingest.TryFindFreeSittingSpotOnThing(
                        candidate,
                        pawn,
                        out IntVec3 sittingCell)
                    || !HasAdjacentEatSurface(sittingCell, pawn.Map)
                    || !pawn.CanReserveAndReach(
                        candidate,
                        PathEndMode.OnCell,
                        Danger.Some))
                {
                    continue;
                }

                float distance = pawn.Position.DistanceToSquared(sittingCell);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        internal static void GetCachedAvailability(
            Pawn pawn,
            out Thing preparedDrink,
            out Thing goJuice,
            out Thing chocolate,
            out Building seat)
        {
            preparedDrink = null;
            goJuice = null;
            chocolate = null;
            seat = null;
            if (pawn?.Map == null)
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            int pawnId = pawn.thingIDNumber;
            if (AvailabilityByPawn.TryGetValue(
                    pawnId,
                    out AvailabilityCache cached)
                && cached.Map == pawn.Map
                && now - cached.Tick < AvailabilityCacheTicks)
            {
                preparedDrink = cached.PreparedDrink;
                goJuice = cached.GoJuice;
                chocolate = cached.Chocolate;
                seat = cached.Seat;
                return;
            }

            preparedDrink = FindPreparedDrink(pawn);
            if (preparedDrink == null)
            {
                goJuice = FindGoJuice(pawn);
                chocolate = FindChocolate(pawn);
            }
            seat = FindDiningSeat(pawn);
            AvailabilityByPawn[pawnId] = new AvailabilityCache
            {
                Tick = now,
                Map = pawn.Map,
                PreparedDrink = preparedDrink,
                GoJuice = goJuice,
                Chocolate = chocolate,
                Seat = seat
            };
        }

        internal static bool ApplyCharge(Pawn pawn, Thing carriedDrink)
        {
            HediffDef charge = RidgeChocolateDrinkDefOf
                .MaidnoidAdventures_RidgeChocolateFocus;
            if (!IsEligibleGrace(pawn)
                || HasCharge(pawn)
                || charge == null
                || carriedDrink?.def?.defName != RidgeEmongDefName)
            {
                return false;
            }

            Hediff added = pawn.health.AddHediff(charge);
            if (added == null)
            {
                return false;
            }

            if (carriedDrink.stackCount > 1)
            {
                carriedDrink.SplitOff(1).Destroy();
            }
            else
            {
                if (pawn?.carryTracker?.CarriedThing == carriedDrink)
                {
                    pawn.carryTracker.innerContainer.Remove(carriedDrink);
                }
                carriedDrink.Destroy();
            }

            Messages.Message(
                "MaidnoidAdventures_RidgeDrink_Charged".Translate(
                    pawn.LabelShortCap),
                pawn,
                MessageTypeDefOf.PositiveEvent,
                false);
            return true;
        }

        internal static int DrinkDuration => DrinkTicks;

        internal static Texture2D ChocolateIcon => chocolateIcon ??=
            ContentFinder<Texture2D>.Get(
                ChocolateTexturePath,
                false) ?? BaseContent.BadTex;

        internal static void FaceDiningSurface(Pawn pawn)
        {
            if (pawn?.Map == null)
            {
                return;
            }

            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                IntVec3 cell = pawn.Position + direction;
                Building edifice = cell.GetEdifice(pawn.Map);
                if (edifice?.def?.surfaceType == SurfaceType.Eat)
                {
                    pawn.rotationTracker?.FaceCell(cell);
                    return;
                }
            }
        }

        private static bool HasAdjacentEatSurface(IntVec3 cell, Map map)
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

        private sealed class AvailabilityCache
        {
            public int Tick;
            public Map Map;
            public Thing PreparedDrink;
            public Thing GoJuice;
            public Thing Chocolate;
            public Building Seat;
        }
    }

    internal static class RidgeChocolateDrinkPatches
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo getGizmos = AccessTools.Method(
                typeof(Pawn),
                nameof(Pawn.GetGizmos));
            MethodInfo quality = AccessTools.Method(
                typeof(QualityUtility),
                nameof(QualityUtility.GenerateQualityCreatedByPawn),
                new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) });

            if (getGizmos == null || quality == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Grace chocolate drink hooks were "
                    + "not found; the feature was skipped.");
                return;
            }

            harmony.Patch(
                getGizmos,
                postfix: new HarmonyMethod(
                    typeof(RidgeChocolateDrinkPatches),
                    nameof(GetGizmosPostfix)));

            var qualityPostfix = new HarmonyMethod(
                typeof(RidgeChocolateDrinkPatches),
                nameof(QualityPostfix))
            {
                priority = Priority.Last
            };
            harmony.Patch(quality, postfix: qualityPostfix);
        }

        public static IEnumerable<Gizmo> GetGizmosPostfix(
            IEnumerable<Gizmo> values,
            Pawn __instance)
        {
            foreach (Gizmo gizmo in values)
            {
                yield return gizmo;
            }

            Gizmo drink = BuildDrinkGizmo(__instance);
            if (drink != null)
            {
                yield return drink;
            }
        }

        public static void QualityPostfix(
            Pawn pawn,
            SkillDef relevantSkill,
            ref QualityCategory __result)
        {
            if (relevantSkill != SkillDefOf.Crafting
                || !RidgeChocolateDrinkUtility.IsEligibleGrace(pawn)
                || !RidgeChocolateDrinkUtility.HasCharge(pawn)
                || __result >= QualityCategory.Legendary)
            {
                return;
            }

            __result = (QualityCategory)Mathf.Min(
                (int)__result + 1,
                (int)QualityCategory.Legendary);

            HediffDef charge = RidgeChocolateDrinkDefOf
                .MaidnoidAdventures_RidgeChocolateFocus;
            Hediff hediff = pawn.health?.hediffSet?.GetFirstHediffOfDef(charge);
            if (hediff != null)
            {
                pawn.health.RemoveHediff(hediff);
            }

            Messages.Message(
                "MaidnoidAdventures_RidgeDrink_QualityApplied".Translate(
                    pawn.LabelShortCap,
                    __result.GetLabel()),
                pawn,
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        private static Gizmo BuildDrinkGizmo(Pawn pawn)
        {
            if (!RidgeChocolateDrinkUtility.IsEligibleGrace(pawn)
                || !pawn.Spawned)
            {
                return null;
            }

            RidgeChocolateDrinkUtility.GetCachedAvailability(
                pawn,
                out Thing preparedDrink,
                out Thing availableGoJuice,
                out Thing availableChocolate,
                out Building availableSeat);
            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_RidgeDrink_GizmoLabel".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_RidgeDrink_GizmoDesc".Translate(),
                icon = RidgeChocolateDrinkUtility.ChocolateIcon,
                action = delegate { StartDrinkJob(pawn); }
            };

            if (pawn.Downed)
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_Downed".Translate());
            }
            else if (pawn.Drafted)
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_Drafted".Translate());
            }
            else if (RidgeChocolateDrinkUtility.HasCharge(pawn))
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_AlreadyCharged".Translate());
            }
            else if (preparedDrink == null && availableGoJuice == null)
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_NoDrink".Translate());
            }
            else if (preparedDrink == null && availableChocolate == null)
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_NoChocolate".Translate(
                        RidgeChocolateDrinkUtility.ChocolateCount));
            }
            else if (availableSeat == null)
            {
                command.Disable(
                    "MaidnoidAdventures_RidgeDrink_NoSeat".Translate());
            }

            return command;
        }

        private static void StartDrinkJob(Pawn pawn)
        {
            Thing preparedDrink =
                RidgeChocolateDrinkUtility.FindPreparedDrink(pawn);
            Thing goJuice = null;
            Thing chocolate = null;
            if (preparedDrink == null)
            {
                goJuice = RidgeChocolateDrinkUtility.FindGoJuice(pawn);
                chocolate = RidgeChocolateDrinkUtility.FindChocolate(pawn);
            }
            Building seat = RidgeChocolateDrinkUtility.FindDiningSeat(pawn);
            if ((preparedDrink == null
                    && (goJuice == null || chocolate == null))
                || seat == null)
            {
                Messages.Message(
                    "MaidnoidAdventures_RidgeDrink_Unavailable".Translate(),
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job job = JobMaker.MakeJob(
                RidgeChocolateDrinkDefOf
                    .MaidnoidAdventures_RidgeDrinkGoJuice,
                preparedDrink ?? goJuice,
                seat);
            if (preparedDrink == null)
            {
                job.SetTarget(TargetIndex.C, chocolate);
            }
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    // JobDef과 드라이버 이름은 진행 중인 저장 호환을 위해 초기 구현명을
    // 유지한다. 실제로 마시는 대상은 고주스가 아니라 릿지에몽이다.
    public sealed class JobDriver_RidgeDrinkGoJuice : JobDriver
    {
        private const TargetIndex DrinkIndex = TargetIndex.A;
        private const TargetIndex SeatIndex = TargetIndex.B;
        private const TargetIndex ChocolateIndex = TargetIndex.C;

        private bool ridgeEmongPrepared;
        private bool drinkCompleted;

        private Thing DrinkSource => job.GetTarget(DrinkIndex).Thing;
        private Building Seat => job.GetTarget(SeatIndex).Thing as Building;
        private Thing Chocolate => job.GetTarget(ChocolateIndex).Thing;

        private bool SourceIsPreparedDrink =>
            DrinkSource?.def?.defName
                == RidgeChocolateDrinkUtility.RidgeEmongDefName;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            bool resourcesReserved;
            if (ridgeEmongPrepared)
            {
                resourcesReserved = true;
            }
            else if (SourceIsPreparedDrink)
            {
                resourcesReserved = pawn.Reserve(
                    DrinkSource,
                    job,
                    1,
                    1,
                    null,
                    errorOnFailed);
            }
            else
            {
                resourcesReserved = pawn.Reserve(
                        DrinkSource,
                        job,
                        1,
                        1,
                        null,
                        errorOnFailed)
                    && pawn.Reserve(
                        Chocolate,
                        job,
                        1,
                        RidgeChocolateDrinkUtility.ChocolateCount,
                        null,
                        errorOnFailed);
            }

            return resourcesReserved
                && pawn.Reserve(Seat, job, 1, -1, null, errorOnFailed);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref ridgeEmongPrepared,
                "ridgeEmongPrepared",
                false);
            Scribe_Values.Look(
                ref drinkCompleted,
                "drinkCompleted",
                false);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            bool needsMixing = !SourceIsPreparedDrink;
            AddFinishAction(delegate
            {
                Thing carried = pawn?.carryTracker?.CarriedThing;
                if (!drinkCompleted
                    && pawn?.Spawned == true
                    && (carried?.def?.defName
                            == RidgeChocolateDrinkUtility.RidgeEmongDefName
                        || carried?.def?.defName
                            == RidgeChocolateDrinkUtility.ChocolateDefName))
                {
                    pawn.carryTracker.TryDropCarriedThing(
                        pawn.Position,
                        ThingPlaceMode.Near,
                        out _);
                }
            });

            this.FailOnDespawnedOrNull(SeatIndex);
            this.FailOn(() =>
                !RidgeChocolateDrinkUtility.IsEligibleGrace(pawn)
                || RidgeChocolateDrinkUtility.HasCharge(pawn));

            if (needsMixing)
            {
                this.FailOn(() =>
                    !ridgeEmongPrepared
                    && (Chocolate == null
                        || Chocolate.Destroyed
                        || Chocolate.IsForbidden(pawn)));

                yield return Toils_Goto.GotoThing(
                    ChocolateIndex,
                    PathEndMode.ClosestTouch);
                yield return new Toil
                {
                    defaultCompleteMode = ToilCompleteMode.Instant,
                    initAction = delegate
                    {
                        job.count =
                            RidgeChocolateDrinkUtility.ChocolateCount;
                    }
                };
                yield return Toils_Haul.StartCarryThing(
                    ChocolateIndex,
                    false,
                    false,
                    true);
                yield return Toils_Goto.GotoThing(
                        DrinkIndex,
                        PathEndMode.ClosestTouch)
                    .FailOnDespawnedNullOrForbidden(DrinkIndex);
                yield return new Toil
                {
                    defaultCompleteMode = ToilCompleteMode.Instant,
                    initAction = PrepareRidgeEmong
                };
            }
            else
            {
                yield return Toils_Goto.GotoThing(
                        DrinkIndex,
                        PathEndMode.ClosestTouch)
                    .FailOnDespawnedNullOrForbidden(DrinkIndex);
                yield return new Toil
                {
                    defaultCompleteMode = ToilCompleteMode.Instant,
                    initAction = delegate { job.count = 1; }
                };
                yield return Toils_Haul.StartCarryThing(
                    DrinkIndex,
                    false,
                    true,
                    false);
            }

            yield return Toils_Goto.GotoThing(SeatIndex, PathEndMode.OnCell);

            Toil drink = Toils_General.Wait(
                RidgeChocolateDrinkUtility.DrinkDuration);
            drink.tickAction = delegate
            {
                RidgeChocolateDrinkUtility.FaceDiningSurface(pawn);
            };
            drink.WithProgressBarToilDelay(SeatIndex);
            SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail(
                "Ingest_Drink");
            if (sound != null)
            {
                drink.PlaySustainerOrSound(sound);
            }
            yield return drink;

            Toil finish = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Instant,
                initAction = delegate
                {
                    Thing carried = pawn.carryTracker?.CarriedThing;
                    if (RidgeChocolateDrinkUtility.ApplyCharge(pawn, carried))
                    {
                        drinkCompleted = true;
                    }
                }
            };
            yield return finish;
        }

        private void PrepareRidgeEmong()
        {
            Thing carried = pawn.carryTracker?.CarriedThing;
            int required = RidgeChocolateDrinkUtility.ChocolateCount;
            if (carried?.def?.defName
                    != RidgeChocolateDrinkUtility.ChocolateDefName
                || carried.stackCount < required)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Thing source = DrinkSource;
            ThingDef productDef = RidgeChocolateDrinkDefOf
                .MaidnoidAdventures_RidgeEmong;
            if (source?.def?.defName
                    != RidgeChocolateDrinkUtility.GoJuiceDefName
                || source.Destroyed
                || source.stackCount < 1
                || productDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            if (carried.stackCount > required)
            {
                carried.SplitOff(required).Destroy();
                pawn.carryTracker.TryDropCarriedThing(
                    pawn.Position,
                    ThingPlaceMode.Near,
                    out _);
            }
            else
            {
                pawn.carryTracker.innerContainer.Remove(carried);
                carried.Destroy();
            }

            if (source.stackCount > 1)
            {
                source.SplitOff(1).Destroy();
            }
            else
            {
                source.Destroy();
            }

            Thing product = ThingMaker.MakeThing(productDef);
            if (!pawn.carryTracker.innerContainer.TryAdd(product))
            {
                Map map = pawn.MapHeld;
                if (map == null
                    || !GenPlace.TryPlaceThing(
                        product,
                        pawn.PositionHeld,
                        map,
                        ThingPlaceMode.Near))
                {
                    product.Destroy();
                }

                EndJobWith(JobCondition.Incompletable);
                return;
            }

            ridgeEmongPrepared = true;
            job.count = 1;
        }
    }

    [DefOf]
    public static class RidgeChocolateDrinkDefOf
    {
        [MayRequire("silversol.steelvivian")]
        public static JobDef MaidnoidAdventures_RidgeDrinkGoJuice;
        [MayRequire("silversol.steelvivian")]
        public static HediffDef MaidnoidAdventures_RidgeChocolateFocus;
        [MayRequire("silversol.steelvivian")]
        public static ThingDef MaidnoidAdventures_RidgeEmong;

        static RidgeChocolateDrinkDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(
                typeof(RidgeChocolateDrinkDefOf));
        }
    }
}
