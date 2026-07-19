using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // Pawn.Kill(DamageInfo?, Hediff) 의 postfix
    //   메카 연인 파괴 → 사람 -무드
    //   사람 연인 사망 → 메카 복수 격노
    public static class Patch_LoverDeath
    {
        public static void Postfix(Pawn __instance)
        {
            Pawn dead = __instance;
            if (dead?.relations == null) return;
            PawnRelationDef def = MechLoversDefOf.MechLovers_MechLover;

            if (dead.RaceProps.IsMechanoid)
            {
                HashSet<Pawn> reverse = MechLoversUtil.ReverseRel(dead.relations);
                if (reverse == null) return;
                foreach (Pawn human in reverse)
                {
                    if (human?.relations == null || human.Dead) continue;
                    if (!human.relations.DirectRelationExists(def, dead)) continue;
                    if (human.needs?.mood != null)
                        human.needs.mood.thoughts.memories.TryGainMemory(
                            MechLoversDefOf.MechLovers_LoverMechDestroyed, dead);
                }
            }
            else if (dead.RaceProps.Humanlike)
            {
                List<DirectPawnRelation> rels = dead.relations.DirectRelations;
                for (int i = 0; i < rels.Count; i++)
                {
                    if (rels[i].def != def) continue;
                    Pawn mech = rels[i].otherPawn;
                    if (mech == null || mech.Dead || !mech.Spawned) continue;
                    if (dead.Spawned && mech.Map != dead.Map) continue; // 같은 맵에서만 복수
                    MechLoversUtil.RefreshOrAdd(mech,
                        MechLoversDefOf.MechLovers_GriefRage, MechLoversUtil.GriefRageTicks);
                }
            }
        }
    }
}
