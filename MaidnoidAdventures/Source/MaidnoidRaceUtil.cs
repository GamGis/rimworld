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

            return IsMaidnoid(pawn.kindDef)
                || IsMaidnoid(pawn.def);
        }

        // 종족 Def만 있는 초기화 시점에도 같은 판정을 재사용한다. 군단 지원
        // 수신 컴포넌트가 특정 defName 목록에 묶이면 새 실버솔 기체가 추가될
        // 때마다 충전 지원만 빠지므로 패키지를 정본으로 삼는다.
        public static bool IsMaidnoid(ThingDef race)
        {
            return race?.race?.IsMechanoid == true
                && IsMaidnoidPackage(race.modContentPack?.PackageId);
        }

        // 다른 모드가 실버솔의 종족 Def를 자기 PawnKind로 감싸도 메이드노이드다.
        // `kindDef ?? race` 식으로 한쪽만 보면 그런 래퍼가 판정을 빠져나간다.
        public static bool IsMaidnoid(PawnKindDef kindDef)
        {
            return kindDef?.race?.race?.IsMechanoid == true
                && (IsMaidnoidPackage(kindDef.modContentPack?.PackageId)
                    || IsMaidnoidPackage(
                        kindDef.race.modContentPack?.PackageId));
        }

        private static bool IsMaidnoidPackage(string packageId)
        {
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
