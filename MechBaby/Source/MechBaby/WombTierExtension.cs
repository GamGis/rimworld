using System.Collections.Generic;
using Verse;

namespace MechBaby
{
    // 자궁 아이템 ThingDef에 붙는 익스텐션.
    // 각 자궁 티어의 성능 정의.
    public class WombTierExtension : DefModExtension
    {
        // ===== 자궁 식별 =====
        public int tier = 1;                          // 1, 2, 3
        public float wombHediffSeverity = 0.1f;       // WombInstalled hediff severity

        // ===== 임신 관련 =====
        public float gestationDays = 18f;             // 임신 기간
        public float ovulationCycleDays = 24f;        // 배란 주기
        public float ovulationWindowDays = 5f;        // 배란 윈도우

        // ===== 신생아 건강 =====
        // 병약체질 (Wimp trait) 확률
        public float frailtyChance = 0.20f;
        // 신생아 질환 확률 (가벼운/흔한/나쁜/심각한)
        public float illnessMildChance = 0.70f;
        public float illnessCommonChance = 0.20f;
        public float illnessBadChance = 0.08f;
        public float illnessSevereChance = 0.02f;
        // 전체 질환 발생 확률 (위 4개의 합으로 처리)
        // 즉 자식 1명당 위 합 확률만큼 질환 발생, 발생 시 등급은 비율로 결정

        // ===== 보너스 (T2+) =====
        // 메카나이트 강화 trait 확률
        public float mechaniteEnhancementChance = 0f;
    }
}
