using RimWorld;
using VEF.Storyteller;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidScenarioQuestTiming
    {
        // 인게임 6~12시간(2,500틱 = 1시간). 종전 값은 600~1,800틱, 즉 15~42분이었는데
        // 1배속 실시간으로 10~30초에 불과해 완료 레터와 새 임무 레터가 사실상 동시에 도착했다.
        // 앞 임무를 정리하고 한숨 돌린 뒤 다음 임무가 오도록 하루 안쪽에서 확실히 벌린다.
        public const int MinimumArrivalDelayTicks = 15000;
        public const int MaximumArrivalDelayTicks = 30000;
        public const float MinimumFailureRetryDays = 1f;
        public const float MaximumFailureRetryDays = 2f;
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
            // the upper end so the visible arrival never exceeds the
            // configured 30,000-tick maximum.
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

                // Main campaign quests are one-shot on success, but a failed
                // attempt must never permanently lock the chain. VEF queues a
                // fresh quest instance, so no old site or reward state is reused.
                if (!chain.isRepeatable)
                {
                    chain.grantAgainOnFailure = true;
                    chain.daysUntilGrantAgainOnFailure = new FloatRange(
                        MinimumFailureRetryDays,
                        MaximumFailureRetryDays);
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
