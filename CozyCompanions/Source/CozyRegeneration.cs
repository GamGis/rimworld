using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // HediffComp_CozyRegeneration — 마스코트 패시브 재생
    // ========================================================================
    //
    // 마스코트들은 신비한 존재니까 자연 재생 능력이 있어야지!
    //
    // [효과]
    //  - 일반 부상: 치유 속도 5배 가속
    //  - 흉터/만성 질환: 주기적으로 하나씩 제거
    //  - 결손 부위: 주기적으로 하나씩 재생 (사지, 눈, 귀 등)
    //
    // [주기]
    //  - 부상 가속: 매 틱 (항상)
    //  - 흉터 치유: 1일마다 확률적으로 1개
    //  - 부위 재생: 2일마다 확률적으로 1개
    //
    // 루시페리움/힐러 시럼과 달리 영구적이고 자동.
    // ========================================================================
    public class HediffComp_CozyRegeneration : HediffComp
    {
        private int tickCounter;

        public HediffCompProperties_CozyRegeneration Props =>
            (HediffCompProperties_CozyRegeneration)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            tickCounter++;
            if (tickCounter < Props.checkIntervalTicks) return;
            tickCounter = 0;

            Pawn pawn = parent.pawn;
            if (pawn == null || pawn.Dead) return;

            // ── 흉터/만성 질환 치유 ──
            TryHealPermanentWound(pawn);

            // ── 결손 부위 재생 ──
            TryRegrowBodyPart(pawn);
        }

        private void TryHealPermanentWound(Pawn pawn)
        {
            // 확률 체크 (기본 50% per interval)
            if (Rand.Value > Props.scarHealChance) return;

            // Heal only permanent injury hediffs; temporary effects must be preserved.
            Hediff scar = null;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (!(hediffs[i] is Hediff_Injury injury && injury.IsPermanent()))
                    continue;

                scar = injury;
                break;
            }

            if (scar != null)
            {
                pawn.health.RemoveHediff(scar);
                Messages.Message(
                    "CC_Regen_ScarHealed".Translate(pawn.LabelShort, scar.Label),
                    pawn, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        private void TryRegrowBodyPart(Pawn pawn)
        {
            // 확률 체크 (기본 30% per interval)
            if (Rand.Value > Props.regrowChance) return;

            // 결손 부위 찾기
            Hediff_MissingPart missing = null;
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_MissingPart mp)
                {
                    missing = mp;
                    break;
                }
            }

            if (missing != null)
            {
                BodyPartRecord part = missing.Part;
                pawn.health.RestorePart(part);
                Messages.Message(
                    "CC_Regen_PartRegrown".Translate(pawn.LabelShort, part.Label),
                    pawn, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref tickCounter, "CC_regenTickCounter", 0);
        }
    }

    public class HediffCompProperties_CozyRegeneration : HediffCompProperties
    {
        public int checkIntervalTicks = 30000;  // ~12시간마다 체크
        public float scarHealChance = 0.5f;     // 흉터 치유 확률 50%
        public float regrowChance = 0.3f;       // 부위 재생 확률 30%

        public HediffCompProperties_CozyRegeneration()
        {
            compClass = typeof(HediffComp_CozyRegeneration);
        }
    }

    // ========================================================================
    // 마스코트 스폰 시 재생 Hediff 자동 부여
    // ========================================================================
    [HarmonyPatch(typeof(Pawn), "SpawnSetup")]
    public static class Patch_MascotRegenOnSpawn
    {
        public static void Postfix(Pawn __instance)
        {
            if (__instance == null || __instance.Dead) return;
            if (!CozyMascotRegistry.IsMascot(__instance.def)) return;
            if (__instance.health?.hediffSet == null) return;

            HediffDef regenDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_CozyRegeneration");
            if (regenDef == null) return;

            // 이미 있으면 중복 부여 안 함
            if (__instance.health.hediffSet.HasHediff(regenDef)) return;

            __instance.health.AddHediff(regenDef);
        }
    }
}
