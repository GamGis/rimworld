using RimWorld;
using Verse;

namespace MechanoidMilk
{
    internal static class MechMilkInteractionUtility
    {
        internal static bool IsEligibleMilkSource(Pawn mech)
        {
            if (mech == null
                || !mech.Spawned
                || mech.Dead
                || mech.Downed
                || mech.RaceProps == null
                || !mech.RaceProps.IsMechanoid
                || mech.Faction != Faction.OfPlayer
                || mech.GetOverseer() == null
                || !MilkRegistry.IsMilkable(mech.def))
            {
                return false;
            }

            return !MechBabyCompat.IsMechBabyLoaded
                || !MechanoidMilkSettings.requireMotherhood
                || MechBabyCompat.HasMotherhood(mech);
        }

        internal static bool CanDrinkNow(Pawn drinker, Pawn mech)
        {
            if (drinker == null
                || !drinker.Spawned
                || drinker.Dead
                || drinker.Downed
                || drinker.Faction != Faction.OfPlayer
                || drinker.RaceProps == null
                || !drinker.RaceProps.Humanlike
                || drinker.RaceProps.IsMechanoid
                || drinker.needs?.food == null
                || !IsEligibleMilkSource(mech))
            {
                return false;
            }

            MilkTracker tracker = MilkTracker.Get;
            return tracker != null && tracker.CanDrinkOneUnit(mech);
        }

        internal static bool ApplyDirectDrink(Pawn drinker, Pawn mech)
        {
            if (!CanDrinkNow(drinker, mech))
                return false;

            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            ThingDef milkDef = entry?.MilkDef;
            MilkTracker tracker = MilkTracker.Get;
            if (milkDef == null || tracker == null || !tracker.TryConsumeOneMilk(mech))
                return false;

            Thing milk = ThingMaker.MakeThing(milkDef);
            milk.stackCount = 1;

            try
            {
                float nutritionWanted = milk.GetStatValue(StatDefOf.Nutrition);
                float nutritionGained = milk.Ingested(drinker, nutritionWanted);
                if (!drinker.Dead && drinker.needs?.food != null)
                {
                    drinker.needs.food.CurLevel += nutritionGained;
                    drinker.records?.AddTo(RecordDefOf.NutritionEaten, nutritionGained);
                }

                return true;
            }
            catch (System.Exception exception)
            {
                Log.ErrorOnce(
                    "[MechanoidMilk] Direct milk ingestion failed for "
                    + drinker.ToStringSafe() + " from " + mech.ToStringSafe() + ": " + exception,
                    Gen.HashCombineInt(drinker.thingIDNumber, mech.thingIDNumber));
                if (!milk.Destroyed)
                    milk.Destroy();
                return false;
            }
        }
    }
}
