using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechLovers
{
    // 메카 우클릭 → 고백 / 관계 종료 (사람 → 메카).
    // 맨손 고백: 즉시 판정. 청혼 반지함 보유: 반지함을 들고 가서 고백하는 잡 실행.
    public class FloatMenuOptionProvider_MechPropose : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null) yield break;
            if (!clickedPawn.RaceProps.IsMechanoid) yield break;
            if (clickedPawn.Faction != Faction.OfPlayer) yield break;
            if (!worker.RaceProps.Humanlike || worker.RaceProps.IsMechanoid) yield break;
            if (worker.relations == null) yield break;

            bool already = worker.relations.DirectRelationExists(
                MechLoversDefOf.MechLovers_MechLover, clickedPawn);

            if (already)
            {
                // 약혼/결혼 이후에는 기존 "관계 종료"가 MechLover만 지워서
                // Fiance/Spouse 관계가 남는 반쪽 상태를 만들 수 있다.
                // 이별/이혼은 별도 기능으로 다루고, 여기서는 숨긴다.
                if (MechWeddingUtil.IsEngagedOrMarried(worker, clickedPawn))
                    yield break;

                yield return new FloatMenuOption(
                    "MechLovers_Menu_Breakup".Translate(clickedPawn.LabelShort),
                    delegate
                    {
                        worker.relations.RemoveDirectRelation(MechLoversDefOf.MechLovers_MechLover, clickedPawn);
                        if (worker.needs?.mood != null)
                            worker.needs.mood.thoughts.memories.TryGainMemory(MechLoversDefOf.MechLovers_LostMechLover);
                        MechLoversProposeUtil.RemoveRing(worker, MechLoversDefOf.MechLovers_WeddingRing);
                        MechLoversProposeUtil.RemoveRing(clickedPawn, MechLoversDefOf.MechLovers_WeddingRing_Mech);
                        Messages.Message("MechLovers_Breakup_Done".Translate(worker.LabelShort, clickedPawn.LabelShort),
                            clickedPawn, MessageTypeDefOf.NeutralEvent);
                    },
                    MenuOptionPriority.Low, null, clickedPawn);
                yield break;
            }

            // 인격이 부여되지 않은 기체는 관계를 시작할 수 없다. 옵션을 숨기지 않고 사유를 보여줘서
            // 인격 주입기가 필요하다는 것을 알 수 있게 한다.
            if (!Comp_MechPersonality.AllowsRelationship(clickedPawn))
            {
                yield return new FloatMenuOption(
                    "MechLovers_Menu_ProposeNoPersonality".Translate(clickedPawn.LabelShort),
                    null, MenuOptionPriority.Low, null, clickedPawn);
                yield break;
            }

            var comp = Current.Game?.GetComponent<MechLovers_GameComponent>();
            if (comp != null && comp.IsOnCooldown(worker, clickedPawn, out int remain))
            {
                yield return new FloatMenuOption(
                    "MechLovers_Menu_ProposeCooldown".Translate(clickedPawn.LabelShort, remain.ToStringTicksToPeriod()),
                    null, MenuOptionPriority.Low, null, clickedPawn);
                yield break;
            }

            // 맨손 고백 (즉시)
            yield return new FloatMenuOption(
                "MechLovers_Menu_Propose".Translate(clickedPawn.LabelShort)
                    + " (" + MechLoversProposeUtil.ConfessChance(worker, clickedPawn, 0f).ToStringPercent() + ")",
                delegate { MechLoversProposeUtil.ConfessInstant(worker, clickedPawn); },
                MenuOptionPriority.High, null, clickedPawn);

            // 청혼 반지함과 함께 (들고 가서 고백하는 잡)
            Thing box = MechLoversProposeUtil.FindRingBox(worker);
            if (box != null)
            {
                float bonus = MechLoversProposeUtil.BoxBonus(box);
                yield return new FloatMenuOption(
                    "MechLovers_Menu_ProposeRing".Translate(clickedPawn.LabelShort)
                        + " (" + MechLoversProposeUtil.ConfessChance(worker, clickedPawn, bonus).ToStringPercent() + ")",
                    delegate
                    {
                        Thing b = MechLoversProposeUtil.FindRingBox(worker);
                        if (b == null) return;
                        Job job = JobMaker.MakeJob(MechLoversProposeDefOf.MechLovers_Propose, clickedPawn, b);
                        job.count = 1;
                        worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    },
                    MenuOptionPriority.High, null, clickedPawn);
            }
        }
    }
}
