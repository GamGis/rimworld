using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// '새로운 인연' 의식의 행동 처리기.
    /// 재회 의식과 연출(이동·방향·음악·인형·하트)은 동일하게 물려받고,
    /// 시작 조건만 '해진 인형 존재'로 교체한다.
    /// </summary>
    public class RitualBehaviorWorker_GiverNewBond : RitualBehaviorWorker_GiverReunion
    {
        public RitualBehaviorWorker_GiverNewBond() { }
        public RitualBehaviorWorker_GiverNewBond(RitualBehaviorDef def) : base(def) { }

        protected override string GetGateReason(Map map, Pawn selectedPawn)
        {
            string reason;
            if (!GiverAltarRitual.CanNewBondNow(map, out reason))
                return reason;
            return null;
        }
    }
}
