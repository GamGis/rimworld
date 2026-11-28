using System.Collections.Generic;
using Verse;

namespace MechanoidMilk
{
    public class MilkTracker : GameComponent
    {
        private Dictionary<int, int> lastMilkedTick = new Dictionary<int, int>();

        public MilkTracker(Game game) : base()
        {
        }

        public static MilkTracker Get => Current.Game?.GetComponent<MilkTracker>();

        public bool CanBeMilked(Pawn mech)
        {
            if (mech == null || mech.Dead || mech.Downed)
                return false;

            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            if (entry == null)
                return false;

            if (!lastMilkedTick.ContainsKey(mech.thingIDNumber))
                return true;

            int ticksSinceMilked = Find.TickManager.TicksGame - lastMilkedTick[mech.thingIDNumber];
            return ticksSinceMilked >= entry.EffectiveIntervalTicks;
        }

        /// <summary>
        /// Collects a completed batch and starts the next production interval.
        /// </summary>
        public int TakeAllAvailableMilk(Pawn mech)
        {
            if (mech == null || !CanBeMilked(mech))
                return 0;

            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            if (entry == null)
                return 0;

            lastMilkedTick[mech.thingIDNumber] = Find.TickManager.TicksGame;
            return entry.EffectiveMilkAmount;
        }

        /// <summary>
        /// True when at least one third of the production cycle is available to drink.
        /// </summary>
        public bool CanDrinkOneUnit(Pawn mech)
        {
            if (mech == null || mech.Dead || mech.Downed)
                return false;

            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            if (entry == null)
                return false;

            return GetAvailableProgressTicks(mech, entry) >= GetDirectDrinkCostTicks(entry);
        }

        /// <summary>
        /// Consumes one third of the current production progress. A full meter therefore
        /// supports three immediate drinks without any separate partial-batch state.
        /// </summary>
        public bool TryConsumeOneMilk(Pawn mech)
        {
            if (mech == null || mech.Dead || mech.Downed)
                return false;

            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            if (entry == null)
                return false;

            int availableTicks = GetAvailableProgressTicks(mech, entry);
            int drinkCostTicks = GetDirectDrinkCostTicks(entry);
            if (availableTicks < drinkCostTicks)
                return false;

            int remainingTicks = availableTicks - drinkCostTicks;
            lastMilkedTick[mech.thingIDNumber] = Find.TickManager.TicksGame - remainingTicks;
            return true;
        }

        public void RecordMilking(Pawn mech)
        {
            if (mech == null)
                return;

            lastMilkedTick[mech.thingIDNumber] = Find.TickManager.TicksGame;
        }

        public float GetMilkProgress(Pawn mech)
        {
            MilkEntry entry = MilkRegistry.GetEntry(mech.def);
            if (entry == null) return 0f;

            if (!lastMilkedTick.ContainsKey(mech.thingIDNumber))
                return 1f;

            int ticksSinceMilked = Find.TickManager.TicksGame - lastMilkedTick[mech.thingIDNumber];
            return (float)ticksSinceMilked / entry.EffectiveIntervalTicks;
        }

        private int GetAvailableProgressTicks(Pawn mech, MilkEntry entry)
        {
            if (mech == null || entry == null)
                return 0;

            if (!lastMilkedTick.TryGetValue(mech.thingIDNumber, out int lastTick))
                return entry.EffectiveIntervalTicks;

            int elapsed = Find.TickManager.TicksGame - lastTick;
            return elapsed < 0
                ? 0
                : System.Math.Min(elapsed, entry.EffectiveIntervalTicks);
        }

        private static int GetDirectDrinkCostTicks(MilkEntry entry)
        {
            return System.Math.Max(1, entry.EffectiveIntervalTicks / 3);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref lastMilkedTick, "lastMilkedTick", LookMode.Value, LookMode.Value);
            if (lastMilkedTick == null)
                lastMilkedTick = new Dictionary<int, int>();
        }
    }
}
