using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ResurrectionUtility.TryResurrect(Pawn, ResurrectionParams) 의 postfix
    //   메카 연인 부활 → 사람 +무드
    //   사람 연인 부활 → (메카 연인이 있으면) 15일 활력 버프
    //   * 이 클래스는 부활 유틸 타입을 직접 참조하지 않음 → 네임스페이스 불확실해도 컴파일 OK.
    public static class Patch_LoverRevival
    {
        public static void Postfix(Pawn pawn, bool __result)
        {
            if (!__result || pawn?.relations == null) return;
            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;

            if (pawn.RaceProps.IsMechanoid)
            {
                HashSet<Pawn> reverse = MechLoversUtil.ReverseRel(pawn.relations);
                if (reverse == null) return;
                foreach (Pawn human in reverse)
                {
                    if (human?.relations == null || human.Dead) continue;
                    if (!human.relations.DirectRelationExists(def, pawn)) continue;
                    if (human.needs?.mood != null)
                        human.needs.mood.thoughts.memories.TryGainMemory(
                            MechLoversDefOf.MechLovers_LoverMechRevived, pawn);
                }
            }
            else if (pawn.RaceProps.Humanlike)
            {
                bool hasMechLover = false;
                List<DirectPawnRelation> rels = pawn.relations.DirectRelations;
                for (int i = 0; i < rels.Count; i++)
                {
                    if (rels[i].def != def) continue;
                    Pawn mech = rels[i].otherPawn;
                    if (mech == null || !mech.RaceProps.IsMechanoid) continue;
                    hasMechLover = true;
                    // 메카 연인에게도 재회 활력
                    MechLoversUtil.RefreshOrAdd(mech,
                        MechLoversDefOf.MechLovers_LoverReturned, MechLoversUtil.RevivedVigorTicks);
                }
                // 부활한 사람 본인에게 15일 활력
                if (hasMechLover)
                    MechLoversUtil.RefreshOrAdd(pawn,
                        MechLoversDefOf.MechLovers_RevivedVigor, MechLoversUtil.RevivedVigorTicks);
            }
        }
    }
}
