using System.Linq;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    // 혈청을 사용하면, 맵에 있는 기버 시체 중 사용자에게 가장 가까운 것을 되살린다.
    // CompTargetable(버전 변동 심함) 대신 바닐라 핵심 클래스 CompUseEffect 사용 → 안정적.
    public class CompProperties_UseEffectReviveGiver : CompProperties_UseEffect
    {
        public CompProperties_UseEffectReviveGiver()
        {
            compClass = typeof(CompUseEffect_ReviveGiver);
        }
    }

    public class CompUseEffect_ReviveGiver : CompUseEffect
    {
        public override void DoEffect(Pawn usedBy)
        {
            Corpse c = FindGiverCorpse(usedBy);
            if (c != null)
                GiverResurrect.Revive(c, usedBy);
            else
                Messages.Message("WB_FnR_GiverCorpseNotFound".Translate(), usedBy, MessageTypeDefOf.RejectInput, false);
        }

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (FindGiverCorpse(p) == null)
                return "WB_FnR_NoGiverCorpse".Translate();
            return true;
        }

        // 사용자와 같은 맵의 기버 시체 중 가장 가까운 것
        private static Corpse FindGiverCorpse(Pawn user)
        {
            Map map = user?.Map;
            if (map == null) return null;
            return map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse)
                .OfType<Corpse>()
                .Where(c => GiverResurrect.IsGiverCorpse(c))
                .OrderBy(c => user.Position.DistanceToSquared(c.Position))
                .FirstOrDefault();
        }
    }
}
