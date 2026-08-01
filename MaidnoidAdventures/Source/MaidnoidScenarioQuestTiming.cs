using RimWorld;
using VEF.Storyteller;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidScenarioQuestTiming
    {
        public const int MinimumArrivalDelayTicks = 600;
        public const int MaximumArrivalDelayTicks = 1800;
        private const int VefFutureQuestPollIntervalTicks = 60;

        private static bool applied;

        public static void Apply()
        {
            if (applied)
            {
                return;
            }

            applied = true;
            // VEF checks FutureQuestInfo every 60 ticks and fires on the
            // first poll after tickToFire. Reserve one poll interval at
            // the upper end so the visible arrival never exceeds 1,800.
            var delayRange = new IntRange(
                MinimumArrivalDelayTicks,
                MaximumArrivalDelayTicks
                    - VefFutureQuestPollIntervalTicks);

            foreach (QuestScriptDef quest
                in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                MaidnoidScenarioQuestExtension scenario =
                    quest.GetModExtension<
                        MaidnoidScenarioQuestExtension>();
                QuestChainExtension chain =
                    quest.GetModExtension<QuestChainExtension>();
                if (scenario == null || chain == null)
                {
                    continue;
                }

                bool followsSuccessfulQuest =
                    chain.conditionSucceedQuests?.Count > 0
                    || chain.conditionSucceedQuestsCount?.Count > 0;
                if (followsSuccessfulQuest)
                {
                    chain.ticksSinceSucceed = delayRange;
                    continue;
                }

                // The first chapter has no predecessor and should still
                // respond immediately when its mechlink gate opens.
                // Milestone-only missions are later branches, so delay
                // their first issue through VEF's save-backed queue.
                if (scenario.requiredMilestone != MaidnoidMilestone.None
                    || scenario.requiredMilestones?.Count > 0)
                {
                    chain.delayTicksAfterTriggering = delayRange;
                }
            }
        }
    }
}
