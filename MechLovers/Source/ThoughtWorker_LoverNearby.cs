using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 연인이 곁에 있을 때의 기분
    //
    // [의도]
    //   특별한 일이 없어도, 그저 곁에 있어주는 것만으로 마음이 놓인다.
    //   연인 메카가 가까이 있으면 소소한 기분 보너스를 준다.
    //
    // [성능 설계 — 반경 순회 없음]
    //   감정 공유기 같은 건물은 "반경 안의 모든 칸/폰"을 훑기 때문에 비싸다.
    //   여기서는 반대로 접근한다. 내 연인 목록(보통 1명, 많아야 몇 명)만
    //   꺼내서 그 폰과의 거리만 직접 비교한다 → O(연인 수).
    //
    //   - 반경 안의 칸이나 폰을 훑지 않는다
    //   - 제곱거리 비교로 제곱근 연산을 피한다
    //   - LINQ 를 쓰지 않아 매 호출 할당이 없다 (기존 CountLovers 와 동일한 방식)
    //
    //   게다가 ThoughtWorker 는 매 틱이 아니라 무드 재계산 시점에만,
    //   그것도 폰마다 분산되어 호출된다. 실질 비용은 사실상 0에 가깝다.
    // ============================================================
    public class ThoughtWorker_LoverNearby : ThoughtWorker
    {
        // 이 칸 수 안에 있으면 "곁에 있다"고 본다
        private const int NearbyRadius = 12;
        private const int NearbyRadiusSquared = NearbyRadius * NearbyRadius;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p?.relations == null) return ThoughtState.Inactive;
            if (!p.Spawned || p.Map == null) return ThoughtState.Inactive;
            if (p.RaceProps.IsMechanoid) return ThoughtState.Inactive; // 사람 쪽 감정이다

            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;
            if (def == null) return ThoughtState.Inactive;

            // 내 연인만 훑는다 — 반경 순회도, LINQ 할당도 없다
            List<DirectPawnRelation> rels = p.relations.DirectRelations;
            for (int i = 0; i < rels.Count; i++)
            {
                if (rels[i].def != def) continue;

                Pawn lover = rels[i].otherPawn;
                if (lover == null || lover.Dead || lover.Destroyed) continue;
                if (!lover.Spawned || lover.Map != p.Map || lover.Downed) continue;

                // 제곱거리 비교 — 제곱근 없음
                if (p.Position.DistanceToSquared(lover.Position) <= NearbyRadiusSquared)
                    return ThoughtState.ActiveDefault;
            }

            return ThoughtState.Inactive;
        }
    }
}
