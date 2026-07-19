using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // 메카 연인 관계를 사용하는 기능의 공통 진입점.
    // 결혼식·엔딩·유대가 각자 다른 기준으로 관계를 해석하지 않도록 한곳에 둔다.
    public static class MechLoverRelationUtility
    {
        public static bool IsPlayerMech(Pawn pawn)
        {
            return pawn?.RaceProps != null && pawn.RaceProps.IsMechanoid && !pawn.Dead &&
                   pawn.Faction != null && pawn.Faction.IsPlayer;
        }

        public static bool IsHumanlikePawn(Pawn pawn)
        {
            return pawn?.RaceProps != null && pawn.RaceProps.Humanlike && !pawn.RaceProps.IsMechanoid;
        }

        public static bool IsPartnerRelation(PawnRelationDef relation)
        {
            return relation == MechLoversDefOf.MechLovers_MechLover ||
                   relation == MechLoversDefOf.MechLovers_MechSpouse ||
                   relation == PawnRelationDefOf.Fiance ||
                   relation == PawnRelationDefOf.Spouse;
        }

        public static bool ArePartners(Pawn first, Pawn second)
        {
            return HasPartnerRelation(first, second) || HasPartnerRelation(second, first);
        }

        public static bool IsPlayerMechPartner(Pawn mech)
        {
            if (!IsPlayerMech(mech))
            {
                return false;
            }

            foreach (Pawn human in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (IsHumanlikePawn(human) && HasPartnerRelation(human, mech))
                {
                    return true;
                }
            }

            return false;
        }

        public static void EnsureStartTick(Pawn owner, PawnRelationDef relation, Pawn other)
        {
            if (owner?.relations?.DirectRelations == null || relation == null || other == null)
            {
                return;
            }

            List<DirectPawnRelation> relations = owner.relations.DirectRelations;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation current = relations[i];
                if (current.def == relation && current.otherPawn == other && current.startTicks <= 0)
                {
                    current.startTicks = Find.TickManager.TicksGame;
                    return;
                }
            }
        }

        public static bool TryGetOldestLivingMechPartner(Pawn human, out Pawn mech, out int startTicks)
        {
            mech = null;
            startTicks = 0;

            if (!IsHumanlikePawn(human) || human.relations?.DirectRelations == null)
            {
                return false;
            }

            int oldestKnownTick = int.MaxValue;
            List<DirectPawnRelation> relations = human.relations.DirectRelations;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation relation = relations[i];
                Pawn candidate = relation.otherPawn;
                if (!IsPartnerRelation(relation.def) || candidate == null || candidate.Dead ||
                    !candidate.RaceProps.IsMechanoid)
                {
                    continue;
                }

                int candidateTick = relation.startTicks > 0 ? relation.startTicks : int.MaxValue;
                if (mech == null || candidateTick < oldestKnownTick)
                {
                    mech = candidate;
                    oldestKnownTick = candidateTick;
                    startTicks = relation.startTicks;
                }
            }

            return mech != null;
        }

        public static bool HasPartnerRelation(Pawn owner, Pawn other)
        {
            if (owner?.relations?.DirectRelations == null || other == null)
            {
                return false;
            }

            List<DirectPawnRelation> relations = owner.relations.DirectRelations;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation relation = relations[i];
                if (relation.otherPawn == other && IsPartnerRelation(relation.def))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
