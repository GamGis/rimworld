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
    [DefOf]
    public static class MaidnoidCreativityRelayDefOf
    {
        public static HediffDef
            MaidnoidAdventures_CreativityCommandRelayImplant;
        public static HediffDef
            MaidnoidAdventures_BorrowedCreativity;
        public static JobDef
            MaidnoidAdventures_TransferCreativity;

        static MaidnoidCreativityRelayDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(
                typeof(MaidnoidCreativityRelayDefOf));
        }
    }

    internal static class MaidnoidCreativityRelayUtility
    {
        internal const int TransferTicks = 300;

        internal static bool HasImplant(Pawn controller)
        {
            HediffDef implant = MaidnoidCreativityRelayDefOf
                .MaidnoidAdventures_CreativityCommandRelayImplant;
            return implant != null
                && controller?.health?.hediffSet?.HasHediff(implant) == true;
        }

        internal static bool HasCreativeInspiration(Pawn controller)
        {
            return controller?.InspirationDef
                == InspirationDefOf.Inspired_Creativity;
        }

        internal static bool HasBorrowedCreativity(Pawn mech)
        {
            HediffDef charge = MaidnoidCreativityRelayDefOf
                .MaidnoidAdventures_BorrowedCreativity;
            return charge != null
                && mech?.health?.hediffSet?.HasHediff(charge) == true;
        }

        internal static bool HasQualityWork(Pawn mech)
        {
            List<WorkTypeDef> workTypes =
                mech?.RaceProps?.mechEnabledWorkTypes;
            if (workTypes.NullOrEmpty())
            {
                return false;
            }

            for (int index = 0; index < workTypes.Count; index++)
            {
                List<SkillDef> skills = workTypes[index]?.relevantSkills;
                if (skills == null)
                {
                    continue;
                }

                for (int skillIndex = 0;
                     skillIndex < skills.Count;
                     skillIndex++)
                {
                    if (IsQualitySkill(skills[skillIndex]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static bool IsQualitySkill(SkillDef skill)
        {
            return skill == SkillDefOf.Construction
                || skill == SkillDefOf.Crafting
                || skill == SkillDefOf.Artistic;
        }

        internal static bool CanTransfer(Pawn controller, Pawn mech)
        {
            return controller?.Faction == Faction.OfPlayer
                && controller.RaceProps?.Humanlike == true
                && !controller.RaceProps.IsMechanoid
                && controller.IsFreeColonist
                && controller.Spawned
                && !controller.Dead
                && !controller.Downed
                && !controller.InMentalState
                && HasImplant(controller)
                && HasCreativeInspiration(controller)
                && mech?.Faction == Faction.OfPlayer
                && mech.RaceProps?.IsMechanoid == true
                && mech.Spawned
                && !mech.Dead
                && !mech.Downed
                && !mech.Drafted
                && controller.Map == mech.Map
                && mech.GetOverseer() == controller
                && HasQualityWork(mech)
                && !HasBorrowedCreativity(mech);
        }

        internal static bool CompleteTransfer(Pawn controller, Pawn mech)
        {
            if (!CanTransfer(controller, mech))
            {
                return false;
            }

            HediffDef charge = MaidnoidCreativityRelayDefOf
                .MaidnoidAdventures_BorrowedCreativity;
            InspirationHandler inspirationHandler =
                controller.mindState?.inspirationHandler;
            if (charge == null
                || inspirationHandler?.CurStateDef
                    != InspirationDefOf.Inspired_Creativity)
            {
                return false;
            }

            mech.health.AddHediff(HediffMaker.MakeHediff(charge, mech));
            inspirationHandler.EndInspiration(
                InspirationDefOf.Inspired_Creativity);
            return true;
        }
    }

    public sealed class FloatMenuOptionProvider_TransferCreativity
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
            if (controller?.Faction != Faction.OfPlayer
                || controller.RaceProps?.Humanlike != true
                || controller.RaceProps.IsMechanoid
                || !controller.IsFreeColonist
                || !MaidnoidCreativityRelayUtility.HasImplant(controller)
                || clickedPawn?.Faction != Faction.OfPlayer
                || clickedPawn.RaceProps?.IsMechanoid != true
                || clickedPawn.GetOverseer() != controller)
            {
                yield break;
            }

            string label =
                "MaidnoidAdventures_CreativityRelay_Transfer"
                    .Translate(clickedPawn.LabelShort);
            string disabledReason = DisabledReason(controller, clickedPawn);
            if (!disabledReason.NullOrEmpty())
            {
                yield return new FloatMenuOption(
                    label + " (" + disabledReason + ")",
                    null);
                yield break;
            }

            yield return new FloatMenuOption(
                label,
                delegate
                {
                    if (!MaidnoidCreativityRelayUtility.CanTransfer(
                            controller,
                            clickedPawn))
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        MaidnoidCreativityRelayDefOf
                            .MaidnoidAdventures_TransferCreativity,
                        clickedPawn);
                    job.playerForced = true;
                    controller.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                clickedPawn);
        }

        private static string DisabledReason(Pawn controller, Pawn mech)
        {
            if (!MaidnoidCreativityRelayUtility
                    .HasCreativeInspiration(controller))
            {
                return "MaidnoidAdventures_CreativityRelay_NoInspiration"
                    .Translate();
            }

            if (!MaidnoidCreativityRelayUtility.HasQualityWork(mech))
            {
                return "MaidnoidAdventures_CreativityRelay_NoQualityWork"
                    .Translate();
            }

            if (MaidnoidCreativityRelayUtility
                .HasBorrowedCreativity(mech))
            {
                return "MaidnoidAdventures_CreativityRelay_AlreadyInspired"
                    .Translate();
            }

            if (controller.Downed
                || controller.InMentalState
                || mech.Downed
                || mech.Drafted)
            {
                return "MaidnoidAdventures_CreativityRelay_Unavailable"
                    .Translate();
            }

            if (controller.Map != mech.Map
                || !controller.CanReach(
                    mech,
                    PathEndMode.Touch,
                    Danger.Some))
            {
                return "CannotReach".Translate();
            }

            return null;
        }
    }

    public sealed class JobDriver_TransferCreativity : JobDriver
    {
        private Pawn Mech => job.GetTarget(TargetIndex.A).Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                Mech,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        public override string GetReport()
        {
            return "MaidnoidAdventures_CreativityRelay_Transferring"
                .Translate(Mech?.LabelShort ?? "메카노이드");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(
                () => !MaidnoidCreativityRelayUtility
                    .CanTransfer(pawn, Mech));

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil holdMech = ToilMaker.MakeToil(
                "HoldMechForCreativityTransfer");
            holdMech.initAction = delegate
            {
                Job waitJob = JobMaker.MakeJob(
                    JobDefOf.Wait_Combat,
                    Mech.Position);
                waitJob.expiryInterval =
                    MaidnoidCreativityRelayUtility.TransferTicks + 60;
                waitJob.playerForced = true;
                Mech.jobs.TryTakeOrderedJob(waitJob, JobTag.Misc);
            };
            holdMech.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return holdMech;

            Toil transfer = Toils_General.Wait(
                MaidnoidCreativityRelayUtility.TransferTicks,
                TargetIndex.A);
            transfer.handlingFacing = true;
            transfer.WithProgressBarToilDelay(TargetIndex.A);
            yield return transfer;

            Toil finish = ToilMaker.MakeToil(
                "CompleteCreativityTransfer");
            finish.initAction = delegate
            {
                if (!MaidnoidCreativityRelayUtility
                    .CompleteTransfer(pawn, Mech))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                Messages.Message(
                    "MaidnoidAdventures_CreativityRelay_Transferred"
                        .Translate(pawn.LabelShort, Mech.LabelShort),
                    Mech,
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    internal static class MaidnoidCreativityRelayPatches
    {
        internal static void TryInstall(Harmony harmony)
        {
            MethodInfo quality = AccessTools.Method(
                typeof(QualityUtility),
                nameof(QualityUtility.GenerateQualityCreatedByPawn),
                new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) });
            if (quality == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] creative inspiration quality "
                    + "hook was not found; the relay was skipped.");
                return;
            }

            var postfix = new HarmonyMethod(
                typeof(MaidnoidCreativityRelayPatches),
                nameof(QualityPostfix))
            {
                priority = Priority.First
            };
            harmony.Patch(quality, postfix: postfix);
        }

        private static void QualityPostfix(
            Pawn pawn,
            SkillDef relevantSkill,
            bool consumeInspiration,
            ref QualityCategory __result)
        {
            if (pawn?.RaceProps?.IsMechanoid != true
                || !consumeInspiration
                || !MaidnoidCreativityRelayUtility
                    .IsQualitySkill(relevantSkill)
                || !MaidnoidCreativityRelayUtility
                    .HasBorrowedCreativity(pawn))
            {
                return;
            }

            if (__result < QualityCategory.Legendary)
            {
                __result = (QualityCategory)Mathf.Min(
                    (int)__result + 2,
                    (int)QualityCategory.Legendary);
            }

            HediffDef charge = MaidnoidCreativityRelayDefOf
                .MaidnoidAdventures_BorrowedCreativity;
            Hediff hediff = pawn.health?.hediffSet
                ?.GetFirstHediffOfDef(charge);
            if (hediff != null)
            {
                pawn.health.RemoveHediff(hediff);
            }

            Messages.Message(
                "MaidnoidAdventures_CreativityRelay_QualityApplied"
                    .Translate(pawn.LabelShort, __result.GetLabel()),
                pawn,
                MessageTypeDefOf.PositiveEvent,
                false);
        }
    }
}
