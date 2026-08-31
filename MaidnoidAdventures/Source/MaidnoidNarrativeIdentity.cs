using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// 차체 Def와 서사 속 인격을 분리한다.
    /// </summary>
    ///
    /// 시나리오의 결전 성능 통합은 새 기체를 영입하는 일이 아니라, 이미 함께한
    /// 오리지널 기체가 결전형 차체·능력·외형을 얻는 개장이다. 전투 사양을 기준으로
    /// 페르소나와 호감도 대사를 고르면 관계의 주체가 갑자기 다른 인물처럼 바뀐다.
    /// 이 해석을 쓰는 모든 시스템은 여기서 같은 서사 Def를 받는다.
    internal static class MaidnoidNarrativeIdentity
    {
        private const string SortieLionDefName = "Mech_Sortie";
        private const string SortieBusterDefName = "Mech_SortieBuster";
        private const string AzurtrailDefName = "Mech_Azurtrail";
        private const string DaggerRavenDefName = "Mech_DARaven";

        public static string ProfileDefNameFor(Pawn pawn)
        {
            string defName = pawn?.def?.defName;
            if (defName != SortieBusterDefName
                && defName != DaggerRavenDefName)
            {
                return defName;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true || !progress.IsOriginal(pawn))
            {
                return defName;
            }

            return defName == SortieBusterDefName
                ? SortieLionDefName
                : AzurtrailDefName;
        }
    }
}
