using System.Collections.Generic;
using Verse;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 전투 변신 시스템
    // ========================================================================
    //
    // [흐름]
    //  1. 붉은 약 투여 → "각성"(isAwakened)
    //  2. 기즈모 "전투 변신" → BattleForm Hediff(전투 능력 + MVCF verb/tool)
    //                          + 부위 체력 배율 + 전투 외형/크기(개체별)
    //  3. 기즈모 "소집"      → 전투 변신 상태에서만 이동/공격 명령(자체 draft)
    //  4. "전투 해제"        → Hediff 제거 + 15일 쿨다운
    //
    // [설계]
    //  - 소집은 CC 자체 구현(전투 변신 중에만 소집 가능). 캬루/버터는 전투폼이
    //    없으므로 CompCozyCombatStance(전투 태세)로 동일하게 게이팅.
    //    소집 판정은 CozyDraftUtil.IsCozyDrafted 로 통합(배틀폼 + 전투태세).
    //  - 크기: 공유 def 미변형. 시각 크기 = CompCozyAppearance.battleFormDrawSize,
    //    부위 체력 = BattleHealthScale(HealthScale 패치), 전투 스탯 = Hediff statOffsets.
    // ========================================================================

    public static class BattleFormDefs
    {
        private static readonly Dictionary<string, string> formMap = new Dictionary<string, string>
        {
            { "Giengi",   "CC_Hediff_BattleForm_Giengi" },
            { "Yuridori", "CC_Hediff_BattleForm_Yuridori" },
            { "Irem",     "CC_Hediff_BattleForm_Irem" },
            { "Anima",    "CC_Hediff_BattleForm_Anima" },
            { "Beumdori", "CC_Hediff_BattleForm_Beumdori" },
            { "Dororong", "CC_Hediff_BattleForm_Dororong" },
            { "Ggugga",   "CC_Hediff_BattleForm_Ggugga" },
        };

        public static HediffDef GetBattleFormDef(string raceDefName)
        {
            if (formMap.TryGetValue(raceDefName, out string hediffName))
                return DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
            return null;
        }

        public static bool HasBattleForm(string raceDefName) => formMap.ContainsKey(raceDefName);
    }

    // ========================================================================
    // CompCozyBattleForm — 변신 / 자체 소집 / 쿨다운
    // ========================================================================
    public class CompCozyBattleForm : ThingComp
    {
        public bool isAwakened;    // 붉은 약을 먹었는지
        public bool inBattleMode;  // 현재 전투 변신 중인지
        public bool isDrafted;     // 자체 소집 상태 (전투 변신 중에만 유효)

        private Pawn Pawn => parent as Pawn;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref isAwakened, "CC_isAwakened", false);
            Scribe_Values.Look(ref inBattleMode, "CC_inBattleMode", false);
            Scribe_Values.Look(ref isDrafted, "CC_isDrafted", false);
        }

        // 이전 세이브에 남은 DraftController 정리 (자체 소집이라 실제 drafter 불필요)
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (Pawn?.drafter != null)
                Pawn.drafter = null;
        }

        // 다운/사망 시 자동 전투 해제
        public override void CompTick()
        {
            base.CompTick();
            if (!inBattleMode || Pawn == null) return;
            if (Pawn.Dead || Pawn.Downed)
                DeactivateBattleForm();
        }

        public bool HasCooldown
        {
            get
            {
                if (Pawn?.health?.hediffSet == null) return false;
                HediffDef cdDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_BattleCooldown");
                return cdDef != null && Pawn.health.hediffSet.HasHediff(cdDef);
            }
        }

        public void ActivateBattleForm()
        {
            if (Pawn == null || !isAwakened || inBattleMode || HasCooldown) return;

            HediffDef formDef = BattleFormDefs.GetBattleFormDef(Pawn.def.defName);
            if (formDef == null) return;

            if (!Pawn.health.hediffSet.HasHediff(formDef))
                Pawn.health.AddHediff(formDef);

            inBattleMode = true;

            // 부위 체력 배율 진입 (부상도 함께 스케일 → 비율 보존, 공짜 힐 방지)
            BattleHealthScale.ScaleInjuries(Pawn, BattleHealthScale.Get(Pawn.def.defName));

            // 전투 외형/크기 적용 (개체별 — 공유 def 미변형)
            Pawn.TryGetComp<CompCozyAppearance>()?.RefreshAppearance();
        }

        public void DeactivateBattleForm()
        {
            if (Pawn == null || !inBattleMode) return;

            isDrafted = false;

            // 진행 중인 전투 작업 중단
            Pawn.jobs?.StopAll();

            HediffDef formDef = BattleFormDefs.GetBattleFormDef(Pawn.def.defName);
            if (formDef != null)
            {
                Hediff hediff = Pawn.health.hediffSet.GetFirstHediffOfDef(formDef);
                if (hediff != null)
                    Pawn.health.RemoveHediff(hediff);
            }

            HediffDef cdDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_BattleCooldown");
            if (cdDef != null && !Pawn.health.hediffSet.HasHediff(cdDef))
                Pawn.health.AddHediff(cdDef);

            // 부위 체력 배율 해제 전 부상 축소 → 최대치 감소로 인한 급사 방지
            BattleHealthScale.ScaleInjuries(Pawn, 1f / BattleHealthScale.Get(Pawn.def.defName));

            inBattleMode = false;

            // 원래 외형/크기 복원 (개체별)
            Pawn.TryGetComp<CompCozyAppearance>()?.RefreshAppearance();
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (Pawn == null || !isAwakened) yield break;
            if (!BattleFormDefs.HasBattleForm(Pawn.def.defName)) yield break;

            if (!inBattleMode)
            {
                Command_Action cmd = new Command_Action
                {
                    defaultLabel = "CC_BattleForm_Activate".Translate(),
                    defaultDesc = "CC_BattleForm_Activate_Desc".Translate(),
                    icon = TexCommand.Draft,
                    action = ActivateBattleForm,
                };
                if (HasCooldown)
                    cmd.Disable("CC_BattleForm_Cooldown".Translate());
                yield return cmd;
            }
            else
            {
                yield return new Command_Action
                {
                    defaultLabel = "CC_BattleForm_Deactivate".Translate(),
                    defaultDesc = "CC_BattleForm_Deactivate_Desc".Translate(),
                    icon = TexCommand.Draft,
                    action = DeactivateBattleForm,
                };

                // 자체 소집 토글 — 전투 변신 중에만 노출
                yield return new Command_Toggle
                {
                    defaultLabel = "CC_BattleForm_Draft".Translate(),
                    defaultDesc = "CC_BattleForm_Draft_Desc".Translate(),
                    icon = TexCommand.Draft,
                    isActive = () => isDrafted,
                    toggleAction = delegate
                    {
                        isDrafted = !isDrafted;
                        if (!isDrafted && Pawn.jobs != null)
                            Pawn.jobs.StopAll();
                    },
                };
            }
        }
    }

    public class CompProperties_CozyBattleForm : CompProperties
    {
        public CompProperties_CozyBattleForm()
        {
            compClass = typeof(CompCozyBattleForm);
        }
    }

    // ========================================================================
    // IngestionOutcomeDoer_BattleAwaken — 붉은 약 투여 처리
    // ========================================================================
    public class IngestionOutcomeDoer_BattleAwaken : IngestionOutcomeDoer
    {
        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            if (pawn == null) return;
            if (!CozyMascotRegistry.IsMascot(pawn.def)) return;

            if (!BattleFormDefs.HasBattleForm(pawn.def.defName))
            {
                Messages.Message("CC_RedPill_NoEffect".Translate(pawn.LabelShort),
                    pawn, MessageTypeDefOf.RejectInput, false);
                return;
            }

            CompCozyBattleForm comp = pawn.TryGetComp<CompCozyBattleForm>();
            if (comp == null)
            {
                Log.Warning($"[CozyCompanions] {pawn.def.defName} has no CompCozyBattleForm!");
                return;
            }

            if (!comp.isAwakened)
            {
                comp.isAwakened = true;
                Messages.Message("CC_RedPill_Awakened".Translate(pawn.LabelShort),
                    pawn, MessageTypeDefOf.PositiveEvent, false);
            }
            else
            {
                HediffDef cdDef = DefDatabase<HediffDef>.GetNamedSilentFail("CC_Hediff_BattleCooldown");
                if (cdDef != null)
                {
                    Hediff cd = pawn.health.hediffSet.GetFirstHediffOfDef(cdDef);
                    if (cd != null)
                    {
                        pawn.health.RemoveHediff(cd);
                        Messages.Message("CC_RedPill_CooldownReset".Translate(pawn.LabelShort),
                            pawn, MessageTypeDefOf.PositiveEvent, false);
                        return;
                    }
                }
                Messages.Message("CC_RedPill_AlreadyAwakened".Translate(pawn.LabelShort),
                    pawn, MessageTypeDefOf.NeutralEvent, false);
            }
        }
    }

    // ========================================================================
    // [소집판정 1] Pawn.Drafted — DraftController 없이 자체 소집 상태 반환
    //   배틀폼(변신+소집) 또는 전투태세(태세+소집) 중 하나면 true
    // ========================================================================
    [HarmonyPatch(typeof(Pawn), "get_Drafted")]
    public static class Patch_MascotDrafted
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (__result) return;
            if (!CozyMascotRegistry.IsMascot(__instance.def)) return;
            if (CozyDraftUtil.IsCozyDrafted(__instance)) __result = true;
        }
    }

    // ========================================================================
    // [소집판정 2] 소집된 마스코트에게 이동/공격 명령 허용
    // ========================================================================
    [HarmonyPatch(typeof(Pawn), "get_IsColonistPlayerControlled")]
    public static class Patch_MascotPlayerControlled
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (__result) return;
            if (!CozyMascotRegistry.IsMascot(__instance.def)) return;
            if (CozyDraftUtil.IsCozyDrafted(__instance)) __result = true;
        }
    }

    // ========================================================================
    // 장비 없는 폰(마스코트)의 원거리 공격 메뉴 NullRef 방지 — 마스코트 한정
    // (타 모드의 장비 없는 폰엔 영향 없음)
    // ========================================================================
    [HarmonyPatch(typeof(FloatMenuUtility), "UseRangedAttack")]
    public static class Patch_SkipRangedAttackNoEquipment
    {
        public static bool Prefix(Pawn pawn)
        {
            if (pawn == null || !CozyMascotRegistry.IsMascot(pawn.def)) return true;
            if (pawn.equipment == null) return false;
            return true;
        }
    }

    // ========================================================================
    // [소집판정 3] 소집된 마스코트 잡초 섭취 메뉴 숨기기 — RaceProperties.CanEverEat
    // ========================================================================
    public static class Patch_HideBattleFormGrazeMenu
    {
        public static void TryApplyPatch(Harmony harmony)
        {
            try
            {
                var method = AccessTools.Method(typeof(RaceProperties), "CanEverEat",
                    new System.Type[] { typeof(ThingDef) });
                if (method != null)
                {
                    var postfix = new HarmonyMethod(typeof(Patch_HideBattleFormGrazeMenu), nameof(Postfix));
                    harmony.Patch(method, postfix: postfix);
                    Log.Message("[CozyCompanions] CanEverEat graze patch applied.");
                }
                else
                {
                    Log.Warning("[CozyCompanions] RaceProperties.CanEverEat not found.");
                }
            }
            catch (System.Exception e)
            {
                Log.Warning($"[CozyCompanions] Graze menu patch failed: {e.Message}");
            }
        }

        public static void Postfix(ref bool __result)
        {
            if (!__result) return;

            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (pawn == null) return;
            if (!CozyMascotRegistry.IsMascot(pawn.def)) return;

            if (CozyDraftUtil.IsCozyDrafted(pawn))
                __result = false;
        }
    }
}
