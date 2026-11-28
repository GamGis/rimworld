using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MechanoidMilk
{
    public class FloatMenuProvider_DrinkMilkFromMech : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override bool SelectedPawnValid(Pawn pawn, FloatMenuContext context)
        {
            return base.SelectedPawnValid(pawn, context)
                && pawn != null
                && pawn.Spawned
                && !pawn.Dead
                && !pawn.Downed
                && pawn.Faction == Faction.OfPlayer
                && pawn.RaceProps != null
                && pawn.RaceProps.Humanlike
                && !pawn.RaceProps.IsMechanoid
                && pawn.needs?.food != null;
        }

        public override bool TargetPawnValid(Pawn target, FloatMenuContext context)
        {
            return base.TargetPawnValid(target, context)
                && MechMilkInteractionUtility.CanDrinkNow(context.FirstSelectedPawn, target);
        }

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn drinker = context.FirstSelectedPawn;
            if (!MechMilkInteractionUtility.CanDrinkNow(drinker, clickedPawn))
                yield break;

            string label = "MechMilk_DrinkDirect".Translate(clickedPawn.LabelShortCap);
            if (!drinker.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(
                    label + ": " + "NoPath".Translate().CapitalizeFirst(),
                    null);
                yield break;
            }

            if (!drinker.CanReserve(clickedPawn, 1, -1, null, false))
            {
                yield return new FloatMenuOption(
                    label + ": " + "Reserved".Translate().CapitalizeFirst(),
                    null);
                yield break;
            }

            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption(label, delegate
                {
                    if (!MechMilkInteractionUtility.CanDrinkNow(drinker, clickedPawn)
                        || !drinker.CanReserveAndReach(
                            clickedPawn,
                            PathEndMode.Touch,
                            Danger.Deadly,
                            1,
                            -1,
                            null,
                            false))
                    {
                        return;
                    }

                    Job drinkJob = JobMaker.MakeJob(
                        DefDatabase<JobDef>.GetNamed("DrinkMilkFromMech"),
                        clickedPawn);
                    drinker.jobs.TryTakeOrderedJob(drinkJob);
                }),
                drinker,
                clickedPawn);
        }
    }
}
