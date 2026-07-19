using Verse;

namespace MechLovers
{
    // 메카 성격 정의. 수치는 각 효과 지점에서 읽어 적용.
    public class PersonalityDef : Def
    {
        public float confessBonus = 0f;     // 고백 성공률 가산(+/-)
        public float ringMultiplier = 1f;   // 반지 보너스 배수 (새침=1.5)
        public float furyFactor = 1f;       // 격노 강도(severity) 배수 (충성=1.5)
        public float synergyFactor = 1f;    // 협공 강도 배수 (상냥=1.5)
        public int bandwidthBonus = 0;      // 이 메카를 연인으로 둔 메카니터의 추가 대역폭 (응석=1)
        public HediffDef passiveHediff;     // 상시 패시브(작업/이동 등). 없으면 null
        public string rimTalkPersona;       // RimTalk 연동: 이 성격 메카의 페르소나 묘사
        public string reactionKey;          // 고백 반응 대사 키 접두어 (예: "Loyal")
                                            //   → MechLovers_Accept_Loyal / MechLovers_Reject_Loyal
                                            //   비어있거나 번역 키가 없으면 기본 대사로 폴백된다.
    }
}
