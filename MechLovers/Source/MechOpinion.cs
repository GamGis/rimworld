using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 메카에 대한 의견(opinion) 계산 열기  ★ 관계 시스템의 진짜 관문
    //
    // [문제]
    //   메카와 아무리 잡담을 나눠도 관계 탭에 숫자가 뜨지 않았다.
    //   Compatibility 도 RomanceChanceFactor 도 0.00 이었다.
    //
    // [원인 — 디컴파일로 확인]
    //   Pawn_RelationsTracker.OpinionOf(Pawn other) 는
    //   맨 앞에서 other.RaceProps.Humanlike 를 검사하고,
    //   아니면 곧바로 0 을 반환한 뒤 끝난다.
    //
    //   즉 메카에 대한 의견은 "계산 자체가 이루어지지 않는다".
    //   그 위에 세운 모든 것 — 호감 축적, 각성의 순간, 고백 성공률 —
    //   이 통째로 무의미해진다.
    //
    // [해결]
    //   Postfix 에서 메카 상대일 때만 의견을 직접 계산한다.
    //   바닐라 OpinionOf 가 하는 일을 그대로 따라간다:
    //
    //     1. 관계 offset  — 연인/배우자 등 관계가 주는 기본 호감
    //                       (PawnRelationDef.opinionOffset)
    //     2. 사회적 기억  — 잡담, 대화, 각성의 순간이 남긴 감정
    //                       (ThoughtHandler.TotalOpinionOffset)
    //     3. hediff 배율  — 남을 보는 시선을 바꾸는 상태
    //                       (HediffStage.opinionOfOthersFactor)
    //     4. 적대 상한    — 적에게는 높은 호감을 품지 않는다
    //
    //   결과는 -100 ~ 100 으로 조인다 (바닐라와 동일).
    //
    // [적용 범위]
    //   느끼는 쪽은 사람, 대상은 아군 메카일 때만.
    //   적 메카나 야생 동물에는 개입하지 않는다.
    // ============================================================
    // Patch_OpinionOf moved to Patch_OpinionOf.cs.
    // The old implementation was removed to avoid duplicate class/Postfix definitions.

// ============================================================
    // 메카와의 궁합 (Compatibility)
    //
    // [무엇인가]
    //   바닐라의 궁합은 폰 쌍마다 고정된 값이다. 나이 차이와,
    //   두 폰의 ID 로부터 결정되는 상수 오프셋으로 정해진다.
    //   덕분에 "저 사람과는 유독 잘 맞는다" 같은 개성이 생긴다.
    //
    // [문제]
    //   메카는 나이(AgeBiologicalYearsFloat) 개념이 사람과 달라
    //   나이차 항이 극단으로 튀거나 0 으로 뭉개진다.
    //   그 결과 궁합이 늘 0.00 으로 표시되어 개성이 사라진다.
    //
    // [해결]
    //   메카 상대일 때는 나이차를 빼고, 폰 쌍 고정 오프셋만 남긴다.
    //   기계에게 "몇 살 차이"는 의미가 없지만,
    //   "이 둘은 유독 합이 맞는다"는 우연은 남겨두는 편이 재미있다.
    //
    //   ConstantPerPawnsPairCompatibilityOffset(int otherPawnID) 는 private 이므로
    //   리플렉션으로 호출한다.
    // ============================================================
    public static class Patch_CompatibilityWith
    {
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, Pawn>("pawn");

        private static readonly MethodInfo MI_ConstOffset =
            AccessTools.Method(typeof(Pawn_RelationsTracker),
                               "ConstantPerPawnsPairCompatibilityOffset");

        //   instance float Pawn_RelationsTracker.CompatibilityWith(Pawn otherPawn)
        public static void Postfix(Pawn_RelationsTracker __instance, Pawn otherPawn, ref float __result)
        {
            if (otherPawn == null) return;
            if (!otherPawn.RaceProps.IsMechanoid) return;
            if (otherPawn.Faction == null || !otherPawn.Faction.IsPlayer) return;

            Pawn me;
            try { me = PawnRef(__instance); }
            catch { return; }

            if (me == null || me == otherPawn) return;
            if (!me.RaceProps.Humanlike) return;

            // 나이차는 빼고, 폰 쌍 고정 오프셋만 남긴다
            if (MI_ConstOffset == null) return;
            try
            {
                object v = MI_ConstOffset.Invoke(__instance, new object[] { otherPawn.thingIDNumber });
                if (v is float f) __result = f;
            }
            catch { }
        }
    }


    // ============================================================
    // 바닐라 소셜 사고가 메카를 상대로 실행되는 것을 막는다
    //
    // [문제]
    //   메카를 사회 상호작용에 참여시키자, 관계 탭을 여는 것만으로
    //   NullReferenceException 이 쏟아졌다.
    //
    // [원인 — 스택 추적]
    //   SituationalThoughtHandler.TryCreateSocialThought(def, otherPawn)
    //     → ThoughtWorker_Joyous.CurrentSocialStateInternal(p, other)
    //       → other.story.traits.HasTrait(...)      ← 메카는 story 가 null
    //
    //   바닐라의 사회 워커들은 "상대는 사람"임을 전제하고 쓰여 있다.
    //   느끼는 쪽(p)만 Humanlike 인지 검사하고, 상대(other)는 검사하지 않는다.
    //
    // [해결]
    //   상대가 메카라면 바닐라 소셜 사고는 아예 만들지 않는다.
    //   기계에게 "쾌활한 사람이라 좋다" 같은 감정은 애초에 어울리지도 않는다.
    //
    //   우리 감정(각성의 순간, 연인이 곁에 있음 등)은 전부 memory 나
    //   전용 ThoughtWorker 라 이 가드의 영향을 받지 않는다.
    // ============================================================
    public static class Patch_TryCreateSocialThought
    {
        //   instance Thought_SituationalSocial
        //       SituationalThoughtHandler.TryCreateSocialThought(ThoughtDef def, Pawn otherPawn)
        public static bool Prefix(Pawn otherPawn, ref Thought_SituationalSocial __result)
        {
            if (otherPawn != null && otherPawn.RaceProps.IsMechanoid)
            {
                __result = null;
                return false;   // 원본을 실행하지 않는다
            }
            return true;
        }
    }

}
