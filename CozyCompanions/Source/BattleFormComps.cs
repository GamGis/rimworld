using System.Collections.Generic;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // HediffComp_PlagueSpread — 지에엥 (디레지에) 전용
    // ========================================================================
    //
    // 흑사병 전파: 이 Hediff를 가진 적 주변 2칸의 다른 적에게
    // 60틱마다 독(CC_Hediff_Plague_Poison) 전파.
    // 원작 "검은 질병이 바람을 타고 퍼진다" 재현.
    // ========================================================================
    public class HediffComp_PlagueSpread : HediffComp
    {
        private int tickCounter;

        public HediffCompProperties_PlagueSpread Props =>
            (HediffCompProperties_PlagueSpread)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            tickCounter++;
            if (tickCounter < Props.spreadIntervalTicks) return;
            tickCounter = 0;

            Pawn victim = parent.pawn;
            if (victim == null || victim.Dead || victim.Map == null) return;

            HediffDef poisonDef = DefDatabase<HediffDef>.GetNamedSilentFail(Props.spreadHediffDefName);
            if (poisonDef == null) return;

            // 주변 적에게 독 전파
            IEnumerable<Thing> nearby = GenRadial.RadialDistinctThingsAround(
                victim.Position, victim.Map, Props.spreadRadius, true);

            HediffDef giengiForm = BattleFormDefs.GetBattleFormDef("Giengi");
            HediffDef empowerDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_PlagueEmpowered");

            foreach (Thing t in nearby)
            {
                if (t == victim) continue;
                if (!(t is Pawn target)) continue;
                if (target.Dead) continue;

                // 지에엥(전투 변신): 역병이 디버프가 아니라 버프로 작용 (역병 융화)
                if (giengiForm != null && target.health.hediffSet.HasHediff(giengiForm))
                {
                    if (empowerDef != null)
                    {
                        Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(empowerDef);
                        if (existing == null)
                            target.health.AddHediff(empowerDef);
                        else
                        {
                            // 재노출 시 지속시간 갱신
                            HediffComp_Disappears dis = existing.TryGetComp<HediffComp_Disappears>();
                            if (dis != null) dis.ticksToDisappear = 600;
                        }
                    }
                    continue;
                }

                // 같은 팩션이면 전파 안 함 (아군 보호)
                if (target.Faction == victim.Faction) continue;
                // 이미 독에 걸려 있으면 스킵
                if (target.health.hediffSet.HasHediff(poisonDef)) continue;

                target.health.AddHediff(poisonDef);
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref tickCounter, "CC_plagueTickCounter", 0);
        }
    }

    public class HediffCompProperties_PlagueSpread : HediffCompProperties
    {
        public int spreadIntervalTicks = 60;
        public float spreadRadius = 2f;
        public string spreadHediffDefName = "CC_Hediff_Plague_Poison";

        public HediffCompProperties_PlagueSpread()
        {
            compClass = typeof(HediffComp_PlagueSpread);
        }
    }

    // ========================================================================
    // HediffComp_Shield — 괴렘 (이렘) 전용
    // ========================================================================
    //
    // 10초(600틱)마다 보호막 재생. 보호막은 데미지 흡수 Hediff로 구현.
    // 원작 "물고기 표식 획득 시 보호막 생성" → 주기적 보호막.
    // ========================================================================
    public class HediffComp_Shield : HediffComp
    {
        private int tickCounter;
        private float shieldHP;

        public HediffCompProperties_Shield Props =>
            (HediffCompProperties_Shield)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            tickCounter++;

            // 보호막 재생 주기
            if (tickCounter >= Props.regenIntervalTicks)
            {
                tickCounter = 0;
                shieldHP = Props.shieldAmount;
            }
        }

        // Notify_PawnPostApplyDamage가 HediffComp에는 없으므로
        // 실제 보호막 데미지 흡수는 Harmony 패치로 처리 (아래 참조)
        public float AbsorbDamage(float damage)
        {
            if (shieldHP <= 0) return damage;

            if (damage <= shieldHP)
            {
                shieldHP -= damage;
                return 0f;
            }
            else
            {
                float remaining = damage - shieldHP;
                shieldHP = 0f;
                return remaining;
            }
        }

        public bool HasShield => shieldHP > 0;
        public float CurrentShield => shieldHP;

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref tickCounter, "CC_shieldTickCounter", 0);
            Scribe_Values.Look(ref shieldHP, "CC_shieldHP", 0f);
        }
    }

    public class HediffCompProperties_Shield : HediffCompProperties
    {
        public int regenIntervalTicks = 600; // 10초
        public float shieldAmount = 15f;

        public HediffCompProperties_Shield()
        {
            compClass = typeof(HediffComp_Shield);
        }
    }

    // ========================================================================
    // HediffComp_AllyBuff — 꾸까 (관리자) 전용
    // ========================================================================
    //
    // 주변 8칸 아군에게 버프 Hediff(CC_Hediff_AllyInspire) 부여.
    // 120틱마다 스캔. 버프는 짧은 지속시간(5초)으로 꾸까 근처에 있어야 유지.
    // 원작 "오리지늄 결정 스택 → 아군 강화" 재현.
    // ========================================================================
    public class HediffComp_AllyBuff : HediffComp
    {
        private int tickCounter;

        public HediffCompProperties_AllyBuff Props =>
            (HediffCompProperties_AllyBuff)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            tickCounter++;
            if (tickCounter < Props.scanIntervalTicks) return;
            tickCounter = 0;

            Pawn source = parent.pawn;
            if (source == null || source.Dead || source.Map == null) return;

            HediffDef buffDef = DefDatabase<HediffDef>.GetNamedSilentFail(Props.buffHediffDefName);
            if (buffDef == null) return;

            IEnumerable<Thing> nearby = GenRadial.RadialDistinctThingsAround(
                source.Position, source.Map, Props.buffRadius, true);

            foreach (Thing t in nearby)
            {
                if (t == source) continue;
                if (!(t is Pawn ally)) continue;
                if (ally.Dead) continue;
                // 아군만 버프
                if (ally.HostileTo(source)) continue;

                Hediff existing = ally.health.hediffSet.GetFirstHediffOfDef(buffDef);
                if (existing != null)
                {
                    // 갱신 (severity 리셋 → disappears 타이머 리셋)
                    existing.Severity = buffDef.initialSeverity;
                }
                else
                {
                    ally.health.AddHediff(buffDef);
                }
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref tickCounter, "CC_allyBuffTickCounter", 0);
        }
    }

    public class HediffCompProperties_AllyBuff : HediffCompProperties
    {
        public int scanIntervalTicks = 120; // 2초
        public float buffRadius = 8f;
        public string buffHediffDefName = "CC_Hediff_AllyInspire";

        public HediffCompProperties_AllyBuff()
        {
            compClass = typeof(HediffComp_AllyBuff);
        }
    }

    // ========================================================================
    // HediffComp_StunOnMelee — 괴렘 (이렘) 전용
    // ========================================================================
    //
    // 근접 공격 적중 시 30% 확률로 대상 기절 (1초).
    // 원작 "냥냥펀치 → 속박" 재현.
    //
    // 구현: 매 틱 체크 대신, DamageWorker_StunChance를 쓰거나
    // Harmony 패치로 근접 적중 시 처리. 여기선 Tick 기반 간이 구현.
    // ========================================================================
    // (이 효과는 XML의 DamageWorker로 처리하는 것이 더 깔끔하지만,
    //  근접 공격 데미지를 커스텀 DamageDef로 바꾸지 않고
    //  Hediff가 있을 때만 발동해야 하므로 Harmony 패치로 처리)

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    public static class Patch_ShieldAbsorb
    {
        // 괴렘 보호막 데미지 흡수
        public static bool Prefix(Pawn __instance, ref DamageInfo dinfo)
        {
            if (__instance == null || __instance.Dead) return true;

            // BattleForm Hediff에서 Shield comp 찾기
            HediffDef formDef = BattleFormDefs.GetBattleFormDef(__instance.def.defName);
            if (formDef == null) return true;

            Hediff hediff = __instance.health.hediffSet.GetFirstHediffOfDef(formDef);
            if (hediff == null) return true;

            HediffComp_Shield shield = hediff.TryGetComp<HediffComp_Shield>();
            if (shield == null || !shield.HasShield) return true;

            float remaining = shield.AbsorbDamage(dinfo.Amount);
            if (remaining <= 0)
            {
                // 완전 흡수
                return false;
            }
            dinfo.SetAmount(remaining);
            return true;
        }
    }

    [HarmonyPatch(typeof(Verb_MeleeAttackDamage), "DamageInfosToApply")]
    public static class Patch_BattleFormMeleeEffects
    {
        // 전투 변신 중인 마스코트의 근접 추가 효과
        public static void Postfix(Verb_MeleeAttackDamage __instance,
            ref IEnumerable<DamageInfo> __result, LocalTargetInfo target)
        {
            Pawn attacker = __instance.CasterPawn;
            if (attacker == null) return;

            CompCozyBattleForm comp = attacker.TryGetComp<CompCozyBattleForm>();
            if (comp == null || !comp.inBattleMode) return;

            if (!(target.Thing is Pawn victim) || victim.Dead) return;

            string defName = attacker.def.defName;

            // ── 지에엥: 흑사병 부여 (100%) ──
            if (defName == "Giengi")
            {
                HediffDef plagueDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_BlackPlague");
                if (plagueDef != null && !victim.health.hediffSet.HasHediff(plagueDef))
                {
                    victim.health.AddHediff(plagueDef);
                }
            }

            // ── 괴렘: 기절 (30% 확률) ──
            if (defName == "Irem")
            {
                if (Rand.Value <= 0.4f && victim.stances?.stunner != null)
                {
                    victim.stances.stunner.StunFor(60, attacker); // 1초
                }
            }
        }
    }
}
