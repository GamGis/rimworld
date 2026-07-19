using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // ============================================================
    // 각성의 순간
    //
    // [무엇인가]
    //   메카와 사람이 잡담을 나누고 함께 지내다 보면 의견(opinion)이 쌓인다.
    //   그 의견이 일정선을 넘는 순간, 딱 한 번 특별한 순간이 찾아온다.
    //   "이 존재는 단순히 일을 돕는 기계가 아니라, 나를 보고 있었구나."
    //
    //   관계에 서사적 분기점을 만들어주는 장치. 레터 한 번 + 기억(무드) 한 번.
    //
    // [성능 설계 — 폴링 없음]
    //   매 틱마다 모든 사람×메카 쌍의 의견을 훑으면 콜로니가 커질수록 무거워진다.
    //   대신 "대화가 실제로 오간 그 순간"에만 검사한다.
    //     Pawn_InteractionsTracker.TryInteractWith(Pawn recipient, InteractionDef) : bool
    //   대화는 몇십 초에 한 번 일어나므로 검사 비용은 사실상 0에 가깝다.
    //
    //   또한 한 번 각성한 쌍은 기록에 남겨 다시 검사하지 않는다.
    // ============================================================

    public class MechAwakeningTracker : GameComponent
    {
        // 이미 각성한 쌍 ("{humanID}_{mechID}")
        private HashSet<string> awakened = new HashSet<string>();

        // 의견이 이 값을 넘으면 각성
        public const int AwakeningThreshold = 40;

        public MechAwakeningTracker(Game game) { }

        private static string Key(Pawn human, Pawn mech)
            => human.thingIDNumber + "_" + mech.thingIDNumber;

        public bool HasAwakened(Pawn human, Pawn mech)
            => human != null && mech != null && awakened.Contains(Key(human, mech));

        public void MarkAwakened(Pawn human, Pawn mech)
        {
            if (human == null || mech == null) return;
            awakened.Add(Key(human, mech));
        }

        // 대화가 오간 직후 호출된다. 조건이 맞으면 각성 연출.
        public void NotifyInteraction(Pawn a, Pawn b)
        {
            if (a == null || b == null) return;

            // 정확히 한쪽만 메카여야 한다 (사람 ↔ 메카)
            bool aMech = a.RaceProps.IsMechanoid;
            bool bMech = b.RaceProps.IsMechanoid;
            if (aMech == bMech) return;

            Pawn mech = aMech ? a : b;
            Pawn human = aMech ? b : a;

            if (!human.RaceProps.Humanlike) return;
            if (mech.Faction == null || !mech.Faction.IsPlayer) return;
            if (human.Faction == null || !human.Faction.IsPlayer) return;

            if (HasAwakened(human, mech)) return;           // 이미 각성한 쌍
            if (human.relations == null) return;

            // 사람이 메카를 어떻게 보는가 — 사람 쪽 시선이 바뀌는 이야기다
            int opinion = human.relations.OpinionOf(mech);
            if (opinion < AwakeningThreshold) return;

            DoAwakening(human, mech);
        }

        private void DoAwakening(Pawn human, Pawn mech)
        {
            MarkAwakened(human, mech);

            // 기억: 이 순간의 감정
            if (human.needs?.mood != null && MechAwakeningDefOf.MechLovers_Awakening != null)
            {
                human.needs.mood.thoughts.memories.TryGainMemory(
                    MechAwakeningDefOf.MechLovers_Awakening, mech);
            }

            // 성격이 있으면 그 성격에 맞는 문장을 고른다
            PersonalityDef pers = MechLoversMod.PersonalitiesOn
                ? mech.TryGetComp<Comp_MechPersonality>()?.Personality
                : null;

            string body = pers != null
                ? "MechLovers_Awakening_Letter_Personality".Translate(
                      human.LabelShort, mech.LabelShort, pers.LabelCap)
                : "MechLovers_Awakening_Letter".Translate(human.LabelShort, mech.LabelShort);

            Find.LetterStack.ReceiveLetter(
                "MechLovers_Awakening_Label".Translate(mech.LabelShort),
                body,
                LetterDefOf.PositiveEvent,
                new LookTargets(mech));
        }

        public override void ExposeData()
        {
            List<string> tmp = null;
            if (Scribe.mode == LoadSaveMode.Saving)
                tmp = new List<string>(awakened);

            Scribe_Collections.Look(ref tmp, "mechLoversAwakened", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                awakened = tmp != null ? new HashSet<string>(tmp) : new HashSet<string>();
            }
            if (awakened == null) awakened = new HashSet<string>();
        }
    }

    [DefOf]
    public static class MechAwakeningDefOf
    {
        public static ThoughtDef MechLovers_Awakening;

        static MechAwakeningDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MechAwakeningDefOf));
        }
    }

    // ---------- 대화가 오간 순간에만 검사 (폴링 없음) ----------
    //   instance bool Pawn_InteractionsTracker.TryInteractWith(Pawn recipient, InteractionDef intDef)
    //   __result == true 이면 실제로 대화가 성사된 것이다.
    public static class Patch_TryInteractWith_Awakening
    {
        private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");

        public static void Postfix(Pawn_InteractionsTracker __instance, Pawn recipient, bool __result)
        {
            if (!__result) return;                       // 대화가 성사되지 않았으면 무시
            if (!MechLoversMod.MechSocialOn) return;     // 설정에서 껐으면 검사조차 하지 않는다
            if (recipient == null) return;

            Pawn initiator;
            try { initiator = PawnRef(__instance); }
            catch { return; }
            if (initiator == null) return;

            // 메카가 끼지 않은 평범한 대화는 즉시 빠져나간다 (핫패스)
            if (!initiator.RaceProps.IsMechanoid && !recipient.RaceProps.IsMechanoid) return;

            MechAwakeningTracker tracker = Current.Game?.GetComponent<MechAwakeningTracker>();
            tracker?.NotifyInteraction(initiator, recipient);
        }
    }
}
