using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechanoidMilk
{
    public class JobDriver_MilkMech : JobDriver
    {
        private const int MilkingDuration = 400; // ~6.7 seconds at normal speed

        private Pawn MechTarget => (Pawn)TargetThingA;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(MechTarget, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDowned(TargetIndex.A);

            // 메이드 쪽으로 이동
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            // 착유 작업 (진행 바 표시) + 대상 메이드를 그 자리에 묶어두기
            Toil milkToil = ToilMaker.MakeToil("MilkMechanoid");
            milkToil.defaultCompleteMode = ToilCompleteMode.Delay;
            milkToil.defaultDuration = MilkingDuration;
            milkToil.WithProgressBarToilDelay(TargetIndex.A);
            milkToil.handlingFacing = true;
            milkToil.initAction = delegate
            {
                pawn.rotationTracker.FaceTarget(MechTarget);

                // 대상 메이드가 다른 일을 하고 있으면 중단시키고 Wait Job 부여
                // 이렇게 하면 메이드가 그 자리에서 가만히 서서 착유를 받음
                if (MechTarget != null && MechTarget.jobs != null && MechTarget.Spawned && !MechTarget.Dead)
                {
                    Job waitJob = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture);
                    waitJob.expiryInterval = MilkingDuration + 60; // 착유 시간 + 약간의 여유
                    MechTarget.jobs.StartJob(waitJob, JobCondition.InterruptForced, null, false, true, null, null, false, false);

                    // 착유자 방향을 바라보게
                    MechTarget.rotationTracker.FaceTarget(pawn);
                }
            };
            // 매 틱마다 메이드가 착유자를 바라보도록 유지 (이동 방지에는 Wait Job이 이미 처리)
            milkToil.tickAction = delegate
            {
                if (MechTarget != null && MechTarget.Spawned && !MechTarget.Dead)
                {
                    MechTarget.rotationTracker.FaceTarget(pawn);
                }
            };
            yield return milkToil;

            // 완료: 메이드별 우유 생성 및 쿨다운 기록
            Toil finishToil = ToilMaker.MakeToil("FinishMilking");
            finishToil.defaultCompleteMode = ToilCompleteMode.Instant;
            finishToil.initAction = delegate
            {
                // 대상 메이드의 Wait Job 즉시 종료 (다시 평소대로 행동)
                if (MechTarget != null && MechTarget.jobs != null && MechTarget.CurJobDef == JobDefOf.Wait_MaintainPosture)
                {
                    MechTarget.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }

                MilkEntry entry = MilkRegistry.GetEntry(MechTarget.def);
                if (entry == null)
                {
                    Log.Warning($"[MechanoidMilk] No registry entry for {MechTarget.def.defName}");
                    return;
                }

                // 메이드 전용 우유 생성
                ThingDef milkDef = entry.MilkDef;
                if (milkDef == null)
                {
                    Log.Warning($"[MechanoidMilk] Milk def '{entry.milkDefName}' not found");
                    return;
                }

                Thing milk = ThingMaker.MakeThing(milkDef);
                milk.stackCount = entry.EffectiveMilkAmount;
                GenPlace.TryPlaceThing(milk, pawn.Position, pawn.Map, ThingPlaceMode.Near);

                // 착유 쿨다운 기록
                MilkTracker tracker = MilkTracker.Get;
                tracker?.RecordMilking(MechTarget);
            };
            yield return finishToil;
        }
    }
}
