using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechLovers
{
    // Pawn.PreApplyDamage 의 postfix. 폴링 없음 — 피격 이벤트에만 반응.
    //   사람 피격 → 메카 연인 격노 / 메카 피격 → 사람 연인 분노
    //   + 곁(SynergyRange)에 있으면 둘 다 협공. 세기는 각자의 연인 수(최대 3)로 누적.
    public static class Patch_LoverDamage
    {
        public static void Postfix(Pawn __instance, bool absorbed)
        {
            if (absorbed) return;

            Pawn victim = __instance;
            if (victim == null || victim.Dead || !victim.Spawned || victim.relations == null) return;

            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;

            if (victim.RaceProps.IsMechanoid)
            {
                HashSet<Pawn> reverse = MechLoversUtil.ReverseRel(victim.relations);
                if (reverse == null) return;
                foreach (Pawn human in reverse)
                {
                    if (human?.relations == null) continue;
                    if (!human.relations.DirectRelationExists(def, victim)) continue;
                    ReactToHit(victim, human, MechLoversDefOf.MechLovers_AvengingFury);
                }
            }
            else if (victim.RaceProps.Humanlike)
            {
                List<DirectPawnRelation> rels = victim.relations.DirectRelations;
                for (int i = 0; i < rels.Count; i++)
                {
                    if (rels[i].def != def) continue;
                    ReactToHit(victim, rels[i].otherPawn, MechLoversDefOf.MechLovers_ProtectiveFury);
                }
            }
        }

        private static void ReactToHit(Pawn victim, Pawn lover, HediffDef furyDef)
        {
            if (lover == null || !lover.Spawned || lover.Map != victim.Map) return;

            // 쌍에서 메카 쪽 성격 (격노/협공 강도 배수)
            Pawn mech = victim.RaceProps.IsMechanoid ? victim
                      : (lover.RaceProps.IsMechanoid ? lover : null);
            PersonalityDef pers = (MechLoversMod.PersonalitiesOn && mech != null)
                ? mech.TryGetComp<Comp_MechPersonality>()?.Personality : null;
            float furyF = pers != null ? pers.furyFactor : 1f;
            float synF = pers != null ? pers.synergyFactor : 1f;

            // 격노: 연인 수만큼 누적 (성격 배수)
            MechLoversUtil.RefreshOrAdd(lover, furyDef,
                MechLoversUtil.FuryTicks,
                Mathf.RoundToInt(MechLoversUtil.CountLovers(lover) * furyF));

            // 나란히 싸우면 양쪽 협공 (각자 연인 수 × 성격 배수)
            if (victim.Position.InHorDistOf(lover.Position, MechLoversUtil.SynergyRange))
            {
                HediffDef syn = MechLoversDefOf.MechLovers_CombatSynergy;
                MechLoversUtil.RefreshOrAdd(lover, syn,
                    MechLoversUtil.SynergyTicks,
                    Mathf.RoundToInt(MechLoversUtil.CountLovers(lover) * synF));
                MechLoversUtil.RefreshOrAdd(victim, syn,
                    MechLoversUtil.SynergyTicks,
                    Mathf.RoundToInt(MechLoversUtil.CountLovers(victim) * synF));
            }
        }
    }
}
