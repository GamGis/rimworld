using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MechLovers
{
    // 메카 우클릭 → 청혼하기.
    // 약혼(Fiance) 관계만 맺어주면 결혼식은 바닐라 GatheringWorker가 진행한다.
    public class FloatMenuOptionProvider_MechEngage : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker == null || clickedPawn == null) yield break;
            if (clickedPawn.RaceProps == null || !clickedPawn.RaceProps.IsMechanoid) yield break;
            if (clickedPawn.Faction != Faction.OfPlayer) yield break;
            if (worker.RaceProps == null || !worker.RaceProps.Humanlike || worker.RaceProps.IsMechanoid) yield break;

            AcceptanceReport report = MechWeddingUtil.CanEngage(worker, clickedPawn);
            string label = "MechLovers_Engage".Translate(clickedPawn.LabelShort);

            if (!report.Accepted)
            {
                if (report.Reason.NullOrEmpty()) yield break;

                yield return new FloatMenuOption(label + " (" + report.Reason + ")", null,
                    MenuOptionPriority.Low, null, clickedPawn);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                MechWeddingUtil.Engage(worker, clickedPawn);
            }, MenuOptionPriority.High, null, clickedPawn);
        }
    }
}
