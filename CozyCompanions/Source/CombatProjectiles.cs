using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    // ========================================================================
    // 캬루 — 썬더 볼트 (Thunder Bolt) 커스텀 투사체
    // ========================================================================
    //
    // 메인 타격: 단일 대상 마법(중) 데미지
    // 스플래시: 주변 1.5칸 마법(소) 데미지
    // 디버프:   메인 대상에 ArmorCrack (방어력 감소 5초)
    //
    // VEF 의존성 없음 — 바닐라 Bullet 상속. MVCF가 verb를 활성화할 뿐.
    // ========================================================================
    // 버터: 새총 짱돌 — 명중 시 45% 확률 1초 기절
    public class CC_Projectile_ButterRock : Bullet
    {
        private const int StunTicks = 120;      // 1초
        private const float StunChance = 1.0f;

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Thing instigator = base.launcher;
            base.Impact(hitThing, blockedByShield);
            if (blockedByShield) return;

            if (hitThing is Pawn pawn && !pawn.Dead
                && pawn.stances?.stunner != null && Rand.Value <= StunChance)
            {
                pawn.stances.stunner.StunFor(StunTicks, instigator);
            }
        }
    }

    public class CC_Projectile_ThunderBolt : Bullet
    {
        // 스플래시 설정 (XML화 가능하지만 우선 하드코딩)
        private const float SplashRadius = 1.5f;
        private const int SplashDamage = 8;
        private const float SplashArmorPen = 0.2f;

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            // ── Impact 전에 캐싱 (base.Impact에서 Destroy 호출됨) ──
            Map map = base.Map;
            IntVec3 pos = base.Position;
            Thing instigator = base.launcher;

            // ── 메인 타격 (Bullet 기본 처리) ──
            base.Impact(hitThing, blockedByShield);

            // ── 메인 대상 디버프: ArmorCrack ──
            if (hitThing is Pawn targetPawn && !targetPawn.Dead)
            {
                HediffDef crackDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_ArmorCrack");
                if (crackDef != null)
                {
                    Hediff existing = targetPawn.health.hediffSet.GetFirstHediffOfDef(crackDef);
                    if (existing == null)
                        targetPawn.health.AddHediff(crackDef);
                    else
                        existing.Severity = crackDef.initialSeverity; // 갱신
                }
            }

            // ── 스플래시 데미지 (메인 대상 제외) ──
            if (map == null) return;

            IEnumerable<Thing> things = GenRadial.RadialDistinctThingsAround(pos, map, SplashRadius, true);
            foreach (Thing t in things)
            {
                if (t == hitThing) continue; // 메인 대상은 이미 맞았음
                if (!(t is Pawn splashPawn)) continue;
                if (splashPawn.Dead) continue;

                // 아군 피해 방지: launcher와 같은 팩션이면 스킵
                if (instigator != null && splashPawn.Faction != null
                    && !splashPawn.HostileTo(instigator))
                    continue;

                DamageInfo splashDinfo = new DamageInfo(
                    DamageDefOf.Bomb,
                    SplashDamage,
                    SplashArmorPen,
                    -1f,
                    instigator
                );
                splashPawn.TakeDamage(splashDinfo);
            }
        }
    }

    // ========================================================================
    // 캬루 — 그림 버스트 (Grim Burst) DamageWorker
    // ========================================================================
    //
    // Projectile_Explosive가 폭발을 생성 → 폭발 범위 내 각 대상에 이 Worker 적용.
    // 효과: 기본 데미지 + 기절(1.5초) + Daze 디버프(이속/명중 감소 3~4초)
    //
    // 원작 UB "그림 버스트: 적 전체 마법(대) + 패닉" 의 림월드 번역.
    // ========================================================================
    public class DamageWorker_GrimBurst : DamageWorker_AddInjury
    {
        private const int StunTicks = 90; // 1.5초 (60 ticks = 1초)

        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);

            if (!(victim is Pawn pawn) || pawn.Dead) return result;

            // ── 패닉 (Panic) — 원작 그림버스트 콘셉 ──
            bool panicked = false;
            if (pawn.RaceProps.Humanlike && pawn.mindState?.mentalStateHandler != null && !pawn.InMentalState)
            {
                panicked = pawn.mindState.mentalStateHandler.TryStartMentalState(
                    MentalStateDefOf.PanicFlee, "그림 버스트", forceWake: true, causedByMood: false);
            }
            // 패닉 불가(메카/동물 등) → 기절로 대체
            if (!panicked && pawn.stances?.stunner != null)
            {
                pawn.stances.stunner.StunFor(StunTicks, dinfo.Instigator);
            }

            // ── Daze 디버프 ──
            HediffDef dazeDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_Daze");
            if (dazeDef != null)
            {
                Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(dazeDef);
                if (existing == null)
                    pawn.health.AddHediff(dazeDef);
                else
                    existing.Severity = dazeDef.initialSeverity; // 갱신
            }

            return result;
        }
    }
}
