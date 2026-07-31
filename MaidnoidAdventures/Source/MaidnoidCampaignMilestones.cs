using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    // 저장 호환을 위해 명시적 값을 사용한다. 새 항목은 기존 값 사이에 끼우지 않는다.
    public enum MaidnoidMilestone
    {
        None = 0,

        VivianCorpsUnlocked = 10,
        SortieCorpsUnlocked = 20,
        GravshipCommandChoiceUnlocked = 30,
        AzurCorpsUnlocked = 40,

        UnicaIntelRecovered = 50,
        ShenlongIntelRecovered = 60,
        ShepherdiRecovered = 70,
        CampaignCompleted = 80,

        SortieDivisionComplete = 110,
        SortieBusterUnlocked = 120,

        AzurDivisionComplete = 210,
        DaggerRavenUnlocked = 220,

        GraceRidgeUnlocked = 310,
        CinderChariotUnlocked = 320,

        CoreProductionUnlocked = 330,
        VivianProductionUnlocked = 340,
        SortieProductionUnlocked = 350,
        MarinaProductionUnlocked = 360,
        AzurProductionUnlocked = 370,
        AuroraProductionUnlocked = 380,

        VivianDossierTrialCompleted = 390,
        VivianFieldAnalysisRequested = 400,
        VivianFieldAnalysisCompleted = 410,
        VivianFinalPrimerCompleted = 420,
        SortieDandylionProductionUnlocked = 421,
        SortiePatrolCompleted = 422,
        SortieSupplyRelayCompleted = 423,
        SortieLocalFrontDeclared = 424,
        SortieRecoveryTeamDefeated = 425,
        SortieForemanCaptured = 426,
        SortieAftermathAnalyzed = 427,
        SortieFrontReportReady = 428,
        AzurContactUnlocked = 429,
        SortieFieldDeploymentCompleted = 430,

        AzurLinkEstablished = 431,
        AzurEmiRouteCleared = 432,
        AzurShepherdiTraceDecoded = 433,
        AzurToxicRouteCleared = 434,
        AzurNavigationLedgerDecoded = 435,
        AzurAirspaceReportReady = 436,
        AzurChapterTwoCompleted = 437,
        AzurShurikeProductionUnlocked = 438,

        // 3장 전선 임무의 명시적 보상. 아주르 병참 단계와 분리한다.
        SortieShieldSquadUnlocked = 510,
        // 3장 종료 및 4장 진입 때 원본 마그나 자동 합류를 다시 허용한다.
        MagnaArrivalUnlocked = 511,

        // 병렬 P장: 중력부양선 코어 교섭과 두 자매의 재집결.
        MarinaCoreContacted = 600,
        MarinaStormRecruited = 601,
        MarinaPhantomsailRecruited = 602,
        MarinaBothRecruited = 603,
        MarinaStormRecoveryMissionUnlocked = 604,
        MarinaPhantomsailRecoveryMissionUnlocked = 605,
        MarinaStormRecoverySiteCleared = 606,
        MarinaPhantomsailRecoverySiteCleared = 607,
        MarinaChapterPCompleted = 608,
        MarinaSeirenUnlocked = 609,

        // 0장 외전: 낮은 사교 교섭으로 서브코어를 받지 못한 정착지의
        // 단발성 직접 연결 재심사. 선택 기록으로 중복 보상을 차단한다.
        VivianDirectLinkReviewAvailable = 700,
        VivianDirectLinkReviewRequested = 701,
        VivianDirectLinkReviewCompleted = 702
    }

    internal static class MaidnoidCampaignUtility
    {
        public static MaidnoidCampaignWorldComponent Progress =>
            Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private List<MaidnoidMilestone> completedMilestones =
            new List<MaidnoidMilestone>();

        public IReadOnlyList<MaidnoidMilestone> CompletedMilestones =>
            completedMilestones;

        public bool HasMilestone(MaidnoidMilestone milestone)
        {
            return milestone != MaidnoidMilestone.None
                && completedMilestones.Contains(milestone);
        }

        public bool TryCompleteMilestone(MaidnoidMilestone milestone)
        {
            if (!IsScenario
                || milestone == MaidnoidMilestone.None
                || completedMilestones.Contains(milestone))
            {
                return false;
            }

            completedMilestones.Add(milestone);
            MaidnoidSortieAbilityProgression.NotifyMilestoneCompleted(
                milestone);
            if (milestone == MaidnoidMilestone.VivianDossierTrialCompleted)
            {
                BeginVivianFieldAnalysisPreparation();
            }

            ScheduleScenarioQuestReconciliation();
            return true;
        }

        private void ExposeMilestones()
        {
            Scribe_Collections.Look(
                ref completedMilestones,
                "maidnoidCampaignMilestones",
                LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (completedMilestones == null)
                {
                    completedMilestones = new List<MaidnoidMilestone>();
                }
                else
                {
                    var unique = new HashSet<MaidnoidMilestone>();
                    completedMilestones.RemoveAll(
                        milestone => milestone == MaidnoidMilestone.None
                            || !unique.Add(milestone));
                }
            }
        }
    }

    // 퀘스트 성공 신호를 저장 마일스톤으로 변환하는 유일한 경계다.
    // VEF는 퀘스트 결과·재발행을, MA는 영구 해금만 각각 소유한다.
    public sealed class QuestPart_MaidnoidCampaignMilestone : QuestPart
    {
        public string inSignalSuccess;
        public MaidnoidMilestone milestone;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);

            if (signal.tag == inSignalSuccess)
            {
                MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(milestone);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignalSuccess, "inSignalSuccess");
            Scribe_Values.Look(
                ref milestone,
                "milestone",
                MaidnoidMilestone.None);
        }
    }

    // XML QuestScriptDef에서도 같은 QuestPart를 추가할 수 있게 하는 얇은 노드다.
    public sealed class QuestNode_MaidnoidCampaignMilestone : QuestNode
    {
        public SlateRef<string> inSignalSuccess;
        public MaidnoidMilestone milestone;

        protected override bool TestRunInt(Slate slate)
        {
            return milestone != MaidnoidMilestone.None
                && !inSignalSuccess.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidCampaignMilestone
            {
                inSignalSuccess = QuestGenUtility.HardcodedSignalWithQuestID(
                    inSignalSuccess.GetValue(slate)),
                milestone = milestone
            };
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }
}
