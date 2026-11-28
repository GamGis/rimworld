using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using VEF.Storyteller;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 현장이 사라지면 더는 끝낼 수 없는 현장 임무에 붙인다.
    ///
    /// 바닐라 현장 임무는 `site.Destroyed` 신호에서 실패로 끝나지만 MA 현장 임무에는 그
    /// 노드가 없었다. 목표를 끝내지 않고 현장을 떠나면 지도와 현장이 함께 지워지고, 임무는
    /// 대상 없이 진행 중으로 남아 본편 연결이 영구히 막혔다. 기록 장치를 들고 나와야
    /// 끝나는 0장 5편처럼 현장 밖에서 완료되는 임무에는 붙이지 않는다.
    /// </summary>
    public sealed class MaidnoidSiteLossFailExtension : DefModExtension
    {
    }

    /// <summary>
    /// 표시된 임무의 현장이 사라졌는지 짧은 간격으로 확인해 실패로 끝낸다. 신호가 아니라
    /// 상태를 보므로, 이 처리가 생기기 전에 이미 멈춘 저장도 불러오는 즉시 풀린다.
    /// 본편 임무는 <see cref="MaidnoidScenarioQuestTiming"/>이 켜 둔 실패 재발행으로
    /// 1~2일 뒤 새 현장과 함께 다시 도착한다.
    /// </summary>
    public sealed class MaidnoidSiteLossWorldComponent : WorldComponent
    {
        private const int CheckIntervalTicks = 250;

        private static readonly FieldInfo SpawnedField =
            AccessTools.Field(typeof(QuestPart_SpawnWorldObject), "spawned");

        public MaidnoidSiteLossWorldComponent(World world)
            : base(world)
        {
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (Find.TickManager == null
                || Find.TickManager.TicksGame % CheckIntervalTicks != 0
                || Find.QuestManager == null)
            {
                return;
            }

            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            List<Quest> lost = null;
            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest == null
                    || quest.State != QuestState.Ongoing
                    || quest.root?.GetModExtension<
                        MaidnoidSiteLossFailExtension>() == null
                    || !SiteLost(quest))
                {
                    continue;
                }

                (lost ??= new List<Quest>()).Add(quest);
            }

            if (lost == null)
            {
                return;
            }

            // 순회가 끝난 뒤에 끝낸다. 실패 처리와 재발행 예약이 퀘스트 목록을 바꿀 수 있다.
            for (int index = 0; index < lost.Count; index++)
            {
                FailForLostSite(lost[index]);
            }
        }

        private static bool SiteLost(Quest quest)
        {
            bool anySite = false;
            List<QuestPart> parts = quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                QuestPart part = parts[index];

                // 해킹을 마친 뒤 대화나 보고만 남은 임무는 현장이 없어도 끝날 수 있다.
                if (part is QuestPart_MaidnoidHackObjective hack
                    && hack.IsCompleted)
                {
                    return false;
                }

                if (!(part is QuestPart_SpawnWorldObject spawn))
                {
                    continue;
                }

                // 아직 현장을 띄우지 않은 임무(브리핑 대기 등)는 건드리지 않는다.
                if (SpawnedField != null
                    && SpawnedField.GetValue(spawn) is bool spawned
                    && !spawned)
                {
                    return false;
                }

                if (spawn.worldObject != null && !spawn.worldObject.Destroyed)
                {
                    return false;
                }

                anySite = true;
            }

            return anySite;
        }

        private static void FailForLostSite(Quest quest)
        {
            if (quest.State != QuestState.Ongoing)
            {
                return;
            }

            bool regrants = quest.root?.GetModExtension<QuestChainExtension>()
                ?.grantAgainOnFailure == true;
            string text = "MaidnoidAdventures_SiteLost_Text".Translate(quest.name);
            if (regrants)
            {
                text += "\n\n" + "MaidnoidAdventures_SiteLost_Regrant".Translate();
            }

            Find.LetterStack?.ReceiveLetter(
                "MaidnoidAdventures_SiteLost_Label".Translate(quest.name),
                text,
                LetterDefOf.NegativeEvent,
                LookTargets.Invalid,
                null,
                quest);
            quest.End(QuestEndOutcome.Fail, false);
        }
    }
}
