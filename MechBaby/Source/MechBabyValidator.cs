using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace MechBaby
{
    public static class MechBabyValidator
    {
        // 호환 메카노이드인지?
        public static bool IsValidMech(Pawn pawn)
        {
            if (pawn == null) return false;
            if (!pawn.RaceProps.IsMechanoid) return false;
            if (pawn.Faction != Faction.OfPlayer) return false;
            return pawn.def.HasModExtension<CompProperties_CanGestate>();
        }

        // 인공 자궁 연구가 완료되었는지?
        public static bool IsWombResearchDone()
        {
            ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                "MechBaby_ArtificialWombResearch");
            if (research == null) return true; // 연구 def 없으면 제한 없음
            return research.IsFinished;
        }

        // ============================================================
        //  메카가 휴면(수술 가능) 상태인지?
        //
        //  [버그 픽스] 핵심은 (C) — 바닐라 Need_MechEnergy.IsSelfShutdown 을 그대로 사용.
        //  게임 내부 정의:
        //      IsSelfShutdown => pawn.CurJobDef == JobDefOf.SelfShutdown
        //                        && pawn.GetPosture().Laying();
        //  → 명령에 의한 자체종료 / 저전력 자체종료를 "둘 다" 포착한다.
        //
        //  이전 버전이 막혔던 이유:
        //   - HediffDefOf.SelfShutdown 은 '저전력' 셧다운일 때만 부여됨(CurLevel<=0).
        //     유저가 풀충전 상태에서 명령으로 자체종료시키면 그 hediff 가 안 생겨
        //     hediff 후보 체크를 통과 못 했다.
        //   - CompCanBeDormant.Awake 는 플레이어 메카(클러스터 도먼트 미사용)에선 항상 awake.
        //   - IsCharging() 은 '충전 중'만 잡음(충전 끝나 주차된 셧다운은 놓침).
        //  Need_MechEnergy.IsSelfShutdown 이 게임이 쓰는 정답이라 이걸로 통일.
        // ============================================================
        public static bool IsDormant(Pawn mech)
        {
            if (mech == null) return false;

            // (A) 다운 = 확실한 정지 (에너지 고갈로 쓰러진 메카 포함)
            if (mech.Downed) return true;

            // (B) 클러스터형 도먼트 (야생/고대 메카, Milian 등 CompCanBeDormant 보유 메카)
            CompCanBeDormant dormantComp = mech.GetComp<CompCanBeDormant>();
            if (dormantComp != null && !dormantComp.Awake) return true;

            // (C) 플레이어 메카 self-shutdown — 바닐라 판정 그대로 (명령/저전력 모두 포함)
            Need_MechEnergy energy = mech.needs?.TryGetNeed<Need_MechEnergy>();
            if (energy != null && energy.IsSelfShutdown) return true;

            // (D) 충전기에서 충전 '중'
            // WVC Work Modes의 작업 및 충전도 바닐라 MechCharge 잡을 발행한다.
            // 충전기 연결 필드가 채워지기 전 짧은 구간에는 IsCharging()만으로는 놓치므로
            // 현재 잡도 함께 본다. 이식 명령이 시작되면 충전 잡은 정상적으로 중단된다.
            if (mech.CurJobDef == JobDefOf.MechCharge) return true;
            try { if (mech.IsCharging()) return true; }
            catch { }

            // ML keeps currentCharger unset to preserve the lying posture. Accept only its
            // actual powered-bed resting phase, not the walk toward the assigned bed.
            if (IsRestingInMechLoversChargingBed(mech)) return true;

            // (E) self-shutdown 계열 hediff (저전력 셧다운 시 HediffDefOf.SelfShutdown 부여됨;
            //     (C)로 대부분 커버되지만 모드/버전 변형 대비 안전망)
            string[] hediffCandidates = new[]
            {
                "SelfShutdown", "MechSelfShutdown",
                "MechanoidShutdown", "MechRecharging"
            };
            foreach (string name in hediffCandidates)
            {
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
                if (def != null && mech.health.hediffSet.HasHediff(def)) return true;
            }

            // (F) 외부 모드(WVC - Work Modes 등)의 휴면/셧다운 감지 (리플렉션, 해당 모드 없으면 무해)
            if (IsDormantByModCompat(mech)) return true;

            return false;
        }

        private static bool IsRestingInMechLoversChargingBed(Pawn mech)
        {
            JobDef chargingJob = DefDatabase<JobDef>.GetNamedSilentFail("MechLovers_MechChargeInBed");
            if (chargingJob == null || mech.CurJobDef != chargingJob || !mech.Spawned)
                return false;
            Building_Bed bed = mech.CurJob?.targetA.Thing as Building_Bed;
            return bed != null && bed.Spawned && bed.Map == mech.Map
                && mech.GetPosture().InBed() && mech.CurrentBed() == bed
                && bed.GetComp<CompPowerTrader>()?.PowerOn == true;
        }

        // WVC 등은 자체 CompDormantMode(IsSelfShutdown 속성) / 셧다운 잡으로 메카를 재운다.
        // 하드 참조 없이 리플렉션으로 감지 → 해당 모드 미설치 시 자동으로 false.
        private static bool IsDormantByModCompat(Pawn mech)
        {
            // 1) 컴포넌트 중 bool IsSelfShutdown / Dormant 속성이 true인 것
            List<ThingComp> comps = mech.AllComps;
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++)
                {
                    if (PropTrue(comps[i], "IsSelfShutdown")) return true;
                    if (PropTrue(comps[i], "InShutdownMode")) return true;
                }
            }

            // 2) 현재 잡이 셧다운/수면/도먼트 계열이면 휴면으로 간주
            string jobName = mech.CurJobDef?.defName?.ToLowerInvariant();
            if (jobName != null &&
                (jobName.Contains("shutdown") || jobName.Contains("sleeping") || jobName.Contains("dormant")))
                return true;

            return false;
        }

        private static bool PropTrue(object obj, string propName)
        {
            if (obj == null) return false;
            PropertyInfo p = obj.GetType().GetProperty(
                propName, BindingFlags.Public | BindingFlags.Instance);
            if (p == null || p.PropertyType != typeof(bool)) return false;
            try { return (bool)p.GetValue(obj); }
            catch { return false; }
        }

        // 자궁 hediff 3종 중 어느 것이든 (T1/T2/T3)
        public static Hediff GetAnyWombHediff(Pawn mech)
        {
            if (mech?.health?.hediffSet == null) return null;
            HediffDef t1 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled");
            HediffDef t2 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Bionic");
            HediffDef t3 = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_WombInstalled_Archotech");
            foreach (Hediff h in mech.health.hediffSet.hediffs)
            {
                if (h.def == t1 || h.def == t2 || h.def == t3) return h;
            }
            return null;
        }

        public static bool HasWomb(Pawn mech)
            => GetAnyWombHediff(mech) != null;

        public static bool IsOvulating(Pawn mech)
            => mech?.health?.hediffSet?.HasHediff(MechBabyDefOf.MechBaby_Ovulation) == true;

        // 지금 임신할 수 있는 상태인가.
        //
        // 배란 주기를 켰다면 배란 창이 열려 있어야 하고, 껐다면 언제나 가능하다.
        // 임신 가능 여부를 묻는 자리는 전부 이것을 써야 한다.
        // `IsOvulating` 은 배란 hediff 가 실제로 붙어 있는지만 답하는 그대로의 질문으로 남긴다.
        //
        // 이것을 따로 두지 않고 판정부만 고치면, 배란을 꺼도 우클릭 메뉴가 뜨지 않거나
        // 정자 주입 잡이 시작하자마자 실패한다. 게이트가 세 곳에 흩어져 있기 때문이다.
        public static bool FertileNow(Pawn mech)
            => !MechBabyMod.OvulationCycleOn || IsOvulating(mech);

        public static bool IsPregnant(Pawn mech)
        {
            if (mech?.health?.hediffSet == null) return false;
            if (mech.health.hediffSet.HasHediff(MechBabyDefOf.MechBaby_Gestation)) return true;
            HediffDef readyDef = DefDatabase<HediffDef>.GetNamedSilentFail("MechBaby_ReadyToBirth");
            if (readyDef != null && mech.health.hediffSet.HasHediff(readyDef)) return true;
            return false;
        }

        // 자궁 아이템이 유효한지? (모든 티어)
        public static bool IsValidWombItem(Thing thing)
        {
            if (thing == null || thing.Destroyed) return false;
            return thing.def.HasModExtension<WombTierExtension>();
        }

        // 정자 아이템이 유효한지?
        public static bool IsValidSpermItem(Thing thing)
            => thing != null && !thing.Destroyed
                && thing.def == MechBabyDefOf.MechBaby_HumanSperm;
        // 부모가 한 명이라도 기록돼 있으면 받는다. 바닐라 Mother/Father 는 출처 폰을 성별로
        // 골라내므로, 클론 모드(Biotech Cloning 등)가 기증자 한 명만 넣은 배아는 한쪽이 null 이다.
        // 둘 다 요구하면 그런 배아를 이식할 수 없다(창작마당 제보). 출산 쪽은 한쪽 부모만으로도 동작한다.
        public static bool IsValidEmbryoItem(Thing thing)
            => thing is HumanEmbryo embryo
                && !embryo.Destroyed
                && (embryo.Mother != null || embryo.Father != null);
    }
}
