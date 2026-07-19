using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// '새로운 인연' 의식의 결과 처리기.
    /// 의식이 끝나면 제단과 해진 인형을 찾아, 인형을 소모하고 임의 이름의 새 기버를 데려온다.
    /// (각별 없음 — 새 인연은 플레이어가 직접 쌓아간다.)
    /// </summary>
    public class RitualOutcomeEffectWorker_GiverNewBond : RitualOutcomeEffectWorker_GiverReunion
    {
        public RitualOutcomeEffectWorker_GiverNewBond() { }
        public RitualOutcomeEffectWorker_GiverNewBond(RitualOutcomeEffectDef def) : base(def) { }

        public override void Apply(float progress, Dictionary<Pawn, int> totalPresence, LordJob_Ritual jobRitual)
        {
            Building altar = jobRitual?.selectedTarget.Thing as Building;
            Pawn mourner = jobRitual?.assignments?.FirstAssignedPawn("mourner");

            if (altar == null)
            {
                Messages.Message("WB_FnR_AltarNotFound".Translate(), MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            GiverAltarRitual.PerformNewBondForRitual(altar, mourner);
        }
    }
}
