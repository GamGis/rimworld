using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    // ========================================================================
    // 아니마 — 재창조 (Recreation) 투사체
    // ========================================================================
    //
    // 단일 대상 초고관통 마법. 피격 시 ArmorCrack 강화판 부여.
    // 원작: "모든 물질을 원자 단위로 재배열" → 방어력 무시.
    // ========================================================================
    public class CC_Projectile_AnimaRecreation : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Thing instigator = base.launcher;
            base.Impact(hitThing, blockedByShield);

            if (hitThing is Pawn target && !target.Dead)
            {
                // 강화 ArmorCrack: -20%, 8초
                HediffDef crackDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_ArmorCrack_Strong");
                if (crackDef != null)
                {
                    Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(crackDef);
                    if (existing == null)
                        target.health.AddHediff(crackDef);
                    else
                        existing.Severity = crackDef.initialSeverity;
                }
            }
        }
    }

    // ========================================================================
    // 븜돌이 — 원소탄 (Elemental Bolt) 투사체
    // ========================================================================
    //
    // 50% 확률 화상 / 50% 냉기 둔화.
    // 원작 여마법사 엘레멘탈마스터의 4원소 중 화/빙.
    // ========================================================================
    public class CC_Projectile_ElementalBolt : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Thing instigator = base.launcher;
            base.Impact(hitThing, blockedByShield);

            if (hitThing is Pawn target && !target.Dead)
            {
                if (Rand.Value < 0.5f)
                {
                    // 화염: FireBurn Hediff (바닐라)
                    target.TryAttachFire(0.25f, instigator);
                }
                else
                {
                    // 냉기: 둔화 Hediff
                    HediffDef slowDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_FrostSlow");
                    if (slowDef != null)
                    {
                        Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(slowDef);
                        if (existing == null)
                            target.health.AddHediff(slowDef);
                        else
                            existing.Severity = slowDef.initialSeverity;
                    }
                }
            }
        }
    }

    // ========================================================================
    // 븜돌이 — 원소 폭풍 (Elemental Storm) DamageWorker
    // ========================================================================
    //
    // 범위 폭발 + 화염 + Daze 디버프.
    // Projectile_Explosive 가 이 DamageWorker로 폭발 생성.
    // ========================================================================
    public class DamageWorker_ElementalStorm : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);

            if (!(victim is Pawn pawn) || pawn.Dead) return result;

            // 화상 + Daze
            pawn.TryAttachFire(0.2f, dinfo.Instigator);

            HediffDef dazeDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_Daze");
            if (dazeDef != null)
            {
                Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(dazeDef);
                if (existing == null)
                    pawn.health.AddHediff(dazeDef);
                else
                    existing.Severity = dazeDef.initialSeverity;
            }

            return result;
        }
    }

    // ========================================================================
    // 도로롱 — 낙인 사격 (Dorothy Mark) 투사체
    // ========================================================================
    //
    // 피격 시 낙인 Hediff 부여: 받는 데미지 25% 증가.
    // 원작 도로시의 "낙인 부여 → 누적 데미지 분배" 단순화.
    // ========================================================================
    public class CC_Projectile_DorothyMark : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            base.Impact(hitThing, blockedByShield);

            if (hitThing is Pawn target && !target.Dead)
            {
                HediffDef markDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_DorothyMark");
                if (markDef != null)
                {
                    Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(markDef);
                    if (existing == null)
                        target.health.AddHediff(markDef);
                    else
                        existing.Severity = markDef.initialSeverity;
                }
            }
        }
    }

    // ========================================================================
    // 꾸까 — 심판의 끝 (Judgment End) DamageWorker
    // ========================================================================
    //
    // 범위 폭발 + 기절 3초.
    // 원작 관리자의 "심판의 끝 넉다운" 재현.
    // ========================================================================
    public class DamageWorker_JudgmentEnd : DamageWorker_AddInjury
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);

            if (!(victim is Pawn pawn) || pawn.Dead) return result;

            if (pawn.stances?.stunner != null)
            {
                pawn.stances.stunner.StunFor(240, dinfo.Instigator); // 4초
            }

            return result;
        }
    }
}
