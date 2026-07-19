using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MechBaby
{
    // ============================================================
    //  공통 유틸: 작업 시간, 성공률
    // ============================================================
    public static class MechBabyJobUtility
    {
        public const int BaseWorkTicks = 3600;

        public static float CalculateSuccessChance(Pawn overseer)
        {
            int level = overseer.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 8;
            return 0.5f + (level / 20f) * 0.5f;
        }

        public static int CalculateWorkTicks(Pawn overseer)
        {
            float speed = overseer.GetStatValue(StatDefOf.WorkSpeedGlobal);
            if (speed < 0.1f) speed = 0.1f;
            return (int)(BaseWorkTicks / speed);
        }

        // 메카에 이식된 자궁의 티어 정보 조회.
        // WombInstalled hediff의 severity로 티어를 식별:
        // 0.1=T1, 0.5=T2, 1.0=T3
        public static WombTierExtension GetWombTierExtension(Pawn mech)
        {
            Hediff wombH = MechBabyValidator.GetAnyWombHediff(mech);
            if (wombH == null) return null;

            string defName;
            if (wombH.def.defName == "MechBaby_WombInstalled_Archotech")
                defName = "MechBaby_ArchotechWombItem";
            else if (wombH.def.defName == "MechBaby_WombInstalled_Bionic")
                defName = "MechBaby_BionicWombItem";
            else
                defName = "MechBaby_ArtificialWombItem";

            ThingDef td = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return td?.GetModExtension<WombTierExtension>();
        }
    }

    // ============================================================
    //  자궁 이식 JobDriver
    //  TargetA = 자궁 아이템, TargetB = 메카
    //  (메카 무기 교체 모드와 동일한 인덱스 컨벤션)
    // ============================================================
    public class JobDriver_InstallWomb : JobDriver
    {
        private const TargetIndex WombInd = TargetIndex.A;
        private const TargetIndex MechInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(WombInd), job, 1, 1, null, errorOnFailed))
                return false;
            if (!pawn.Reserve(job.GetTarget(MechInd), job, 1, 1, null, errorOnFailed))
                return false;
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(WombInd);
            this.FailOnDestroyedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOn(() =>
            {
                if (!(job.GetTarget(MechInd).Thing is Pawn mech)) return true;
                if (mech.Dead) return true;
                if (MechBabyValidator.HasWomb(mech)) return true;
                return false;
            });

            // 1) 자궁까지 이동
            yield return Toils_Goto.GotoThing(WombInd, PathEndMode.ClosestTouch)
                .FailOnForbidden(WombInd);

            // 2) 자궁 픽업 (메카 무기 교체 모드와 동일 옵션)
            yield return Toils_Haul.StartCarryThing(WombInd,
                subtractNumTakenFromJobCount: true, reserve: false);

            // 3) 메카까지 이동
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            // 4) 작업 (WaitWith + 메카 수리 이펙트)
            int workTicks = MechBabyJobUtility.CalculateWorkTicks(pawn);
            Toil work = Toils_General.WaitWith(MechInd, workTicks, true, true, false, MechInd)
                .WithEffect(EffecterDefOf.MechRepairing, MechInd, null)
                .PlaySustainerOrSound(SoundDefOf.RepairMech_Touch, 1f);
            work.activeSkill = (() => SkillDefOf.Medicine);
            yield return work;

            // 5) 결과 적용 (ToilMaker 패턴)
            Toil apply = ToilMaker.MakeToil("InstallWombApply");
            apply.initAction = delegate
            {
                Pawn worker = apply.actor;
                Pawn mech = job.GetTarget(MechInd).Pawn;
                Thing carried = worker.carryTracker.CarriedThing;

                if (mech == null || carried == null)
                {
                    Log.Error("[MechBaby] InstallWomb: 메카 또는 자궁 아이템이 없습니다.");
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                float chance = MechBabyJobUtility.CalculateSuccessChance(worker);
                bool success = Rand.Chance(chance);

                if (success)
                {
                    // 복부에 자궁 Hediff 부착 (Torso 대신)
                    BodyPartRecord abdomen = FindGestationSite(mech);
                    if (abdomen == null)
                    {
                        Log.Error($"[MechBaby] {mech.LabelShort}의 부착 부위를 찾을 수 없습니다.");
                        worker.jobs.EndCurrentJob(JobCondition.Errored);
                        return;
                    }

                    // 티어에 맞는 hediff 부착
                    WombTierExtension wombExt = carried.def.GetModExtension<WombTierExtension>();
                    HediffDef wombHediffDef;
                    switch (wombExt?.tier ?? 1)
                    {
                        case 2:
                            wombHediffDef = DefDatabase<HediffDef>.GetNamed("MechBaby_WombInstalled_Bionic");
                            break;
                        case 3:
                            wombHediffDef = DefDatabase<HediffDef>.GetNamed("MechBaby_WombInstalled_Archotech");
                            break;
                        default:
                            wombHediffDef = MechBabyDefOf.MechBaby_WombInstalled;
                            break;
                    }

                    Hediff wombHediff = HediffMaker.MakeHediff(wombHediffDef, mech, abdomen);
                    mech.health.AddHediff(wombHediff);

                    // 배란 추적기 등록 — 이식 시점부터 첫 주기 시작
                    MapComponent_MechOvulationTracker tracker =
                        mech.Map?.GetComponent<MapComponent_MechOvulationTracker>();
                    tracker?.RegisterFreshInstall(mech);

                    // 자궁 아이템 소비
                    if (carried.stackCount > 1) carried.SplitOff(1).Destroy();
                    else
                    {
                        worker.carryTracker.innerContainer.Remove(carried);
                        carried.Destroy();
                    }

                    worker.skills?.Learn(SkillDefOf.Intellectual, 200f);
                    Messages.Message(
                        "MechBaby_WombInstalledMessage".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    // 실패: 자궁 떨어뜨림
                    worker.carryTracker.TryDropCarriedThing(worker.Position, ThingPlaceMode.Near, out _);
                    worker.skills?.Learn(SkillDefOf.Intellectual, 50f);
                    Messages.Message(
                        "MechBaby_WombInstallFailed".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.NeutralEvent);
                }
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }

        public static BodyPartRecord FindTorsoPart(Pawn pawn)
        {
            foreach (BodyPartRecord p in pawn.RaceProps.body.AllParts)
            {
                if (p.def == BodyPartDefOf.Torso) return p;
                if (p.def.defName == "MechanicalThorax") return p;
                if (p.def.defName == "MechanicalThoraxCanManipulate") return p;
            }
            return pawn.RaceProps.body.corePart;
        }

        // 자궁 장착/임신 부위: 복부(패치로 추가됨) 우선, 없으면 몸통으로 폴백.
        // 몸통 폴백은 corePart까지 떨어지므로 어떤 메카 바디(DMS 등 미패치 포함)에서도
        // 항상 유효한 부위를 반환 → 바디 패치 없이도 자궁/임신이 작동.
        public static BodyPartRecord FindGestationSite(Pawn pawn)
        {
            return FindAbdomenPart(pawn) ?? FindTorsoPart(pawn);
        }

        // 복부 부위 찾기 (패치로 추가됨)
        // 복부 부위 5종 (Small/Medium/Default/Large/Huge) 중 어느 것이라도 찾음
        public static BodyPartRecord FindAbdomenPart(Pawn pawn)
        {
            if (pawn?.RaceProps?.body == null) return null;
            string[] defNames = {
                "MechBaby_Abdomen",          // Default (150)
                "MechBaby_Abdomen_Small",    // 80
                "MechBaby_Abdomen_Medium",   // 120
                "MechBaby_Abdomen_Large",    // 200
                "MechBaby_Abdomen_Huge",     // 280
            };
            foreach (string name in defNames)
            {
                BodyPartDef def = DefDatabase<BodyPartDef>.GetNamedSilentFail(name);
                if (def == null) continue;
                BodyPartRecord found = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.def == def);
                if (found != null) return found;
            }
            return null;
        }
    }

    // ============================================================
    //  자궁 적출 JobDriver
    //  TargetA = 메카 (아이템 없음, 그래서 A가 메카)
    // ============================================================
    public class JobDriver_RemoveWomb : JobDriver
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
                if (!MechBabyValidator.HasWomb(mech)) return true;
                return false;
            });

            // 1) 메카까지 이동
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            // 2) 작업
            int workTicks = MechBabyJobUtility.CalculateWorkTicks(pawn);
            Toil work = Toils_General.WaitWith(MechInd, workTicks, true, true, false, MechInd)
                .WithEffect(EffecterDefOf.MechRepairing, MechInd, null)
                .PlaySustainerOrSound(SoundDefOf.RepairMech_Touch, 1f);
            work.activeSkill = (() => SkillDefOf.Intellectual);
            yield return work;

            // 3) 결과 적용
            Toil apply = ToilMaker.MakeToil("RemoveWombApply");
            apply.initAction = delegate
            {
                Pawn worker = apply.actor;
                Pawn mech = job.GetTarget(MechInd).Pawn;

                if (mech == null)
                {
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                float chance = MechBabyJobUtility.CalculateSuccessChance(worker);
                bool success = Rand.Chance(chance);

                if (success)
                {
                    // 적출 전: 자궁 hediff def로 티어 식별
                    Hediff wombH = MechBabyValidator.GetAnyWombHediff(mech);
                    string wombDefName = "MechBaby_ArtificialWombItem"; // 기본: T1
                    if (wombH != null)
                    {
                        if (wombH.def.defName == "MechBaby_WombInstalled_Archotech")
                            wombDefName = "MechBaby_ArchotechWombItem";
                        else if (wombH.def.defName == "MechBaby_WombInstalled_Bionic")
                            wombDefName = "MechBaby_BionicWombItem";
                    }

                    // 자궁 관련 Hediff 모두 제거 (3종 자궁 + 배란 + 임신 + 출산준비)
                    HediffDef t1 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled");
                    HediffDef t2 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Bionic");
                    HediffDef t3 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Archotech");
                    HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
                    List<Hediff> toRemove = mech.health.hediffSet.hediffs
                        .Where(h => h.def == t1 || h.def == t2 || h.def == t3
                            || h.def == MechBabyDefOf.MechBaby_Ovulation
                            || h.def == MechBabyDefOf.MechBaby_Gestation
                            || h.def == readyDef)
                        .ToList();
                    foreach (Hediff h in toRemove)
                        mech.health.RemoveHediff(h);

                    // 배란 추적기 리셋 — 재이식 시 즉시 배란 안 하게
                    MapComponent_MechOvulationTracker tracker =
                        mech.Map?.GetComponent<MapComponent_MechOvulationTracker>();
                    tracker?.ForgetMech(mech);

                    // 같은 티어 자궁 아이템 드롭
                    ThingDef wombDef = DefDatabase<ThingDef>.GetNamedSilentFail(wombDefName)
                        ?? MechBabyDefOf.MechBaby_ArtificialWombItem;
                    Thing wombItem = ThingMaker.MakeThing(wombDef);
                    GenPlace.TryPlaceThing(wombItem, mech.Position, mech.Map, ThingPlaceMode.Near);

                    worker.skills?.Learn(SkillDefOf.Intellectual, 150f);
                    Messages.Message(
                        "MechBaby_WombRemovedMessage".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    worker.skills?.Learn(SkillDefOf.Intellectual, 50f);
                    Messages.Message(
                        "MechBaby_WombRemoveFailed".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.NeutralEvent);
                }
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }

    // ============================================================
    //  정자 주입 JobDriver
    //  TargetA = 정자 아이템, TargetB = 메카
    // ============================================================
    public class JobDriver_InjectSperm : JobDriver
    {
        private const TargetIndex SpermInd = TargetIndex.A;
        private const TargetIndex MechInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(SpermInd), job, 1, 1, null, errorOnFailed))
                return false;
            if (!pawn.Reserve(job.GetTarget(MechInd), job, 1, 1, null, errorOnFailed))
                return false;
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(SpermInd);
            this.FailOnDestroyedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOn(() =>
            {
                if (!(job.GetTarget(MechInd).Thing is Pawn mech)) return true;
                if (mech.Dead) return true;
                if (!MechBabyValidator.HasWomb(mech)) return true;
                if (!MechBabyValidator.IsOvulating(mech)) return true;
                if (MechBabyValidator.IsPregnant(mech)) return true;
                return false;
            });

            yield return Toils_Goto.GotoThing(SpermInd, PathEndMode.ClosestTouch)
                .FailOnForbidden(SpermInd);

            yield return Toils_Haul.StartCarryThing(SpermInd,
                subtractNumTakenFromJobCount: true, reserve: false);

            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            // 메카가 작업 중 다른 잡 받지 못하게 잡 정지
            Toil stopMech = ToilMaker.MakeToil("StopMechForSperm");
            stopMech.initAction = delegate
            {
                Pawn m = (Pawn)job.GetTarget(MechInd).Thing;
                m.jobs.StopAll();
            };
            stopMech.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return stopMech;

            int workTicks = MechBabyJobUtility.CalculateWorkTicks(pawn);
            Toil work = Toils_General.WaitWith(MechInd, workTicks, true, true, false, MechInd)
                .WithEffect(EffecterDefOf.MechRepairing, MechInd, null)
                .PlaySustainerOrSound(SoundDefOf.RepairMech_Touch, 1f);
            work.activeSkill = (() => SkillDefOf.Medicine);
            // 작업 중 메카가 잡 받으면 또 정지
            yield return work;

            Toil apply = ToilMaker.MakeToil("InjectSpermApply");
            apply.initAction = delegate
            {
                Pawn worker = apply.actor;
                Pawn mech = job.GetTarget(MechInd).Pawn;
                Thing carried = worker.carryTracker.CarriedThing;

                if (mech == null || carried == null)
                {
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                float chance = MechBabyJobUtility.CalculateSuccessChance(worker);
                bool success = Rand.Chance(chance);

                if (success)
                {
                    HumanSperm sperm = carried as HumanSperm;
                    Pawn father = sperm?.sourcePawn ?? worker;

                    BodyPartRecord abdomen = JobDriver_InstallWomb.FindAbdomenPart(mech);
                    Hediff_MechGestation hediff = (Hediff_MechGestation)HediffMaker.MakeHediff(
                        MechBabyDefOf.MechBaby_Gestation, mech, abdomen);
                    hediff.SetFather(father);
                    hediff.SetWombTier(MechBabyJobUtility.GetWombTierExtension(mech));
                    mech.health.AddHediff(hediff);

                    Hediff ovu = mech.health.hediffSet.GetFirstHediffOfDef(
                        MechBabyDefOf.MechBaby_Ovulation);
                    if (ovu != null) mech.health.RemoveHediff(ovu);

                    if (carried.stackCount > 1) carried.SplitOff(1).Destroy();
                    else
                    {
                        worker.carryTracker.innerContainer.Remove(carried);
                        carried.Destroy();
                    }

                    worker.skills?.Learn(SkillDefOf.Intellectual, 200f);
                    Messages.Message(
                        "MechBaby_SpermInjected".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    worker.carryTracker.TryDropCarriedThing(worker.Position, ThingPlaceMode.Near, out _);
                    worker.skills?.Learn(SkillDefOf.Intellectual, 50f);
                    Messages.Message(
                        "MechBaby_SpermInjectFailed".Translate(mech.LabelShort),
                        mech, MessageTypeDefOf.NeutralEvent);
                }

                // 메카 잡 해제 — 자동으로 새 작업/충전으로 복귀
                mech.jobs.EndCurrentJob(JobCondition.InterruptForced);
                mech.jobs.CheckForJobOverride();
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
    // ============================================================
    //  바닐라 배아 이식 JobDriver
    //  TargetA = HumanEmbryo, TargetB = 메카
    // ============================================================
    public class JobDriver_ImplantEmbryo : JobDriver
    {
        private const TargetIndex EmbryoInd = TargetIndex.A;
        private const TargetIndex MechInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(EmbryoInd), job, 1, 1, null, errorOnFailed))
                return false;
            if (!pawn.Reserve(job.GetTarget(MechInd), job, 1, 1, null, errorOnFailed))
                return false;
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(EmbryoInd);
            this.FailOnDestroyedNullOrForbidden(MechInd);
            this.FailOnDespawnedNullOrForbidden(MechInd);
            this.FailOn(() =>
            {
                if (!(job.GetTarget(MechInd).Thing is Pawn mech)) return true;
                if (mech.Dead) return true;
                if (!MechBabyValidator.HasWomb(mech)) return true;
                if (MechBabyValidator.IsPregnant(mech)) return true;
                return false;
            });

            yield return Toils_Goto.GotoThing(EmbryoInd, PathEndMode.ClosestTouch)
                .FailOnForbidden(EmbryoInd);

            yield return Toils_Haul.StartCarryThing(EmbryoInd,
                subtractNumTakenFromJobCount: true, reserve: false);

            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            Toil stopMech = ToilMaker.MakeToil("StopMechForEmbryo");
            stopMech.initAction = delegate
            {
                Pawn m = (Pawn)job.GetTarget(MechInd).Thing;
                m.jobs.StopAll();
            };
            stopMech.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return stopMech;

            int workTicks = MechBabyJobUtility.CalculateWorkTicks(pawn);
            Toil work = Toils_General.WaitWith(MechInd, workTicks, true, true, false, MechInd)
                .WithEffect(EffecterDefOf.MechRepairing, MechInd, null)
                .PlaySustainerOrSound(SoundDefOf.RepairMech_Touch, 1f);
            work.activeSkill = (() => SkillDefOf.Medicine);
            yield return work;

            Toil apply = ToilMaker.MakeToil("ImplantEmbryoApply");
            apply.initAction = delegate
            {
                Pawn worker = apply.actor;
                Pawn mech = job.GetTarget(MechInd).Pawn;
                Thing carried = worker.carryTracker.CarriedThing;
                HumanEmbryo embryo = carried as HumanEmbryo;

                if (mech == null || embryo == null)
                {
                    worker.jobs.EndCurrentJob(JobCondition.Errored);
                    return;
                }

                if (embryo.Mother == null || embryo.Father == null)
                {
                    Messages.Message("MechBaby_InvalidEmbryo".Translate(), mech, MessageTypeDefOf.RejectInput);
                    worker.carryTracker.TryDropCarriedThing(worker.Position, ThingPlaceMode.Near, out _);
                    worker.jobs.EndCurrentJob(JobCondition.Incompletable);
                    return;
                }

                float chance = MechBabyJobUtility.CalculateSuccessChance(worker);
                bool success = Rand.Chance(chance);

                if (success)
                {
                    BodyPartRecord abdomen = JobDriver_InstallWomb.FindAbdomenPart(mech);
                    Hediff_MechGestation hediff = (Hediff_MechGestation)HediffMaker.MakeHediff(
                        MechBabyDefOf.MechBaby_Gestation, mech, abdomen);
                    hediff.SetParentsFromEmbryo(embryo);
                    hediff.SetWombTier(MechBabyJobUtility.GetWombTierExtension(mech));
                    mech.health.AddHediff(hediff);

                    if (carried.stackCount > 1) carried.SplitOff(1).Destroy();
                    else
                    {
                        worker.carryTracker.innerContainer.Remove(carried);
                        carried.Destroy();
                    }

                    worker.skills?.Learn(SkillDefOf.Intellectual, 200f);
                    Messages.Message("MechBaby_EmbryoImplanted".Translate(mech.LabelShort), mech, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    worker.carryTracker.TryDropCarriedThing(worker.Position, ThingPlaceMode.Near, out _);
                    worker.skills?.Learn(SkillDefOf.Intellectual, 50f);
                    Messages.Message("MechBaby_EmbryoImplantFailed".Translate(mech.LabelShort), mech, MessageTypeDefOf.NeutralEvent);
                }

                mech.jobs.EndCurrentJob(JobCondition.InterruptForced);
                mech.jobs.CheckForJobOverride();
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
