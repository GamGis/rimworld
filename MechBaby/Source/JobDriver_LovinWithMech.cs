using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechBaby
{
    // ============================================================
    //  메카와 사랑 나누기 — 인간/메카나이터 측 (리드)
    //  TargetA = 메카, TargetB = 더블 침대
    //
    //  바닐라 JobDriver_Lovin 패턴 차용:
    //   1) 침대로 이동(Toils_Bed)
    //   2) 동기화 토일에서 메카에게 팔로워 잡(MechBaby_MechLovinPartner) 발급
    //   3) 둘 다 자리에서 하트, ticksLeft로 지속, FailOn으로 상호 종료
    //   4) 종료 시 결과(무드·임신) 적용
    // ============================================================
    public class JobDriver_LovinWithMech : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex BedInd = TargetIndex.B;
        private const int LovinDurationTicks = 1800;   // 약 30초
        private const int TicksBetweenHearts = 100;

        private int ticksLeft;

        private Pawn Mech => (Pawn)job.targetA.Thing;
        private Building_Bed Bed => (Building_Bed)job.targetB.Thing;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksLeft, "ticksLeft", 0);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(Mech, job, 1, -1, null, errorOnFailed)) return false;
            if (!pawn.Reserve(Bed, job, Bed.SleepingSlotsCount, 0, null, errorOnFailed)) return false;
            return true;
        }

        public override bool CanBeginNowWhileLyingDown()
        {
            return JobInBedUtility.InBedOrRestSpotNow(pawn, job.GetTarget(BedInd));
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(BedInd);
            this.FailOn(() => Mech == null || Mech.Dead || Bed == null || Bed.SleepingSlotsCount < 2);
            this.KeepLyingDown(BedInd);

            yield return Toils_Bed.ClaimBedIfNonMedical(BedInd, TargetIndex.None);
            yield return Toils_Bed.GotoBed(BedInd);

            // 동기화: 메카에게 팔로워 잡 발급 (바닐라 lovin'이 Partner에게 Lovin 잡 주는 방식)
            Toil sync = ToilMaker.MakeToil("MechLovinSync");
            sync.initAction = delegate
            {
                if (Mech.CurJob == null || Mech.CurJob.def != MechBabyDefOf.MechBaby_MechLovinPartner)
                {
                    Job mechJob = JobMaker.MakeJob(MechBabyDefOf.MechBaby_MechLovinPartner, pawn, Bed);
                    mechJob.playerForced = true;
                    Mech.jobs.StartJob(mechJob, JobCondition.InterruptForced);
                    ticksLeft = (int)(LovinDurationTicks * Rand.Range(0.85f, 1.15f));

                    SoundDef snd = SoundDef.Named("Lovin");
                    if (snd != null) snd.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
                }
                else
                {
                    ticksLeft = LovinDurationTicks;
                }
            };
            sync.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return sync;

            // 사랑: 침대에 누워 하트 + 지속 + 종료 시 결과
            Toil lovin = Toils_LayDown.LayDown(BedInd, true, false, false, false,
                PawnPosture.LayingOnGroundNormal, false);
            lovin.FailOn(() => Mech.CurJob == null || Mech.CurJob.def != MechBabyDefOf.MechBaby_MechLovinPartner);
            lovin.AddPreTickIntervalAction(delegate(int delta)
            {
                ticksLeft -= delta;
                if (ticksLeft <= 0) { ReadyForNextToil(); return; }
                if (pawn.IsHashIntervalTick(TicksBetweenHearts, delta) && pawn.Spawned)
                    FleckMaker.ThrowMetaIcon(pawn.Position, pawn.Map, FleckDefOf.Heart, 0.42f);
            });
            lovin.AddFinishAction(ApplyResults);
            lovin.socialMode = RandomSocialMode.Off;
            yield return lovin;
        }

        private void ApplyResults()
        {
            bool completed = ticksLeft <= 0;

            // 항상 메카 팔로워 잡 해제 → 메카 AI 복귀
            if (Mech?.CurJob != null && Mech.CurJob.def == MechBabyDefOf.MechBaby_MechLovinPartner)
            {
                Mech.jobs.EndCurrentJob(JobCondition.InterruptForced);
                Mech.jobs.CheckForJobOverride();
            }

            // 중간 실패(메카 미도착 등)면 결과 없음
            if (!completed) return;

            // 기본 무드
            if (pawn.needs?.mood?.thoughts != null)
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(MechBabyDefOf.MechBaby_LovinWithMech);

                Hediff archotechWomb = Mech.health.hediffSet.GetFirstHediffOfDef(
                    DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Archotech"));
                if (archotechWomb != null)
                {
                    ThoughtDef archotechThought = DefDatabase<ThoughtDef>.GetNamedSilentFail(
                        "MechBaby_LovinWithMech_Archotech");
                    if (archotechThought != null)
                        pawn.needs.mood.thoughts.memories.TryGainMemory(archotechThought);
                }
            }

            // IFnL/RotR 켰다면 친밀도·연애 욕구도 해소 (soft 연동, 미설치 시 무동작)
            IntimacyBridge.SatisfyFromMechLovin(pawn);

            // 임신: 관계 탭 접근 방식 또는 명시적 시도 + 유전 물질 제공자 + 자궁 + 가임 상태
            // 배란 주기를 쓰면 창이 열린 동안에만, 대신 높은 확률로 임신한다.
            // 끄면 배란 조건 없이 러빙마다 낮은 확률로 임신한다(바닐라 방식, 창작마당 요청).
            //
            // 바닐라 값은 러빙 1회당 0.05 에 양쪽 Fertility 를 곱한 것이다(디컴파일 확인:
            // `Rand.Chance(PregnancyChance * PregnancyChanceForPartners(...))`, PregnancyChance = 0.05f).
            // 메카에는 Fertility 가 없어 곱할 값이 없으므로 그 자리에 자궁 등급을 쓴다.
            // 등급을 올릴 이유가 사라지지 않게 하려는 것이다.
            // 바닐라는 임신 접근 방식으로 배수만 바꾼다(디컴파일 확인).
            //   Normal x1, AvoidPregnancy x0.25, TryForBaby x4
            // 메카 연인은 관계 탭에 저장한 값을 쓴다. 배란 주기를 켠 상태의
            // 기존 명시적 "임신 시도" 75%는 18.75% x4로 그대로 보존한다.
            // 관계 탭 설정이 없는 비연인 경로는 종전처럼 명시적 시도만 배란 중 임신한다.
            bool tryForBaby = (job.count == 1);
            bool ovulationRequired = MechBabyMod.OvulationCycleOn;
            float approachFactor =
                MechPregnancyApproachUtility.ConceptionFactor(
                    pawn, Mech, out bool hasPersistentApproach);
            if (tryForBaby)
            {
                approachFactor = TryForBabyFactor;
            }

            bool canConceive = ovulationRequired
                ? tryForBaby || hasPersistentApproach
                : true;
            if (canConceive
                && HarReproductionBridge.CanSire(pawn)
                && MechBabyValidator.HasWomb(Mech)
                && MechBabyValidator.FertileNow(Mech)
                && !MechBabyValidator.IsPregnant(Mech))
            {
                float baseChance = ovulationRequired
                    ? 0.75f / TryForBabyFactor
                    : VanillaStyleChance(Mech);
                float conceiveChance = Mathf.Clamp01(
                    baseChance * approachFactor);
                if (Rand.Chance(conceiveChance))
                {
                    BodyPartRecord abdomen = JobDriver_InstallWomb.FindAbdomenPart(Mech);
                    Hediff_MechGestation hediff = (Hediff_MechGestation)HediffMaker.MakeHediff(
                        MechBabyDefOf.MechBaby_Gestation, Mech, abdomen);
                    hediff.SetFather(pawn);
                    hediff.SetWombTier(MechBabyJobUtility.GetWombTierExtension(Mech));
                    Mech.health.AddHediff(hediff);

                    Hediff ovu = Mech.health.hediffSet.GetFirstHediffOfDef(MechBabyDefOf.MechBaby_Ovulation);
                    if (ovu != null) Mech.health.RemoveHediff(ovu);

                    Messages.Message("MechBaby_LovinPregnant".Translate(Mech.LabelShort),
                        Mech, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    Messages.Message("MechBaby_LovinCompleted".Translate(Mech.LabelShort),
                        Mech, MessageTypeDefOf.NeutralEvent);
                }
            }
            else
            {
                Messages.Message("MechBaby_LovinCompleted".Translate(Mech.LabelShort),
                    Mech, MessageTypeDefOf.NeutralEvent);
            }
        }

        // 바닐라의 TryForBaby 배수와 같은 값이다.
        // `PregnancyChanceFactor_PregnancyApproach_TryForBaby = 4f`
        private const float TryForBabyFactor = 4f;

        // 배란을 끈 상태의 1회당 임신 확률.
        // 바닐라 기준 0.05 에서 자궁 등급만큼 올린다. 1등급 5%, 2등급 7.5%, 3등급 10%.
        // 등급을 모르면 기준값을 쓴다.
        private static float VanillaStyleChance(Pawn mech)
        {
            const float baseChance = 0.05f;
            WombTierExtension ext =
                MechBabyJobUtility.GetWombTierExtension(mech);
            int tier = ext?.tier ?? 1;
            if (tier < 1)
            {
                tier = 1;
            }

            return baseChance * (1f + (tier - 1) * 0.5f);
        }
    }
}
