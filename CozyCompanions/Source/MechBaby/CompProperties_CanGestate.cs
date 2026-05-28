using Verse;

namespace MechBaby
{
    // Patches에서 메카노이드 ThingDef에 붙이는 마커 익스텐션.
    // 이게 붙은 메카만 인공 자궁을 가지고 있어 임신 가능.
    public class CompProperties_CanGestate : DefModExtension
    {
        // ===== 임신 관련 =====
        public float gestationDays = 18f;             // 임신 기간(일)
        public float combatPenaltyOnLateStage = 0.3f; // 후기 단계 이동 페널티

        // ===== 배란 관련 =====
        public float ovulationCycleDays = 28f;        // 배란 주기 (일)
        public float ovulationWindowDays = 5f;        // 배란 윈도우 (수정 가능 기간)

        // ===== 정책 =====
        public bool requiresMechanitor = true;        // 메카나이터 소유만 가능
        public bool allowTryForBaby = true;           // Try for Baby (침대) 허용
        public bool allowSpermInjection = true;       // 정자 주입 수술 허용
    }
}
