using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechSkillGrowth
{
    public sealed class JobDriver_AnalyzeProtocol : JobDriver
    {
        private Building_ProtocolAnalyzer Analyzer => TargetThingA as Building_ProtocolAnalyzer;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return Analyzer != null
                && pawn.Reserve(Analyzer, job, 1, -1, null, errorOnFailed)
                && pawn.ReserveSittableOrSpot(Analyzer.InteractionCell, job, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Analyzer == null || !Analyzer.CanWorkNow(pawn).Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil analyze = ToilMaker.MakeToil("AnalyzeProtocol");
            analyze.tickIntervalAction = delta =>
            {
                Analyzer.DoWork(pawn, delta);
                if (!Analyzer.Working)
                {
                    pawn.jobs.EndCurrentJob(JobCondition.Succeeded);
                }
            };
            analyze.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
            analyze.WithProgressBar(TargetIndex.A, () => Analyzer?.ProgressPercent ?? 0f,
                interpolateBetweenActorAndTarget: false, offsetZ: 0f);
            analyze.defaultCompleteMode = ToilCompleteMode.Never;
            yield return analyze;
        }
    }

    public sealed class JobDriver_AssembleProtocolCore : JobDriver
    {
        private Building_ProtocolAssembler Assembler => TargetThingA as Building_ProtocolAssembler;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return Assembler != null
                && pawn.Reserve(Assembler, job, 1, -1, null, errorOnFailed)
                && pawn.ReserveSittableOrSpot(Assembler.InteractionCell, job, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Assembler == null || !Assembler.CanBeWorkedOnNow.Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil assemble = ToilMaker.MakeToil("AssembleProtocolCore");
            assemble.tickIntervalAction = delta =>
            {
                float amount = pawn.GetStatValue(StatDefOf.ResearchSpeed)
                    * Assembler.GetStatValue(StatDefOf.AssemblySpeedFactor)
                    * delta;
                Assembler.DoWork(amount);
                pawn.GainComfortFromCellIfPossible(delta, chairsOnly: true);
                if (!Assembler.Working)
                {
                    pawn.jobs.EndCurrentJob(JobCondition.Succeeded);
                }
            };
            assemble.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
            assemble.WithEffect(EffecterDefOf.GeneAssembler_Working, TargetIndex.A);
            assemble.WithProgressBar(TargetIndex.A, () => Assembler?.ProgressPercent ?? 0f,
                interpolateBetweenActorAndTarget: false, offsetZ: 0f);
            assemble.activeSkill = () => SkillDefOf.Intellectual;
            assemble.defaultCompleteMode = ToilCompleteMode.Never;
            yield return assemble;
        }
    }

    public sealed class JobDriver_InstallProtocolCore : JobDriver
    {
        private Thing_ProtocolCore Core => TargetThingA as Thing_ProtocolCore;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return Core != null && pawn.Reserve(Core, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil install = Toils_General.Wait(600, TargetIndex.A);
            install.WithProgressBarToilDelay(TargetIndex.A);
            install.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            yield return install;

            yield return Toils_General.Do(() =>
            {
                if (Core == null)
                {
                    return;
                }

                AcceptanceReport report = MechSkillUtility.Progress(pawn)?.InstallProtocols(Core.Protocols)
                    ?? (AcceptanceReport)false;
                if (!report.Accepted)
                {
                    Messages.Message(report.Reason, pawn, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }

                Core.Destroy();
                Messages.Message("MechSkillGrowth_Protocol_Installed".Translate(pawn.LabelShortCap), pawn,
                    MessageTypeDefOf.PositiveEvent, historical: false);
            });
        }
    }
}
