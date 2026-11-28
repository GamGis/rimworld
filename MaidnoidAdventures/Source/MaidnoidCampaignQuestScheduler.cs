using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;
using VEF.Storyteller;

namespace MaidnoidAdventures
{
    /// <summary>
    /// MA 캠페인 퀘스트의 예약 확인과 개발자 즉시 발행을 한곳에서 맡는다.
    /// 정상 진행은 VEF의 선행 조건과 MA 시나리오 게이트를 그대로 거치며,
    /// 개발자 기능만 이미 잡힌 대기 시간을 현재 틱으로 당긴다.
    /// </summary>
    internal static class MaidnoidCampaignQuestScheduler
    {
        private const string MainCampaignDefName =
            "MaidnoidAdventures_MainCampaign";

        internal static bool IsActiveOrPending(string questDefName)
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    questDefName);
            return questDef != null && IsActiveOrPending(questDef);
        }

        internal static bool EnsureScheduled(string questDefName)
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    questDefName);
            if (questDef == null)
            {
                return false;
            }

            if (IsActiveOrPending(questDef))
            {
                return true;
            }

            GameComponent_QuestChains chains = GetQuestChains();
            return chains != null && chains.TryScheduleQuest(questDef);
        }

        /// <summary>
        /// VEF가 임무 완료 순간의 한 차례 예약을 놓쳐도 캠페인이 영구히
        /// 멈추지 않도록, MA 메인 캠페인 후보만 다시 예약한다. 실제 선행
        /// 임무·마일스톤·메크링크 판정과 도착 지연은 기존 VEF/MA 게이트가
        /// 그대로 소유한다.
        /// </summary>
        internal static void ReconcileEligibleCampaignQuests()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            GameComponent_QuestChains chains = GetQuestChains();
            if (progress?.IsScenario != true || chains == null)
            {
                return;
            }

            List<QuestScriptDef> ordered = GetOrderedCampaignQuests();
            for (int index = 0; index < ordered.Count; index++)
            {
                QuestScriptDef candidate = ordered[index];
                if (IsActiveOrPending(candidate))
                {
                    continue;
                }

                try
                {
                    chains.TryScheduleQuest(candidate);
                }
                catch (Exception exception)
                {
                    Log.Error(
                        "[MaidnoidAdventures] Failed to reconcile campaign "
                        + "quest " + candidate.defName + ": " + exception);
                }
            }
        }

        /// <summary>
        /// 같은 arrivalGroup 편들이 함께 VEF 대기열에 있으면 도착 시각을
        /// 가장 이른 쪽으로 맞춘다. 도착 지연을 편마다 따로 뽑기 때문에
        /// 동시에 열린다고 안내한 편들이 몇 시간씩 어긋나는 것을 막는다.
        /// </summary>
        internal static void AlignGroupedArrivals()
        {
            List<FutureQuestInfo> pending = GetQuestChains()?.futureQuests;
            if (pending == null || pending.Count < 2)
            {
                return;
            }

            Dictionary<string, int> earliest = null;
            for (int index = 0; index < pending.Count; index++)
            {
                FutureQuestInfo info = pending[index];
                string group = GetArrivalGroup(info);
                if (group == null)
                {
                    continue;
                }

                if (earliest == null)
                {
                    earliest = new Dictionary<string, int>();
                }

                if (!earliest.TryGetValue(group, out int tick)
                    || info.tickToFire < tick)
                {
                    earliest[group] = info.tickToFire;
                }
            }

            if (earliest == null)
            {
                return;
            }

            for (int index = 0; index < pending.Count; index++)
            {
                FutureQuestInfo info = pending[index];
                string group = GetArrivalGroup(info);
                if (group != null
                    && earliest.TryGetValue(group, out int tick))
                {
                    info.tickToFire = tick;
                }
            }
        }

        private static string GetArrivalGroup(FutureQuestInfo info)
        {
            // MTB로 도는 예약은 정해진 도착 시각이 없으니 맞추지 않는다.
            if (info?.questDef == null || info.tickToFire <= 0
                || info.mtbDays > 0f)
            {
                return null;
            }

            string group = info.questDef
                .GetModExtension<MaidnoidScenarioQuestExtension>()
                ?.arrivalGroup;
            return group.NullOrEmpty() ? null : group;
        }

        internal static bool TryForceNext(
            out QuestScriptDef issuedQuest,
            out string failureReason)
        {
            issuedQuest = null;
            failureReason = null;

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true)
            {
                failureReason = "시나리오 모드 저장이 아닙니다.";
                return false;
            }

            GameComponent_QuestChains chains = GetQuestChains();
            if (chains == null)
            {
                failureReason = "VEF 퀘스트 체인 상태를 찾지 못했습니다.";
                return false;
            }

            List<QuestScriptDef> ordered = GetOrderedCampaignQuests();
            FutureQuestInfo pending = chains.futureQuests
                ?.Where(info => IsCampaignQuest(info?.questDef))
                .OrderBy(info => GetSortKey(info.questDef))
                .FirstOrDefault();
            if (pending != null)
            {
                issuedQuest = pending.questDef;
                if (TryFireNow(chains, pending))
                {
                    return true;
                }

                failureReason = "예약된 다음 임무의 현재 발행 조건을 충족하지 못했습니다: "
                    + GetDisplayName(issuedQuest);
                return false;
            }

            for (int index = 0; index < ordered.Count; index++)
            {
                QuestScriptDef candidate = ordered[index];
                bool scheduled;
                try
                {
                    scheduled = chains.TryScheduleQuest(candidate);
                }
                catch (Exception exception)
                {
                    Log.Error(
                        "[MaidnoidAdventures] Failed to schedule the next "
                        + "campaign quest " + candidate.defName + ": "
                        + exception);
                    failureReason = "다음 임무 예약 중 오류가 발생했습니다: "
                        + GetDisplayName(candidate);
                    return false;
                }

                if (!scheduled)
                {
                    continue;
                }

                issuedQuest = candidate;
                if (IsActive(candidate) || WasRegistered(chains, candidate))
                {
                    return true;
                }

                FutureQuestInfo scheduledInfo = chains.futureQuests
                    ?.FirstOrDefault(info => info?.questDef == candidate);
                if (scheduledInfo != null
                    && TryFireNow(chains, scheduledInfo))
                {
                    return true;
                }

                failureReason = "다음 임무를 예약했지만 즉시 생성하지 못했습니다: "
                    + GetDisplayName(candidate);
                return false;
            }

            failureReason = "현재 진행 상태에서 발행할 다음 MA 임무가 없습니다.";
            return false;
        }

        internal static string GetDisplayName(QuestScriptDef questDef)
        {
            if (questDef == null)
            {
                return "알 수 없는 임무";
            }

            string number = questDef
                .GetModExtension<MaidnoidQuestDisplayNameExtension>()
                ?.number;
            return number.NullOrEmpty()
                ? questDef.defName
                : number + " " + questDef.defName;
        }

        private static GameComponent_QuestChains GetQuestChains()
        {
            return Current.Game?.GetComponent<GameComponent_QuestChains>();
        }

        private static bool IsActiveOrPending(QuestScriptDef questDef)
        {
            if (IsActive(questDef))
            {
                return true;
            }

            List<FutureQuestInfo> pending = GetQuestChains()?.futureQuests;
            return pending != null
                && pending.Any(info => info?.questDef == questDef);
        }

        private static bool IsActive(QuestScriptDef questDef)
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            return quests != null
                && quests.Any(quest => quest?.root == questDef
                    && quest.State == QuestState.Ongoing);
        }

        private static bool WasRegistered(
            GameComponent_QuestChains chains,
            QuestScriptDef questDef)
        {
            return chains.quests != null
                && chains.quests.Any(info => info?.questDef == questDef);
        }

        private static bool TryFireNow(
            GameComponent_QuestChains chains,
            FutureQuestInfo pending)
        {
            if (pending == null || pending.questDef == null)
            {
                return false;
            }

            int currentTick = Find.TickManager?.TicksGame ?? 1;
            pending.tickToFire = Math.Max(1, currentTick);
            pending.mtbDays = 0f;

            bool fired;
            try
            {
                fired = pending.TryFire();
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[MaidnoidAdventures] Failed to fire the pending "
                    + "campaign quest " + pending.questDef.defName + ": "
                    + exception);
                return false;
            }
            if (fired)
            {
                chains.futureQuests.Remove(pending);
            }

            return fired
                && (IsActive(pending.questDef)
                    || WasRegistered(chains, pending.questDef));
        }

        private static List<QuestScriptDef> GetOrderedCampaignQuests()
        {
            return DefDatabase<QuestScriptDef>.AllDefsListForReading
                .Where(IsCampaignQuest)
                .OrderBy(GetSortKey)
                .ThenBy(def => def.defName)
                .ToList();
        }

        private static bool IsCampaignQuest(QuestScriptDef questDef)
        {
            if (questDef?.GetModExtension<
                    MaidnoidScenarioQuestExtension>() == null)
            {
                return false;
            }

            QuestChainExtension chain =
                questDef.GetModExtension<QuestChainExtension>();
            return chain?.questChainDef?.defName == MainCampaignDefName;
        }

        private static int GetSortKey(QuestScriptDef questDef)
        {
            string number = questDef
                ?.GetModExtension<MaidnoidQuestDisplayNameExtension>()
                ?.number;
            if (number.NullOrEmpty())
            {
                return int.MaxValue;
            }

            string[] pieces = number.Split('-');
            if (pieces.Length != 2)
            {
                return int.MaxValue - 1;
            }

            int chapter;
            if (!int.TryParse(pieces[0], out chapter))
            {
                chapter = pieces[0].Equals(
                    "P",
                    StringComparison.OrdinalIgnoreCase)
                    ? 100
                    : 99;
            }

            int part;
            string suffix = pieces[1];
            if (int.TryParse(suffix, out part))
            {
                return chapter * 1000 + part;
            }

            if (suffix.StartsWith("S", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(suffix.Substring(1), out int sideStory))
            {
                return chapter * 1000 + 900 + sideStory;
            }

            int numericPrefixLength = 0;
            while (numericPrefixLength < suffix.Length
                && char.IsDigit(suffix[numericPrefixLength]))
            {
                numericPrefixLength++;
            }

            if (numericPrefixLength > 0
                && int.TryParse(
                    suffix.Substring(0, numericPrefixLength),
                    out int numericPrefix))
            {
                int letterOffset = numericPrefixLength < suffix.Length
                    ? char.ToUpperInvariant(suffix[numericPrefixLength])
                        - 'A' + 1
                    : 0;
                return chapter * 1000 + numericPrefix * 10
                    + Math.Max(0, letterOffset);
            }

            return chapter * 1000 + 999;
        }
    }

    internal static class MaidnoidCampaignQuestDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "바로 다음 임무 불러오기",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ForceNextQuest()
        {
            bool issued = MaidnoidCampaignQuestScheduler.TryForceNext(
                out QuestScriptDef questDef,
                out string failureReason);
            Messages.Message(
                issued
                    ? "다음 임무를 불러왔습니다: "
                        + MaidnoidCampaignQuestScheduler
                            .GetDisplayName(questDef)
                    : failureReason,
                issued
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                historical: false);
        }
    }
}
