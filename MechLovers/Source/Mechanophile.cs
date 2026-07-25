using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 메카 성애 특성 (MechLovers_Mechanophile)
    //
    //  - 사람에게는 끌리지 않는다  → 바닐라 로맨스 판정에서 인간 상대를 차단
    //  - 메카노이드에게 끌린다     → ML 의 청혼(고백) 경로는 그대로 열려 있고,
    //                                이 특성이 있으면 고백 성공률에 보정을 준다
    //  - 메카와 연애 중이면 기분 상승 → 전용 ThoughtDef (일반 폰보다 큰 보너스)
    //
    // [바닐라 훅 지점 — 디컴파일 확인]
    //   RelationsUtility.RomanceEligiblePair(Pawn initiator, Pawn target, bool) -> AcceptanceReport
    //     : 인간끼리의 로맨스 가능 여부를 판정하는 관문.
    //       여기서 "특성 보유자 + 상대가 인간" 이면 거부시킨다.
    //   (메카는 이 경로를 타지 않고 ML 자체 FloatMenuOptionProvider_MechPropose 를 쓰므로
    //    메카 쪽 끌림은 자연히 유지된다.)
    // ============================================================

    [DefOf]
    public static class MechLoversTraitDefOf
    {
        public static TraitDef MechLovers_Mechanophile;

        static MechLoversTraitDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechLoversTraitDefOf));
        }
    }

    public static class MechanophileUtil
    {
        // 이 폰이 메카 성애자인가
        public static bool IsMechanophile(Pawn p)
        {
            if (p?.story?.traits == null) return false;
            if (MechLoversTraitDefOf.MechLovers_Mechanophile == null) return false;
            return p.story.traits.HasTrait(MechLoversTraitDefOf.MechLovers_Mechanophile);
        }

        // 상대가 "사람"인가 (메카가 아닌 휴먼라이크)
        public static bool IsHumanTarget(Pawn target)
        {
            if (target?.RaceProps == null) return false;
            if (target.RaceProps.IsMechanoid) return false;
            return target.RaceProps.Humanlike;
        }
    }

    // ---------- 바닐라 로맨스 판정 차단 ----------
    // 특성 보유자는 사람 상대 로맨스가 아예 성립하지 않는다.
    // (구애 시도, 플러팅, 사회 상호작용의 로맨스 옵션 전부 여기서 걸린다)
    public static class Patch_RomanceEligiblePair
    {
        public static void Postfix(Pawn initiator, Pawn target, ref AcceptanceReport __result)
        {
            if (!__result.Accepted) return; // 이미 거부면 건드릴 것 없음

            // 구애하는 쪽이 메카 성애자인데 상대가 사람 → 차단
            if (MechanophileUtil.IsMechanophile(initiator) && MechanophileUtil.IsHumanTarget(target))
            {
                __result = new AcceptanceReport("MechLovers_NotAttractedToHumans".Translate(initiator.LabelShort));
                return;
            }

            // 구애받는 쪽이 메카 성애자인데 구애자가 사람 → 차단 (상대도 마음이 없다)
            if (MechanophileUtil.IsMechanophile(target) && MechanophileUtil.IsHumanTarget(initiator))
            {
                __result = new AcceptanceReport("MechLovers_NotAttractedToHumans".Translate(target.LabelShort));
                return;
            }

            // 인격이 부여되지 않은 기체는 관계 대상이 아니다.
            if (target != null && target.RaceProps != null && target.RaceProps.IsMechanoid
                && !Comp_MechPersonality.AllowsRelationship(target))
            {
                __result = new AcceptanceReport("MechLovers_NoPersonalityYet".Translate(target.LabelShort));
            }
        }
    }

    // ---------- 성별 끌림도 차단 ----------
    // 일부 코드는 AttractedToGender 만 보고 로맨스 후보를 추린다.
    // 메카 성애자는 어떤 성별에도 끌리지 않는다고 답해 사람 후보에서 제외되게 한다.
    public static class Patch_AttractedToGender
    {
        public static void Postfix(Pawn pawn, ref bool __result)
        {
            if (__result && MechanophileUtil.IsMechanophile(pawn))
                __result = false;
        }
    }

    // ---------- AI 자율 로맨스(유혹) 차단 ----------
    // InteractionWorker_RomanceAttempt.RandomSelectionWeight는 성별 끌림/RomanceEligiblePair를
    // 보지 않으므로(디컴파일 확인), 위 두 패치만으로는 AI가 스스로 사람에게 걸어오는 유혹을 못 막는다.
    // 메카 성애자 ↔ 사람 조합이면 이 상호작용의 선택 가중치를 0으로 만들어 시도 자체를 차단한다.
    public static class Patch_RomanceAttempt_Weight
    {
        public static void Postfix(Pawn initiator, Pawn recipient, ref float __result)
        {
            if (__result <= 0f) return;

            if ((MechanophileUtil.IsMechanophile(initiator) && MechanophileUtil.IsHumanTarget(recipient)) ||
                (MechanophileUtil.IsMechanophile(recipient) && MechanophileUtil.IsHumanTarget(initiator)))
            {
                __result = 0f;
                return;
            }

            // 인격이 부여되지 않은 기체에게는 AI 가 스스로 유혹을 걸지 않는다.
            if (IsMechWithoutPersonality(initiator) || IsMechWithoutPersonality(recipient))
            {
                __result = 0f;
            }
        }

        private static bool IsMechWithoutPersonality(Pawn pawn)
        {
            return pawn?.RaceProps != null && pawn.RaceProps.IsMechanoid
                && !Comp_MechPersonality.AllowsRelationship(pawn);
        }
    }

    // ---------- 메카 연인이 있을 때의 기분 (특성 전용) ----------
    // 일반 폰도 메카 연인이 있으면 기분이 오르지만(ThoughtWorker_WithMechLover),
    // 메카 성애자는 "이게 바로 내가 원하던 것" 이라 더 큰 보너스를 받는다.
    public class ThoughtWorker_MechanophileFulfilled : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!MechanophileUtil.IsMechanophile(p)) return ThoughtState.Inactive;
            if (p.relations == null) return ThoughtState.Inactive;

            Pawn partner = p.relations.GetFirstDirectRelationPawn(
                MechLoversDefOf.MechLovers_MechLover,
                x => x != null && !x.Dead && !x.Destroyed);

            return partner != null ? ThoughtState.ActiveDefault : ThoughtState.Inactive;
        }
    }

    // ---------- 메카 연인이 없을 때의 갈증 (특성 전용, 약한 마이너스) ----------
    // 사람에게는 끌리지 않으니, 메카 연인이 없으면 채워지지 않는 공허함이 있다.
    public class ThoughtWorker_MechanophileLonging : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!MechanophileUtil.IsMechanophile(p)) return ThoughtState.Inactive;
            if (p.relations == null) return ThoughtState.Inactive;

            Pawn partner = p.relations.GetFirstDirectRelationPawn(
                MechLoversDefOf.MechLovers_MechLover,
                x => x != null && !x.Dead && !x.Destroyed);

            // 메카 연인이 없을 때만 활성
            return partner == null ? ThoughtState.ActiveDefault : ThoughtState.Inactive;
        }
    }
}
