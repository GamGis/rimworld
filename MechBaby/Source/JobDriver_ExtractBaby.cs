using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechBaby
{
    // ============================================================
    //  아기 추출 JobDriver
    //  TargetA = 메카 (출산 준비 완료 상태)
    //  메카나이터가 충전기 앞 메카에게 1분 작업으로 아기 추출.
    // ============================================================
    public class JobDriver_ExtractBaby : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(MechInd), job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOn(() =>
            {
                if (!(job.GetTarget(MechInd).Thing is Pawn mech)) return true;
                if (mech.Dead) return true;
                HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
                if (readyDef == null) return true;
                if (!mech.health.hediffSet.HasHediff(readyDef)) return true;
                return false;
            });

            // 1) 메카까지 이동
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            // 2) 1분 작업 (메카 수리 이펙트)
            int workTicks = MechBabyJobUtility.CalculateWorkTicks(pawn);
            Toil work = Toils_General.WaitWith(MechInd, workTicks, true, true, false, MechInd)
                .WithEffect(EffecterDefOf.MechRepairing, MechInd, null)
                .PlaySustainerOrSound(SoundDefOf.RepairMech_Touch, 1f);
            work.activeSkill = (() => SkillDefOf.Intellectual);
            yield return work;

            // 3) 출산 실행
            Toil apply = ToilMaker.MakeToil("ExtractBabyApply");
            apply.initAction = delegate
            {
                Pawn worker = apply.actor;
                Pawn mech = job.GetTarget(MechInd).Pawn;
                if (mech == null)
                {
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                HediffDef readyDef = DefDatabase<HediffDef>.GetNamed("MechBaby_ReadyToBirth");
                Hediff_ReadyToBirth readyH = mech.health.hediffSet
                    .GetFirstHediffOfDef(readyDef) as Hediff_ReadyToBirth;
                if (readyH == null)
                {
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                // 출산 실행 — Hediff_MechGestation.DoBirth 호출
                Hediff_MechGestation.DoBirth(
                    mech: mech,
                    father: readyH.father,
                    mother: readyH.mother,
                    xenotype: readyH.xenotype,
                    xenotypeName: readyH.xenotypeName,
                    iconDef: readyH.iconDef,
                    embryoGeneSet: readyH.embryoGeneSet,
                    wombTierExt: readyH.GetWombTierExtension(),
                    hediffToRemove: readyH
                );

                worker.skills?.Learn(SkillDefOf.Intellectual, 250f);
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
