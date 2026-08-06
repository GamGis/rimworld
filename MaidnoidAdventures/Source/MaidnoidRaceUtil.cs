using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 이 폰이 메이드노이드인가.
    //
    // 판정 기준은 도감과 같다. 종족 또는 PawnKind 가 실버솔 계열 패키지에서 온 것인지 본다.
    // 기체 이름이나 defName 접두어로 거르지 않는 이유는 애드온마다 이름 규칙이 다르고,
    // 새 애드온이 나올 때마다 목록을 손봐야 하기 때문이다.
    // 패키지 목록은 `MaidnoidCodexCatalog.DivisionsByPackage` 한 곳에만 둔다.
    internal static class MaidnoidRaceUtil
    {
        public static bool IsMaidnoid(Pawn pawn)
        {
            if (pawn == null || !pawn.RaceProps.IsMechanoid)
            {
                return false;
            }

            string packageId =
                pawn.kindDef?.modContentPack?.PackageId
                ?? pawn.def?.modContentPack?.PackageId;

            return !packageId.NullOrEmpty()
                && MaidnoidCodexCatalog.DivisionsByPackage.ContainsKey(packageId);
        }

        // 배터리를 받을 수 있는 상태인가. 소유와 에너지 여유를 함께 본다.
        public static bool CanReceiveCharge(Pawn pawn)
        {
            if (!IsMaidnoid(pawn))
            {
                return false;
            }

            if (pawn.Faction != Faction.OfPlayer || pawn.Dead)
            {
                return false;
            }

            Need_MechEnergy energy = pawn.needs?.energy;
            return energy != null && energy.CurLevel < energy.MaxLevel;
        }
    }
}
