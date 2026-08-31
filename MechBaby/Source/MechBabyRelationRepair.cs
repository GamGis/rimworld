using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechBaby
{
    // ============================================================
    //  MechBabyRelationRepair
    //
    //  메카와 그 아이 사이의 Parent 관계가 끊겼을 때 다시 잇는다.
    //
    //  [왜 필요한가]
    //  캐릭터 에디터처럼 폰을 직접 손보는 외부 도구를 쓰면 아이의 Parent 관계가 지워지고,
    //  그 뒤로는 어느 쪽에서도 다시 연결되지 않는다는 제보가 있었다.
    //
    //  재연결이 실패하는 이유는 바닐라 `Pawn_RelationsTracker.AddDirectRelation` 이
    //      otherPawn.relations.pawnsWithDirectRelationsWithMe.Add(pawn);
    //  에서 상대 폰의 트래커를 널 검사 없이 건드리기 때문이다. 메카노이드는 humanlike 가
    //  아니라 `relations` 트래커가 아예 없으므로 여기서 터진다. 이 모드는 출산 시
    //  `AddParentRelationSafe` 로 트래커를 만들어 주고 넣지만, 외부 도구는 그 사정을 모른다.
    //
    //  [무엇을 근거로 복구하는가]
    //  출산 시점에 양쪽에 영구 Hediff 를 남겨 둔다.
    //      아이  : MechBaby_BornFromMech -> linkedPawns = [메카]
    //      메카  : MechBaby_Parent       -> linkedPawns = [아이들]
    //  둘 다 `LookMode.Reference` 로 저장되므로 Parent 관계가 날아가도 짝은 남아 있다.
    //  이 장부를 정본으로 삼아 관계만 다시 만든다. 장부에 없는 관계를 새로 지어내지 않는다.
    //
    //  유전 부모(사람)의 관계는 건드리지 않는다. 그쪽은 트래커가 정상이라 외부 도구로도
    //  고칠 수 있고, 여기서 손대면 도구로 의도해서 바꾼 것을 되돌려 버린다.
    // ============================================================
    public static class MechBabyRelationRepair
    {
        private const string BornFromMechDefName = "MechBaby_BornFromMech";
        private const string ParentDefName = "MechBaby_Parent";

        /// <summary>
        /// 살아 있는 모든 폰을 훑어 끊어진 메카-자식 관계를 복구한다.
        /// 복구한 건수를 돌려준다.
        /// </summary>
        public static int RepairAll()
        {
            HediffDef bornDef = DefDatabase<HediffDef>.GetNamedSilentFail(BornFromMechDefName);
            HediffDef parentDef = DefDatabase<HediffDef>.GetNamedSilentFail(ParentDefName);
            if (bornDef == null && parentDef == null) return 0;

            int repaired = 0;

            // 임시 폰과 월드 폰까지 포함한다. 아이가 대상을 떠나 세계 폰이 되어 있을 수 있다.
            List<Pawn> all = new List<Pawn>(PawnsFinder.AllMapsWorldAndTemporary_Alive);
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (p?.health?.hediffSet == null) continue;

                // 아이 쪽 장부: 연결된 메카를 부모로 되돌린다.
                if (bornDef != null
                    && p.health.hediffSet.GetFirstHediffOfDef(bornDef) is Hediff_LinkedPawn born)
                {
                    repaired += LinkChildToParents(p, born.linkedPawns);
                }

                // 메카 쪽 장부: 연결된 아이 각각에 이 메카를 부모로 되돌린다.
                // 아이의 Hediff 가 사라졌더라도 메카 쪽 기록만 남아 있으면 복구된다.
                if (parentDef != null
                    && p.health.hediffSet.GetFirstHediffOfDef(parentDef) is Hediff_LinkedPawn asParent
                    && asParent.linkedPawns != null)
                {
                    for (int c = 0; c < asParent.linkedPawns.Count; c++)
                    {
                        Pawn child = asParent.linkedPawns[c];
                        if (child == null || child.Destroyed) continue;
                        if (EnsureParentRelation(child, p)) repaired++;
                    }
                }
            }

            return repaired;
        }

        private static int LinkChildToParents(Pawn child, List<Pawn> parents)
        {
            if (parents == null) return 0;

            int count = 0;
            for (int i = 0; i < parents.Count; i++)
            {
                Pawn parent = parents[i];
                if (parent == null || parent.Destroyed) continue;
                if (EnsureParentRelation(child, parent)) count++;
            }

            return count;
        }

        /// <summary>
        /// 아이에게 해당 부모와의 Parent 관계가 없으면 만든다. 실제로 만들었으면 true.
        /// </summary>
        private static bool EnsureParentRelation(Pawn child, Pawn parent)
        {
            if (child == null || parent == null || child == parent) return false;
            if (child.relations == null) return false;

            // 메카는 humanlike 가 아니라 트래커가 없다. 바닐라 AddDirectRelation 이
            // 상대 트래커를 널 검사 없이 쓰므로 먼저 만들어 준다.
            if (parent.relations == null)
            {
                parent.relations = new Pawn_RelationsTracker(parent);
            }

            if (child.relations.DirectRelationExists(PawnRelationDefOf.Parent, parent))
            {
                return false;
            }

            child.relations.AddDirectRelation(PawnRelationDefOf.Parent, parent);
            return true;
        }
    }

    // ============================================================
    //  불러오기 직후 한 번 복구한다.
    //
    //  캐릭터 에디터로 손본 뒤 저장하고 다시 불러오면 관계가 돌아온다. 매 틱 검사하지
    //  않는 이유는 전수 스캔이라 상시로 돌릴 비용이 아니고, 관계가 끊기는 계기 자체가
    //  드물기 때문이다.
    // ============================================================
    public class GameComponent_MechBabyRelationRepair : GameComponent
    {
        public GameComponent_MechBabyRelationRepair(Game game)
        {
        }

        public override void LoadedGame()
        {
            int repaired = MechBabyRelationRepair.RepairAll();
            if (repaired > 0)
            {
                Log.Message(
                    "[MechBaby] 끊어진 메카-자식 부모 관계 " + repaired + "건을 복구했다.");
            }
        }
    }
}
