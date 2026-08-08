using System.Collections.Generic;

namespace MaidnoidAdventures
{
    // 사단 완결은 직접 부여하지 않는다. 그 사단 기체가 전원 해금되면 자동으로 열린다.
    //
    // [왜 파생으로 두는가]
    //   사단 완결을 퀘스트 한 곳에서 주면 그 퀘스트가 어느 기체까지 포함하는지 다시 정해야 하고,
    //   애드온으로 기체가 늘 때마다 그 퀘스트를 고쳐야 한다.
    //   "전원 해금 = 완결"로 두면 아래 목록에 해금 마일스톤 한 줄만 추가하면 된다.
    //
    // [소속 기준]
    //   도감과 같은 기준을 쓴다. 기체가 어느 실버솔 패키지에서 왔는지로 사단을 가른다.
    //   실측한 아주르 사단 8기는 다음과 같다.
    //     Azurtrail, DARaven, Honeywing, Magellan, Phoenixia, Raidraven, Shepherdi, Shurike
    //   이 중 Raidraven 과 Phoenixia 는 완결 자체가 해금 조건이므로 전제에서 뺀다.
    //   완결의 보상이 완결의 조건이 되면 영영 열리지 않는다.
    internal static class MaidnoidDivisionCompletion
    {
        private sealed class Division
        {
            public readonly MaidnoidMilestone CompletionMilestone;
            public readonly MaidnoidMilestone[] Required;

            public Division(
                MaidnoidMilestone completionMilestone,
                params MaidnoidMilestone[] required)
            {
                CompletionMilestone = completionMilestone;
                Required = required;
            }
        }

        private static readonly Division[] Divisions =
        {
            // 라이언하트 사단. 솔티, 댄디라이언, 리오네타, 서티폭스, 솔티버스터.
            new Division(
                MaidnoidMilestone.SortieDivisionComplete,
                MaidnoidMilestone.SortieCorpsUnlocked,
                MaidnoidMilestone.SortieDandylionProductionUnlocked,
                MaidnoidMilestone.SortieLionettaProductionUnlocked,
                MaidnoidMilestone.SortieThirtyfoxProductionUnlocked,
                MaidnoidMilestone.SortieBusterUnlocked),

            // 아주르 사단. 레이드레이븐과 피닉시아는 완결 보상이라 전제에서 제외한다.
            new Division(
                MaidnoidMilestone.AzurDivisionComplete,
                MaidnoidMilestone.AzurCorpsUnlocked,
                MaidnoidMilestone.AzurProductionUnlocked,
                MaidnoidMilestone.AzurShurikeProductionUnlocked,
                MaidnoidMilestone.DaggerRavenUnlocked,
                MaidnoidMilestone.ShepherdiRecovered,
                MaidnoidMilestone.MagellanProductionUnlocked),
        };

        // 방금 완료된 마일스톤 때문에 새로 열리는 사단 완결이 있으면 돌려준다.
        //
        // 호출부가 `TryCompleteMilestone` 안이므로 여기서 다시 부여를 호출하면 재진입이 된다.
        // 그래서 부여하지 않고 목록만 돌려주고, 호출부가 순차로 처리하게 한다.
        public static List<MaidnoidMilestone> NewlyCompletedDivisions(
            MaidnoidCampaignWorldComponent campaign)
        {
            List<MaidnoidMilestone> result = null;
            if (campaign == null)
            {
                return null;
            }

            for (int index = 0; index < Divisions.Length; index++)
            {
                Division division = Divisions[index];
                if (campaign.HasMilestone(division.CompletionMilestone))
                {
                    continue;
                }

                bool all = true;
                for (int need = 0; need < division.Required.Length; need++)
                {
                    if (!campaign.HasMilestone(division.Required[need]))
                    {
                        all = false;
                        break;
                    }
                }

                if (!all)
                {
                    continue;
                }

                if (result == null)
                {
                    result = new List<MaidnoidMilestone>();
                }

                result.Add(division.CompletionMilestone);
            }

            return result;
        }
    }
}
