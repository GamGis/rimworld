using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    // ========================================================================
    // 전투폼이 없는 상시 공격형 마스코트(캬루/버터)용 "전투 태세" 토글.
    //
    //  - 평상시(전투 태세 OFF): 소집 불가 → 귀여운 평화 모드
    //  - 전투 태세 ON: "소집" 토글이 나타남 → 소집하면 원거리/근접 명령 가능
    //
    // 배틀폼 7종의 (변신 → 소집) 흐름을 그대로 미러링한 경량 버전.
    // 실제 소집 판정은 CozyDraftUtil 이 CompCozyBattleForm 과 함께 처리한다.
    // ========================================================================
    public class CompProperties_CozyCombatStance : CompProperties
    {
        public CompProperties_CozyCombatStance()
        {
            compClass = typeof(CompCozyCombatStance);
        }
    }

    public class CompCozyCombatStance : ThingComp
    {
        public bool inCombatStance;
        public bool isDrafted;

        private Pawn Pawn => parent as Pawn;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref inCombatStance, "CC_inCombatStance", false);
            Scribe_Values.Look(ref isDrafted, "CC_stanceIsDrafted", false);
        }

        // 자체 소집이라 실제 DraftController 불필요 (잔재 정리)
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (Pawn?.drafter != null)
                Pawn.drafter = null;
        }

        // 다운/사망 시 태세·소집 해제
        public override void CompTick()
        {
            base.CompTick();
            if (!inCombatStance || Pawn == null) return;
            if (Pawn.Dead || Pawn.Downed)
            {
                isDrafted = false;
                inCombatStance = false;
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (Pawn == null) yield break;
            if (Pawn.Faction == null || !Pawn.Faction.IsPlayer) yield break;

            // 전투 태세 토글 (항상 노출)
            yield return new Command_Toggle
            {
                defaultLabel = "CC_CombatStance".Translate(),
                defaultDesc = "CC_CombatStance_Desc".Translate(),
                icon = TexCommand.Attack,
                isActive = () => inCombatStance,
                toggleAction = delegate
                {
                    inCombatStance = !inCombatStance;
                    if (!inCombatStance)
                    {
                        isDrafted = false;
                        Pawn.jobs?.StopAll();
                    }
                },
            };

            // 소집 토글 — 전투 태세일 때만
            if (inCombatStance)
            {
                yield return new Command_Toggle
                {
                    defaultLabel = "CC_BattleForm_Draft".Translate(),
                    defaultDesc = "CC_BattleForm_Draft_Desc".Translate(),
                    icon = TexCommand.Draft,
                    isActive = () => isDrafted,
                    toggleAction = delegate
                    {
                        isDrafted = !isDrafted;
                        if (!isDrafted)
                            Pawn.jobs?.StopAll();
                    },
                };
            }
        }
    }

    // ========================================================================
    // 소집 판정 통합 — 배틀폼(변신+소집) 또는 전투태세(태세+소집) 중 하나면 소집됨.
    // get_Drafted / get_IsColonistPlayerControlled / 잡초메뉴 패치가 공통으로 사용.
    // ========================================================================
    public static class CozyDraftUtil
    {
        public static bool IsCozyDrafted(Pawn pawn)
        {
            if (pawn == null) return false;

            CompCozyBattleForm bf = pawn.TryGetComp<CompCozyBattleForm>();
            if (bf != null && bf.inBattleMode && bf.isDrafted) return true;

            CompCozyCombatStance cs = pawn.TryGetComp<CompCozyCombatStance>();
            if (cs != null && cs.inCombatStance && cs.isDrafted) return true;

            return false;
        }
    }
}
