using Verse;

namespace MechLovers
{
    // 청혼 반지함 ThingDef에 부착. 고백 성공률 가산값을 def에 직접 박아
    // 모드 금속을 patch XML로 추가할 때 이 확장만 달면 바로 확장됨.
    public class WeddingRingExtension : DefModExtension
    {
        public float confessBonus = 0f;
    }
}
