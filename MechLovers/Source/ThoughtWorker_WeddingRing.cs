using RimWorld;
using Verse;

namespace MechLovers
{
    // 결혼반지 헤디프를 가진 사람에게 상시 무드 부여
    public class ThoughtWorker_WeddingRing : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p?.health?.hediffSet != null &&
                p.health.hediffSet.HasHediff(MechLoversDefOf.MechLovers_WeddingRing))
                return ThoughtState.ActiveDefault;
            return ThoughtState.Inactive;
        }
    }
}
