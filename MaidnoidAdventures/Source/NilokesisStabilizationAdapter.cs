using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal static class NilokesisStabilizationAdapter
    {
        private const string OriginalCompTypeName =
            "proj.morgan.CompStopNilo";
        private const string StoryDefName =
            "MaidnoidAdventures_SideStory_Nilokesis";
        private const string LineageDefName =
            "MaidnoidOriginal_Nilokesis";
        private const string WallImpulseStatusDefName =
            "MaidnoidAdventures_NilokesisWallImpulse";

        // 원본의 문제 행동 기회 가운데 35%만 조용히 흘려보낸다.
        // 원본 카운터와 저장값은 읽거나 덮어쓰지 않는다.
        private const float SuppressionChance = 0.35f;

        internal static void TryInstall(Harmony harmony)
        {
            Type compType = AccessTools.TypeByName(OriginalCompTypeName);
            MethodInfo executeBadEvent = compType == null
                ? null
                : AccessTools.Method(
                    compType,
                    "ExecuteBadEvent",
                    new[] { typeof(Pawn) });
            MethodInfo attackNearestWall = compType == null
                ? null
                : AccessTools.Method(
                    compType,
                    "BadEvent_AttackNearestWall",
                    new[] { typeof(Pawn) });
            MethodInfo compTick = compType == null
                ? null
                : AccessTools.Method(compType, nameof(ThingComp.CompTick));
            if (executeBadEvent == null
                && attackNearestWall == null
                && compTick == null)
            {
                return;
            }

            if (executeBadEvent != null)
            {
                try
                {
                    harmony.Patch(
                        executeBadEvent,
                        prefix: new HarmonyMethod(
                            typeof(NilokesisStabilizationAdapter),
                            nameof(ExecuteBadEventPrefix)));
                }
                catch (Exception)
                {
                    // 선택 의존성의 내부 구조가 바뀌면 완화만 끈다.
                }
            }

            if (attackNearestWall != null)
            {
                try
                {
                    harmony.Patch(
                        attackNearestWall,
                        postfix: new HarmonyMethod(
                            typeof(NilokesisStabilizationAdapter),
                            nameof(AttackNearestWallPostfix)));
                }
                catch (Exception)
                {
                    // 상태 표시에 실패해도 원본 행동과 외전 완화는 유지한다.
                }
            }

            if (compTick != null)
            {
                try
                {
                    harmony.Patch(
                        compTick,
                        postfix: new HarmonyMethod(
                            typeof(NilokesisStabilizationAdapter),
                            nameof(CompTickPostfix)));
                }
                catch (Exception)
                {
                    // 로드 중이던 행동의 상태 복원만 포기한다.
                }
            }
        }

        private static bool ExecuteBadEventPrefix(
            ThingComp __instance,
            Pawn pawn)
        {
            if (pawn == null || __instance?.parent != pawn)
            {
                return true;
            }

            if (!IsStabilizedOriginal(pawn))
            {
                return true;
            }

            return !Rand.Chance(SuppressionChance);
        }

        private static void AttackNearestWallPostfix(Pawn pawn)
        {
            if (pawn?.Faction != Faction.OfPlayer
                || !IsWallImpulseActive(pawn))
            {
                return;
            }

            EnsureWallImpulseStatus(pawn, showMessage: true);
        }

        private static void CompTickPostfix(ThingComp __instance)
        {
            Pawn pawn = __instance?.parent as Pawn;
            if (pawn?.Faction == Faction.OfPlayer
                && pawn.IsHashIntervalTick(60)
                && IsWallImpulseActive(pawn))
            {
                EnsureWallImpulseStatus(pawn, showMessage: false);
            }
        }

        private static void EnsureWallImpulseStatus(
            Pawn pawn,
            bool showMessage)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return;
            }

            HediffDef statusDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(
                    WallImpulseStatusDefName);
            if (statusDef == null
                || pawn.health.hediffSet.HasHediff(statusDef))
            {
                return;
            }

            pawn.health.AddHediff(
                HediffMaker.MakeHediff(statusDef, pawn));
            if (showMessage)
            {
                Messages.Message(
                    "MaidnoidAdventures_Nilokesis_WallImpulseStarted"
                        .Translate(pawn.LabelShort),
                    pawn,
                    MessageTypeDefOf.NegativeEvent,
                    false);
            }
        }

        internal static bool IsWallImpulseActive(Pawn pawn)
        {
            Job job = pawn?.CurJob;
            Thing target = job?.targetA.Thing;
            return job?.def == JobDefOf.AttackMelee
                && job.playerForced
                && target?.def?.category == ThingCategory.Building
                && target.def.passability == Traversability.Impassable;
        }

        internal static bool IsStabilizedOriginal(Pawn pawn)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            MaidnoidSideStoryDef story =
                DefDatabase<MaidnoidSideStoryDef>.GetNamedSilentFail(
                    StoryDefName);
            MaidnoidOriginalLineageDef lineage =
                DefDatabase<MaidnoidOriginalLineageDef>
                    .GetNamedSilentFail(LineageDefName);
            return pawn != null
                && progress?.IsScenario == true
                && story != null
                && lineage != null
                && progress.HasCompletedSideStory(story)
                && progress.HasActiveOriginal(pawn, lineage);
        }

        internal static bool CanCalm(Pawn controller, Pawn nilokesis)
        {
            return controller?.Faction == Faction.OfPlayer
                && controller.RaceProps?.Humanlike == true
                && !controller.RaceProps.IsMechanoid
                && controller.IsFreeColonist
                && controller.Spawned
                && !controller.Dead
                && !controller.Downed
                && !controller.InMentalState
                && nilokesis?.Faction == Faction.OfPlayer
                && nilokesis.Spawned
                && !nilokesis.Dead
                && !nilokesis.Downed
                && controller.Map == nilokesis.Map
                && MaidnoidAffinityUtility.IsControllerOf(
                    controller,
                    nilokesis)
                && IsStabilizedOriginal(nilokesis)
                && IsWallImpulseActive(nilokesis);
        }

        internal static bool StopWallImpulse(Pawn nilokesis)
        {
            if (!IsStabilizedOriginal(nilokesis)
                || !IsWallImpulseActive(nilokesis))
            {
                return false;
            }

            nilokesis.jobs.EndCurrentJob(JobCondition.InterruptForced);
            RemoveWallImpulseStatus(nilokesis);
            return true;
        }

        private static void RemoveWallImpulseStatus(Pawn pawn)
        {
            HediffDef statusDef =
                DefDatabase<HediffDef>.GetNamedSilentFail(
                    WallImpulseStatusDefName);
            Hediff status = statusDef == null
                ? null
                : pawn?.health?.hediffSet?.GetFirstHediffOfDef(statusDef);
            if (status != null)
            {
                pawn.health.RemoveHediff(status);
            }
        }
    }

    public sealed class FloatMenuOptionProvider_CalmNilokesis
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn controller = context.FirstSelectedPawn;
            if (clickedPawn?.Faction != Faction.OfPlayer
                || !clickedPawn.Spawned
                || !NilokesisStabilizationAdapter
                    .IsStabilizedOriginal(clickedPawn)
                || !NilokesisStabilizationAdapter
                    .IsWallImpulseActive(clickedPawn)
                || controller?.Faction != Faction.OfPlayer
                || controller.RaceProps?.Humanlike != true
                || controller.RaceProps.IsMechanoid
                || !controller.IsFreeColonist)
            {
                yield break;
            }

            string label = "MaidnoidAdventures_Nilokesis_Calm"
                .Translate(clickedPawn.LabelShort);
            if (!MaidnoidAffinityUtility.IsControllerOf(
                    controller,
                    clickedPawn))
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_Affinity_ControllerOnly"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            if (controller.Downed || controller.InMentalState)
            {
                yield return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_Nilokesis_ControllerUnavailable"
                            .Translate()
                        + ")",
                    null);
                yield break;
            }

            if (controller.Map != clickedPawn.Map
                || !controller.CanReach(
                    clickedPawn,
                    PathEndMode.Touch,
                    Danger.Some))
            {
                yield return new FloatMenuOption(
                    label + " (" + "CannotReach".Translate() + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    if (!NilokesisStabilizationAdapter.CanCalm(
                            controller,
                            clickedPawn))
                    {
                        return;
                    }

                    Job calmJob = JobMaker.MakeJob(
                        MaidnoidAdventuresDefOf
                            .MaidnoidAdventures_CalmNilokesis,
                        clickedPawn);
                    calmJob.playerForced = true;
                    calmJob.locomotionUrgency =
                        LocomotionUrgency.Sprint;
                    controller.jobs.TryTakeOrderedJob(
                        calmJob,
                        JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedPawn);
        }
    }

    public sealed class JobDriver_CalmNilokesis : JobDriver
    {
        private const int CalmTicks = 300;

        private Pawn Nilokesis => job.GetTarget(TargetIndex.A).Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        public override string GetReport()
        {
            return "MaidnoidAdventures_Nilokesis_Calming"
                .Translate(Nilokesis?.LabelShort ?? "닐로케시스");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(
                () => Nilokesis == null
                    || Nilokesis.Dead
                    || Nilokesis.Downed
                    || !MaidnoidAffinityUtility.IsControllerOf(
                        pawn,
                        Nilokesis));

            yield return Toils_Goto.GotoThing(
                    TargetIndex.A,
                    PathEndMode.Touch)
                .FailOn(
                    () => !NilokesisStabilizationAdapter
                        .IsWallImpulseActive(Nilokesis));

            Toil stopAttack = ToilMaker.MakeToil(
                "StopNilokesisWallImpulse");
            stopAttack.initAction = delegate
            {
                if (!NilokesisStabilizationAdapter.CanCalm(
                        pawn,
                        Nilokesis)
                    || !NilokesisStabilizationAdapter
                        .StopWallImpulse(Nilokesis))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Messages.Message(
                    "MaidnoidAdventures_Nilokesis_CalmOrdered"
                        .Translate(
                            pawn.LabelShort,
                            Nilokesis.LabelShort),
                    Nilokesis,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            stopAttack.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return stopAttack;

            Toil calm = Toils_General.Wait(CalmTicks, TargetIndex.A);
            calm.handlingFacing = true;
            calm.WithProgressBarToilDelay(TargetIndex.A);
            yield return calm;
        }
    }

    public sealed class HediffCompProperties_NilokesisWallImpulseStatus
        : HediffCompProperties
    {
        public HediffCompProperties_NilokesisWallImpulseStatus()
        {
            compClass = typeof(HediffComp_NilokesisWallImpulseStatus);
        }
    }

    public sealed class HediffComp_NilokesisWallImpulseStatus : HediffComp
    {
        public override void CompPostTick(ref float severityAdjustment)
        {
            Pawn pawn = parent?.pawn;
            if (pawn == null
                || pawn.Dead
                || (pawn.IsHashIntervalTick(60)
                    && !NilokesisStabilizationAdapter
                        .IsWallImpulseActive(pawn)))
            {
                severityAdjustment -= parent?.Severity ?? 1f;
            }
        }
    }
}
