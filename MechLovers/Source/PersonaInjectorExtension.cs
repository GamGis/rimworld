using Verse;

namespace MechLovers
{
    // 인격 주입기 표식. personality == null 이면 무작위 재부여(재부여기),
    // 특정 PersonalityDef가 지정되면 그 성격으로 확정 부여(부여기).
    // → 성격별 부여기는 ThingDef + 이 확장만으로 추가 가능(코드 수정 불필요).
    public class PersonaInjectorExtension : DefModExtension
    {
        public PersonalityDef personality = null;
    }
}
