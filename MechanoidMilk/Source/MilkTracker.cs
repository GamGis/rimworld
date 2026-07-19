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

        public void RecordMilking(Pawn mech)
        {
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

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref lastMilkedTick, "lastMilkedTick", LookMode.Value, LookMode.Value);
            if (lastMilkedTick == null)
                lastMilkedTick = new Dictionary<int, int>();
        }
    }
}
