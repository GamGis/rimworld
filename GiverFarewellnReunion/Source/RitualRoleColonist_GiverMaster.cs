using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버 재회 의식의 '주인' 역할.
    /// - 제단의 인형에 살아있는 각별 주인이 있으면 → 그 주인만 주인이 될 수 있다(제한).
    ///   단, 그 주인이 (쓰러짐/외출 등으로) 의식 불가 상태면 제한을 풀어 누구나 가능(최후수단).
    /// - PawnDesirability 가산으로 본드 주인이 자동으로 주인 슬롯에 배정된다.
    /// </summary>
    public class RitualRoleColonist_GiverMaster : RitualRoleColonist
    {
        public override bool AppliesToPawn(Pawn p, out string reason, TargetInfo selectedTarget,
            LordJob_Ritual ritual = null, RitualRoleAssignments assignments = null,
            Precept_Ritual precept = null, bool skipReason = false)
        {
            // 기본 콜로니스트 자격 검사(휴먼라이크/팩션/포로/불구 등)
            if (!base.AppliesToPawn(p, out reason, selectedTarget, ritual, assignments, precept, skipReason))
                return false;

            Map map = selectedTarget.Map ?? p.MapHeld;
            Pawn bonded = GiverAltarRitual.ResolveBondedMaster(map);

            if (bonded != null && p != bonded)
            {
                // 본드 주인이 '의식 가능한 상태'일 때만 제한을 건다.
                bool bondedAvailable = base.AppliesToPawn(bonded, out _, selectedTarget, ritual, assignments, precept, true);
                if (bondedAvailable)
                {
                    if (!skipReason)
                        reason = "각별했던 주인만 의식을 이끌 수 있습니다.";
                    return false;
                }
            }
            return true;
        }

        protected override int PawnDesirability(Pawn pawn)
        {
            int num = base.PawnDesirability(pawn);

            Pawn bonded = GiverAltarRitual.ResolveBondedMaster(pawn.MapHeld);
            if (bonded != null && pawn == bonded)
                num += 1000; // 본드 주인 자동 우선 배정

            return num;
        }
    }
}
