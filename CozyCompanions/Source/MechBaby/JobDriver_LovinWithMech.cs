using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechBaby
{
    // ============================================================
    //  메카와 침대에서 시간 보내기
    //  TargetA = 메카, TargetB = 더블 침대
    //  메카를 침대로 걸어가게 + 사랑 후 자동으로 작업 복귀
    // ============================================================
    public class JobDriver_LovinWithMech : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex BedInd = TargetIndex.B;

        // 사랑 지속 시간 (약 30초 = 1800 tick)
        private const int LovinDurationTicks = 1800;
        // 메카 침대 도착 대기 최대 시간 (1분)
        private const int MaxWaitTicks = 3600;

        private Pawn Mech => (Pawn)job.targetA.Thing;
        private Building_Bed Bed => (Building_Bed)job.targetB.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(Mech, job, 1, 1, null, errorOnFailed)) return false;
            if (!pawn.Reserve(Bed, job, Bed.SleepingSlotsCount, 0, null, errorOnFailed)) return false;
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(BedInd);
            this.FailOn(() =>
            {
                if (Mech == null || Mech.Dead) return true;
                if (Bed == null) return true;
                if (Bed.SleepingSlotsCount < 2) return true;
                return false;
            });

            // 1) 메카에게 침대로 가는 잡 발급
            Toil sendMech = ToilMaker.MakeToil("SendMechToBed");
            sendMech.initAction = delegate
            {
                // 메카의 현재 잡 (충전 등) 강제 종료
                Mech.jobs.StopAll();

                // 메카를 침대 옆 슬롯으로 텔레포트가 아닌 자연스러운 이동
                IntVec3 mechBedCell = Bed.GetSleepingSlotPos(1);
                Job gotoJob = JobMaker.MakeJob(JobDefOf.Goto, mechBedCell);
                gotoJob.locomotionUrgency = LocomotionUrgency.Walk;
                gotoJob.expiryInterval = -1;        // 만료 없음
                gotoJob.checkOverrideOnExpire = false;  // 만료 시 AI 우회 방지
                gotoJob.playerForced = true;        // 플레이어 강제 — AI가 끼어들지 못함
                Mech.jobs.StartJob(gotoJob, JobCondition.InterruptForced);
            };
            sendMech.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return sendMech;

            // 2) 메카나이터가 침대로 이동
            Toil gotoBed = ToilMaker.MakeToil("LovinGotoBed");
            gotoBed.initAction = delegate
            {
                IntVec3 bedCell = Bed.GetSleepingSlotPos(0);
                pawn.pather.StartPath(bedCell, PathEndMode.OnCell);
            };
            gotoBed.defaultCompleteMode = ToilCompleteMode.PatherArrival;
            yield return gotoBed;

            // 3) 메카가 침대에 도착할 때까지 대기
            int waitTicks = 0;
            Toil waitForMech = ToilMaker.MakeToil("WaitForMech");
            waitForMech.defaultCompleteMode = ToilCompleteMode.Never;
            waitForMech.initAction = delegate { waitTicks = 0; };
            waitForMech.tickAction = delegate
            {
                waitTicks++;
                IntVec3 mechBedCell = Bed.GetSleepingSlotPos(1);

                if (Mech.Position == mechBedCell)
                {
                    // 메카가 침대 슬롯에 정확히 도착
                    // 메카 잡 종료 시켜서 멈춰있게
                    Mech.jobs.StopAll();
                    ReadyForNextToil();
                }
                else if (waitTicks > MaxWaitTicks)
                {
                    // 타임아웃 — 잡 실패
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            yield return waitForMech;

            // 4) 사랑 나누기
            Toil lovin = ToilMaker.MakeToil("LovinAction");
            lovin.defaultCompleteMode = ToilCompleteMode.Delay;
            lovin.defaultDuration = LovinDurationTicks;
            lovin.handlingFacing = true;
            lovin.initAction = delegate
            {
                SoundDef sound = SoundDef.Named("Lovin") ?? null;
                if (sound != null)
                {
                    sound.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
                }

                // 메카가 사랑 동안 자리 지키게 Wait 잡 발급 (한 번만)
                Job waitJob = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture);
                waitJob.expiryInterval = LovinDurationTicks + 200;
                waitJob.checkOverrideOnExpire = false;
                waitJob.playerForced = true;
                Mech.jobs.StartJob(waitJob, JobCondition.InterruptForced);
            };
            lovin.tickAction = delegate
            {
                pawn.rotationTracker.FaceCell(Mech.Position);

                // 하트 이펙트
                if (pawn.IsHashIntervalTick(120))
                {
                    FleckDef heartFleck = DefDatabase<FleckDef>.GetNamedSilentFail("Heart");
                    if (heartFleck != null)
                    {
                        Vector3 spawnPos = (pawn.DrawPos + Mech.DrawPos) / 2f;
                        spawnPos.z += 0.5f;
                        FleckMaker.ThrowMetaIcon(spawnPos.ToIntVec3(), pawn.Map, heartFleck);
                    }
                }
            };
            yield return lovin;

            // 5) 결과 적용 + 메카 잡 해제 (자동으로 새 작업/충전으로 복귀)
            Toil apply = ToilMaker.MakeToil("LovinResult");
            apply.initAction = delegate
            {
                // 기본 무드 버프
                if (pawn.needs?.mood?.thoughts != null)
                {
                    pawn.needs.mood.thoughts.memories.TryGainMemory(
                        MechBabyDefOf.MechBaby_LovinWithMech);

                    // 초월공학 자궁 보유 메카와 사랑 시 추가 무드
                    Hediff archotechWomb = Mech.health.hediffSet.GetFirstHediffOfDef(
                        DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Archotech"));
                    if (archotechWomb != null)
                    {
                        ThoughtDef archotechThought = DefDatabase<ThoughtDef>.GetNamedSilentFail(
                            "MechBaby_LovinWithMech_Archotech");
                        if (archotechThought != null)
                        {
                            pawn.needs.mood.thoughts.memories.TryGainMemory(archotechThought);
                        }
                    }
                }

                // 배란 중이고 + 임신 시도(tryForBaby) + 남성 메카나이터일 때만 임신 가능
                bool tryForBaby = (job.count == 1);
                if (tryForBaby
                    && pawn.gender == Gender.Male
                    && MechBabyValidator.HasWomb(Mech)
                    && MechBabyValidator.IsOvulating(Mech)
                    && !MechBabyValidator.IsPregnant(Mech))
                {
                    if (Rand.Chance(0.75f))
                    {
                        BodyPartRecord abdomen = JobDriver_InstallWomb.FindAbdomenPart(Mech);
                        Hediff_MechGestation hediff = (Hediff_MechGestation)HediffMaker.MakeHediff(
                            MechBabyDefOf.MechBaby_Gestation, Mech, abdomen);
                        hediff.SetFather(pawn);
                        hediff.SetWombTier(MechBabyJobUtility.GetWombTierExtension(Mech));
                        Mech.health.AddHediff(hediff);

                        Hediff ovu = Mech.health.hediffSet.GetFirstHediffOfDef(
                            MechBabyDefOf.MechBaby_Ovulation);
                        if (ovu != null) Mech.health.RemoveHediff(ovu);

                        Messages.Message(
                            "MechBaby_LovinPregnant".Translate(Mech.LabelShort),
                            Mech, MessageTypeDefOf.PositiveEvent);
                    }
                    else
                    {
                        Messages.Message(
                            "MechBaby_LovinCompleted".Translate(Mech.LabelShort),
                            Mech, MessageTypeDefOf.NeutralEvent);
                    }
                }
                else
                {
                    Messages.Message(
                        "MechBaby_LovinCompleted".Translate(Mech.LabelShort),
                        Mech, MessageTypeDefOf.NeutralEvent);
                }

                // 메카 잡 해제 — 메카 AI가 자동으로 새 작업/충전 잡 선택
                Mech.jobs.EndCurrentJob(JobCondition.InterruptForced);
                Mech.jobs.CheckForJobOverride();
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
