using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechLovers
{
    // 반지함을 들고 메카에게 걸어가 고백한다.
    // TargetA = 메카, TargetB = 청혼 반지함.
    public class JobDriver_MechPropose : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex BoxInd = TargetIndex.B;
        private const int ConfessTicks = 180;      // 고백 연출 길이(약 3초)
        private const int MechWaitExpiry = 2500;   // 메카가 대기할 최대 틱(이동+연출 여유)

        // 고백 음악 핸들 — 원샷이 아니라 Sustainer로 재생해 고백 종료 시 .End()로 끊는다.
        private Sustainer proposeSustainer;

        private Pawn Mech => job.GetTarget(MechInd).Thing as Pawn;
        private Thing Box => job.GetTarget(BoxInd).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Box, job, 1, 1, null, errorOnFailed);
        }

        private void StopSong()
        {
            if (proposeSustainer != null && !proposeSustainer.Ended)
                proposeSustainer.End();
            proposeSustainer = null;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(MechInd);
            this.FailOn(() => Mech == null || Mech.Dead);
            this.FailOn(() => Box == null);

            // 잡이 어떤 이유로든 끝나면(실패/중단 포함) 음악도 확실히 정지 (음악 고아 방지)
            this.AddFinishAction(delegate { StopSong(); });

            // 0) 시작 — 배경음 페이드아웃 + 고백 음악(Sustainer) + 메카 대기
            Toil start = new Toil();
            start.initAction = delegate
            {
                Find.MusicManagerPlay?.ForceFadeoutAndSilenceFor(26f, 2f);
                proposeSustainer = MechLoversProposeDefOf.MechLovers_ProposeSong
                    ?.TrySpawnSustainer(SoundInfo.OnCamera());
                ForceMechWait();
            };
            start.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return start;

            // 1) 반지함 픽업
            yield return Toils_Goto.GotoThing(BoxInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(BoxInd);
            yield return Toils_Haul.StartCarryThing(BoxInd, false, false, false);

            // 2) 메카에게 이동
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            // 3) 도착 — 카메라 프레이밍 + 메카 재고정(혹시 풀렸으면)
            Toil focus = new Toil();
            focus.initAction = delegate
            {
                ForceMechWait();
                CameraJumper.TryJump(pawn, CameraJumper.MovementMode.Pan);
            };
            focus.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return focus;

            // 4) 고백 — 3초 멈춤 + 하트 + 서로 마주봄
            Toil confess = new Toil();
            confess.defaultCompleteMode = ToilCompleteMode.Delay;
            confess.defaultDuration = ConfessTicks;
            confess.handlingFacing = true;
            confess.tickAction = delegate
            {
                if (Mech != null)
                {
                    pawn.rotationTracker.FaceTarget(Mech);
                    Mech.rotationTracker.FaceTarget(pawn);
                }
                if (pawn.IsHashIntervalTick(30))
                {
                    FleckMaker.ThrowMetaIcon(pawn.Position, pawn.Map, FleckDefOf.Heart);
                    if (Mech != null) FleckMaker.ThrowMetaIcon(Mech.Position, Mech.Map, FleckDefOf.Heart);
                }
            };
            // 고백이 끝나는(또는 중단되는) 정확한 시점에 음악 정지
            confess.AddFinishAction(delegate { StopSong(); });
            yield return confess;

            // 5) 판정 + 메카 해제
            Toil resolve = new Toil();
            resolve.initAction = delegate
            {
                StopSong(); // 혹시 남아있으면 확실히 정지
                MechLoversProposeUtil.ResolveCarriedProposal(pawn, Mech);
                ReleaseMech();
            };
            resolve.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return resolve;
        }

        // 메카를 그 자리에 멈춰 세움 (고백 동안 가만히 기다리게)
        private void ForceMechWait()
        {
            if (Mech == null || Mech.Dead || !Mech.Spawned || Mech.jobs == null) return;
            if (Mech.CurJobDef == JobDefOf.Wait_MaintainPosture) return;
            Job w = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture);
            w.expiryInterval = MechWaitExpiry;
            Mech.jobs.StartJob(w, JobCondition.InterruptForced);
        }

        // 고백 끝나면 메카 대기 해제 → 하던 일로 복귀
        private void ReleaseMech()
        {
            if (Mech?.jobs == null) return;
            if (Mech.CurJobDef == JobDefOf.Wait_MaintainPosture)
                Mech.jobs.EndCurrentJob(JobCondition.Succeeded);
        }
    }
}
