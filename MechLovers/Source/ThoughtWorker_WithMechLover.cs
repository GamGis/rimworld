using RimWorld;
using Verse;

namespace MechLovers
{
    // 살아있는 메카 연인이 있는 동안 상시 활성 (사람 전용 — 상황 thought는 mood 있는 폰만 평가됨)
    public class ThoughtWorker_WithMechLover : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p.relations == null) return ThoughtState.Inactive;

            Pawn partner = p.relations.GetFirstDirectRelationPawn(
                MechLoversDefOf.MechLovers_MechLover,
                x => x != null && !x.Dead && !x.Destroyed);

            return partner != null ? ThoughtState.ActiveDefault : ThoughtState.Inactive;
        }
    }
}
