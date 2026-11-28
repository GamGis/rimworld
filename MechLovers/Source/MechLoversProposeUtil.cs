using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MechLovers
{
    public static class MechLoversProposeUtil
    {
        public const int RejectCooldownTicks = 900000; // 15일 (바닐라 고백 쿨타임과 동일)

        // ───────── 고백 확률 ─────────
        public static float ConfessChance(Pawn worker, Pawn mech, float ringBonus)
        {
            // 함께 지내며 쌓인 관계가 고백의 무게를 결정한다.
            // 다만 아무 관계도 없는 사이에서도 용기를 낼 수는 있어야 한다.
            float c = 0.20f;

            // ── 관계: 가장 큰 요소 ──
            //   ※ 방향이 중요하다. 사람이 메카를 어떻게 보는가(human → mech)를 본다.
            //     메카는 감정(needs.mood)이 없어서 사람에 대한 의견이 자라지 않는다.
            //     mech.OpinionOf(worker) 를 쓰면 관계 offset 에 고정된 값만 나와,
            //     아무리 잡담을 나눠도 고백 확률이 오르지 않는다.
            //
            //   사람 쪽 의견은 잡담/대화/각성의 기억이 쌓이며 실제로 자란다.
            int opinion = worker.relations?.OpinionOf(mech) ?? 0;
            if (opinion > 0)
                c += Mathf.Min(opinion, 100) * 0.004f;   // 의견 +100 → +0.40
            else
                c += opinion * 0.002f;                   // 미워하면 감점

            // ── 사교 스킬 ──
            int social = worker.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;
            c += social * 0.015f;

            // ── 담당 메카니터라면 그만큼 함께한 시간이 길다 ──
            if (mech.GetOverseer() == worker) c += 0.10f;

            // ── 성격 보정 ──
            PersonalityDef pers = MechLoversMod.PersonalitiesOn
                ? mech.TryGetComp<Comp_MechPersonality>()?.Personality : null;
            if (pers != null) c += pers.confessBonus;

            // ── 반지 ──
            if (ringBonus > 0f)
                c += ringBonus * (pers != null ? pers.ringMultiplier : 1f);

            return Mathf.Clamp(c, 0.02f, 0.98f);
        }

        // 대사 우선순위: 캐릭터 전용 → 성격별 → 기본.
        // 고유 넘버링 메이드노이드처럼 확립된 인물은 성격 대사보다 본인 대사가 어울린다.
        private static string ReactionText(Pawn worker, Pawn mech, bool accepted)
        {
            string prefix = accepted ? "MechLovers_Accept_" : "MechLovers_Reject_";

            // 1) 캐릭터 전용 대사 (defName 기준, 해당 키가 번역에 있을 때만).
            //    이 모드는 키만 조회하고 내용은 갖지 않는다. 메이드노이드 대사는
            //    MaidnoidAdventures 의 MaidnoidConfession.xml 에 있다.
            string defName = mech?.def?.defName;
            if (!defName.NullOrEmpty())
            {
                string named = prefix + defName;
                if (named.CanTranslate())
                    return named.Translate(worker.LabelShort, mech.LabelShort);
            }

            // 2) 성격별 대사
            PersonalityDef pers = MechLoversMod.PersonalitiesOn
                ? mech.TryGetComp<Comp_MechPersonality>()?.Personality : null;

            string key = pers?.reactionKey;
            if (!key.NullOrEmpty())
            {
                string full = prefix + key;
                if (full.CanTranslate())
                    return full.Translate(worker.LabelShort, mech.LabelShort);
            }

            // 3) 기본 대사
            return (accepted ? "MechLovers_Propose_Done" : "MechLovers_Propose_Failed")
                   .Translate(worker.LabelShort, mech.LabelShort);
        }

        public static float BoxBonus(Thing box)
        {
            WeddingRingExtension ext = box?.def?.GetModExtension<WeddingRingExtension>();
            return ext != null ? ext.confessBonus : 0f;
        }

        public static Thing FindRingBox(Pawn worker)
        {
            if (worker?.Map == null) return null;
            List<Thing> all = worker.Map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t?.def == null) continue;
                if (t.def.GetModExtension<WeddingRingExtension>() == null) continue;
                if (t.IsForbidden(worker)) continue;
                return t;
            }
            return null;
        }

        // ───────── 판정 진입점 ─────────

        // 맨손 즉시 고백 (provider에서 클릭 시)
        public static void ConfessInstant(Pawn worker, Pawn mech)
        {
            Confess(worker, mech, 0f);
        }

        // 반지함을 들고 온 청혼 (JobDriver 마지막 토일)
        public static void ResolveCarriedProposal(Pawn worker, Pawn mech)
        {
            Thing carried = worker.carryTracker?.CarriedThing;
            float bonus = BoxBonus(carried);
            bool success = Confess(worker, mech, bonus);
            if (success)
            {
                carried?.Destroy(); // 청혼 성공 → 반지함 소모
            }
            else if (carried != null)
            {
                // 실패 → 반지함 반환(바닥에 내려놓음). 쿨타임은 Confess가 이미 설정.
                worker.carryTracker.TryDropCarriedThing(worker.Position, ThingPlaceMode.Near, out Thing _);
            }
        }

        // 공통 판정. 성공 시 관계+(반지 보너스>0이면)반지, 실패 시 15일 쿨타임. 성공 여부 반환.
        private static bool Confess(Pawn worker, Pawn mech, float ringBonus)
        {
            if (Rand.Chance(ConfessChance(worker, mech, ringBonus)))
            {
                if (mech.relations == null) mech.relations = new Pawn_RelationsTracker(mech);
                worker.relations.AddDirectRelation(MechLoversDefOf.MechLovers_MechLover, mech);
                MechLoverRelationUtility.EnsureStartTick(worker, MechLoversDefOf.MechLovers_MechLover, mech);
                Current.Game?.GetComponent<MechLovers_GameComponent>()?.TryApplyCerebrexCommunion(mech);
                worker.needs?.mood?.thoughts?.memories?.TryGainMemory(MechLoversDefOf.MechLovers_BecameMechLover);

                if (ringBonus > 0f)
                {
                    ApplyRing(worker, MechLoversDefOf.MechLovers_WeddingRing);
                    ApplyRing(mech, MechLoversDefOf.MechLovers_WeddingRing_Mech);
                }

                Messages.Message(ReactionText(worker, mech, true),
                    mech, MessageTypeDefOf.PositiveEvent);
                return true;
            }
            else
            {
                Current.Game?.GetComponent<MechLovers_GameComponent>()?.SetCooldown(worker, mech, RejectCooldownTicks);
                worker.needs?.mood?.thoughts?.memories?.TryGainMemory(MechLoversDefOf.MechLovers_ConfessionRejected);
                Messages.Message(ReactionText(worker, mech, false),
                    mech, MessageTypeDefOf.NegativeEvent);
                return false;
            }
        }

        // ───────── 결혼반지 헤디프 ─────────

        // 반지를 끼운 상태가 되면 true. 이미 끼고 있어도 true.
        public static bool ApplyRing(Pawn p, HediffDef def)
        {
            if (p?.health?.hediffSet == null || def == null) return false;
            if (p.health.hediffSet.GetFirstHediffOfDef(def) != null) return true;
            // 손이 없는 기체(라미아형 등)는 끼울 손가락이 없다. 그렇다고 반지를 못 받으면
            // 연인 단계에서 영영 막히므로, 이때는 몸 전체에 붙인다(null 부위 = 전신).
            BodyPartRecord site = FindRingSite(p);
            p.health.AddHediff(def, site);
            return p.health.hediffSet.GetFirstHediffOfDef(def) != null;
        }

        public static void RemoveRing(Pawn p, HediffDef def)
        {
            if (p?.health?.hediffSet == null || def == null) return;
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (h != null) p.health.RemoveHediff(h);
        }

        // 왼손 약지 우선 → 약지 아무거나 → 왼손 → 아무 손. 없으면 null.
        private static BodyPartRecord FindRingSite(Pawn p)
        {
            BodyPartRecord ringAny = null, leftHand = null, anyHand = null;
            foreach (BodyPartRecord part in p.health.hediffSet.GetNotMissingParts())
            {
                if (part?.def == null) continue;
                bool left = IsLeft(part);
                if (IsRingFinger(part))
                {
                    if (left) return part;
                    if (ringAny == null) ringAny = part;
                }
                else if (IsHand(part))
                {
                    if (left && leftHand == null) leftHand = part;
                    if (anyHand == null) anyHand = part;
                }
            }
            if (ringAny != null) return ringAny;
            if (leftHand != null) return leftHand;
            return anyHand;
        }

        private static bool Has(BodyPartRecord part, params string[] subs)
        {
            string a = (part.customLabel ?? "").ToLowerInvariant();
            string b = (part.def?.defName ?? "").ToLowerInvariant();
            string c = (part.Label ?? "").ToLowerInvariant();
            for (int i = 0; i < subs.Length; i++)
            {
                string s = subs[i];
                if (a.Contains(s) || b.Contains(s) || c.Contains(s)) return true;
            }
            return false;
        }

        private static bool IsRingFinger(BodyPartRecord part)
            => Has(part, "ring finger", "ring_finger", "약지")
               || (Has(part, "ring") && Has(part, "finger"));

        private static bool IsFinger(BodyPartRecord part)
            => Has(part, "finger", "손가락", "thumb", "엄지");

        private static bool IsHand(BodyPartRecord part)
            => !IsFinger(part) && Has(part, "hand", "손");

        private static bool IsLeft(BodyPartRecord part)
            => Has(part, "left", "왼");
    }
}
