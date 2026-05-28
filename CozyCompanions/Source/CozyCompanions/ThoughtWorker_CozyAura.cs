using System.Collections.Generic;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    public class ThoughtWorker_CozyAura : ThoughtWorker
    {
        // stage 구조 (11마리 체계):
        // 0~10: 단독 마스코트 (비트 인덱스 = stage 인덱스)
        // 11~20: 복수 (2마리=11, 3마리=12, ... 11마리=20)

        // 한글 수사
        private static readonly string[] KoreanNumbers =
        {
            "", "한", "두", "세", "네", "다섯",
            "여섯", "일곱", "여덟", "아홉", "열", "열한"
        };

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null) return ThoughtState.Inactive;
            if (p.Faction == null || !p.Faction.IsPlayer) return ThoughtState.Inactive;

            int mask = CozyMascotRegistry.GetMascotMaskOnMap(p.Map);
            if (mask <= 0) return ThoughtState.Inactive;

            int count = CozyMascotRegistry.CountInMask(mask);
            int totalMascots = CozyMascotRegistry.Mascots.Count;

            if (count == 1)
            {
                int bitIndex = 0;
                int m = mask;
                while ((m & 1) == 0)
                {
                    m >>= 1;
                    bitIndex++;
                }
                return ThoughtState.ActiveAtStage(bitIndex);
            }

            int multiStage = totalMascots + (count - 2);
            return ThoughtState.ActiveAtStage(multiStage);
        }

        /// <summary>
        /// 복수일 때 label을 "다섯 친구들이 모임" 형태로 짧게 표시.
        /// 전원 집합 시에는 XML label("신비한 친구들!") 그대로 사용.
        /// </summary>
        public override string PostProcessLabel(Pawn p, string label)
        {
            if (p == null || p.Map == null) return label;

            int mask = CozyMascotRegistry.GetMascotMaskOnMap(p.Map);
            if (mask <= 0) return label;

            int count = CozyMascotRegistry.CountInMask(mask);
            int totalMascots = CozyMascotRegistry.Mascots.Count;

            // 단독이거나 전원이면 XML label 그대로
            if (count <= 1 || count >= totalMascots) return label;

            // "두 친구들이 모임", "다섯 친구들이 모임"
            string numStr = (count < KoreanNumbers.Length) ? KoreanNumbers[count] : count.ToString();
            return numStr + " " + "Cozy_AuraLabelMulti".Translate();
        }

        /// <summary>
        /// 복수일 때 description에 실제 이름 나열.
        /// "도로롱, 스피키, 지에엥이 모였어!"
        /// </summary>
        public override string PostProcessDescription(Pawn p, string description)
        {
            if (p == null || p.Map == null) return description;

            int mask = CozyMascotRegistry.GetMascotMaskOnMap(p.Map);
            if (mask <= 0) return description;

            int count = CozyMascotRegistry.CountInMask(mask);
            int totalMascots = CozyMascotRegistry.Mascots.Count;

            // 단독이거나 전원이면 XML description 그대로
            if (count <= 1 || count >= totalMascots) return description;

            string names = CozyMascotRegistry.FormatMascotNames(mask);
            return names + "Cozy_AuraDescMulti".Translate();
        }
    }
}
