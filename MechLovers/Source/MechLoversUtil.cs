using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    public static class MechLoversUtil
    {
        // 지속시간(틱) — 코드가 권위. 각 Hediff의 disappearsAfterTicks와 일치.
        public const int FuryTicks = 600;             // 일반 격노 ≈ 10초
        public const int GriefRageTicks = 30000;      // 사망 복수 격노 = 12시간(인게임)
        public const int RevivedVigorTicks = 900000;  // 부활 활력 = 15일
        public const int SynergyTicks = 300;          // 협공 ≈ 5초
        public const float SynergyRange = 8f;         // 협공 발동 거리(칸)

        public const int MaxLoverStacks = 3;          // 연인 수 누적 상한

        // pawnsWithDirectRelationsWithMe는 private — FieldRef로 직접 접근
        public static readonly AccessTools.FieldRef<Pawn_RelationsTracker, HashSet<Pawn>> ReverseRel =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, HashSet<Pawn>>("pawnsWithDirectRelationsWithMe");

        // 해당 폰의 살아있고 스폰된 연인 수 (MaxLoverStacks에서 캡). severity 단계로 사용.
        public static int CountLovers(Pawn p)
        {
            if (p?.relations == null) return 0;
            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;
            int n = 0;

            if (p.RaceProps.IsMechanoid)
            {
                // 메카 → 사람 연인(역참조)
                HashSet<Pawn> rev = ReverseRel(p.relations);
                if (rev != null)
                    foreach (Pawn h in rev)
                        if (h != null && !h.Dead && h.Spawned && h.relations != null
                            && h.relations.DirectRelationExists(def, p))
                            n++;
            }
            else
            {
                // 사람 → 메카 연인(직접관계)
                List<DirectPawnRelation> rels = p.relations.DirectRelations;
                for (int i = 0; i < rels.Count; i++)
                    if (rels[i].def == def && rels[i].otherPawn != null
                        && !rels[i].otherPawn.Dead && rels[i].otherPawn.Spawned)
                        n++;
            }
            return n > MaxLoverStacks ? MaxLoverStacks : n;
        }

        // 이 사람(메카니터)의 메카 연인들이 가진 성격 bandwidthBonus 합.
        // 응석(Clingy)=1 → 연인마다 추가 대역폭. 성격 시스템 OFF면 0.
        public static int BandwidthBonusSum(Pawn human)
        {
            if (human?.relations == null || human.RaceProps.IsMechanoid) return 0;
            if (!MechLoversMod.PersonalitiesOn) return 0;

            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;
            int sum = 0;
            List<DirectPawnRelation> rels = human.relations.DirectRelations;
            for (int i = 0; i < rels.Count; i++)
            {
                if (rels[i].def != def) continue;
                Pawn mech = rels[i].otherPawn;
                if (mech == null || mech.Dead || !mech.Spawned) continue;
                PersonalityDef pers = mech.TryGetComp<Comp_MechPersonality>()?.Personality;
                if (pers != null) sum += pers.bandwidthBonus;
            }
            return sum;
        }

        // 없으면 부여, 있으면 타이머 리셋. severity로 누적 단계 설정.
        public static void RefreshOrAdd(Pawn target, HediffDef def, int ticks, int severity = 1)
        {
            if (target == null || target.Dead || !target.Spawned || target.health == null) return;

            Hediff h = target.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null)
            {
                target.health.AddHediff(def);
                h = target.health.hediffSet.GetFirstHediffOfDef(def);
            }
            if (h == null) return;

            HediffComp_Disappears dis = h.TryGetComp<HediffComp_Disappears>();
            if (dis != null) dis.ticksToDisappear = ticks;

            if (severity < 1) severity = 1;
            if (severity > def.maxSeverity) severity = (int)def.maxSeverity;
            h.Severity = severity;
        }
    }
}
