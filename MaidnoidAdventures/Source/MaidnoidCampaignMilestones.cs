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

        // 3장 마그나 포트리스 본선. 기존 아주르 값은 저장 호환을 위해
        // 그대로 두고 새 값만 뒤에 추가한다.
        MagnaSignalDetected = 439,
        MagnaContactEstablished = 440,
        MagnaBeaconRecovered = 441,
        MagnaSignalStabilized = 442,
        MagnaFieldTestCompleted = 443,
        MagnaChapterTwoCompleted = 444,

        // 4장 전선 임무의 명시적 보상. 아주르 병참 단계와 분리한다.
        SortieShieldSquadUnlocked = 510,
        // 3장 4편에서 원본 마그나 자동 합류와 모르건 회선을 허용한다.
        MagnaArrivalUnlocked = 511,
        // 4장 부관급 편제가 끝나기 전에는 5장 핵심 정보 거점이 열리지 않는다.
        LieutenantChapterCompleted = 512,

        // 병렬 P장: 중력구동기가 포착한 두 자매의 항로와 재집결.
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
        // 중력구동기 없이 비비안 군단까지 온 정착지는 두 자매를 직접 배양한다.
        MarinaGestationRouteOpened = 610,

        // 0장 외전: 낮은 사교 교섭으로 서브코어를 받지 못한 정착지의
        // 단발성 직접 연결 재심사. 선택 기록으로 중복 보상을 차단한다.
        VivianDirectLinkReviewAvailable = 700,
        VivianDirectLinkReviewRequested = 701,
        VivianDirectLinkReviewCompleted = 702,

        // 4장: 부관급 기체와 중형 편제. 기존 마일스톤의 저장값을
        // 건드리지 않고 후속 장 전용 상태를 별도 범위에 추가한다.
        GraceSignalDecoded = 800,
        GraceWorkshopRecovered = 801,
        SortieMediumPlanReady = 802,
        SortieLionettaProductionUnlocked = 803,
        CinderSignalDetected = 804,
        CinderGuardPostRecovered = 805,
        SortieThirtyfoxProductionUnlocked = 806,
        ChapterFourReportReady = 807,
        ChapterFourSecurityHeld = 808,

        // 5장: 두 세력의 자료를 합쳐 셰퍼디의 항적을 복원한다.
        DualIntelCompared = 809,
        SeniorArchiveRecovered = 810,
        TechReginaUnlocked = 811,
        MagellanProductionUnlocked = 812,
        MagellanReactivated = 813,
        ShepherdiTrailLocated = 814,
        ChapterFiveReportReady = 815,
        ChapterFiveBorderHeld = 816,

        // 6장: 물리적 원본 코어를 빈 차체에 설치한 뒤에만 셰퍼디와
        // 대거 레이븐의 최종 해금이 성립한다. 5-6 구버전의 조기 지급과
        // 구분하기 위한 저장 마일스톤이다.
        ShepherdiOriginalRestored = 817,

        // 회상 임무. 기체가 과거의 한 장면으로 들어갔다 나온다.
        // 900 번대를 회상 전용으로 비워 둔다. 아주르 회상도 여기에 들어온다.
        SortieTraumaOvercome = 900,

        // 본편 연결축 `회수 목록에 없는 이름`. 1,000 번대를 이 축 전용으로 둔다.
        //
        // 1장 10편의 완료 마일스톤은 2장 1편의 선행 조건이다. 나머지 연결축 편은
        // 다음 장을 막지 않고 각 장의 마지막 본편 뒤에 병렬로 열린다.
        ReturnRosterOpened = 1000,
        MagnaOwnershipDeclared = 1001,
        ReturnRosterFalseSignals = 1002,
        ReturnRosterConvoyResolved = 1003,

        // 4장 8편의 선택 목표. 장급 기체를 한 기도 데려가지 않고 수송대를 끊었을
        // 때만 기록한다. 다음 신 셴롱 후속대의 중화기 일부를 제외하는 단 하나의
        // 실제 효과에 쓴다.
        ReturnRosterConvoyCommanderFree = 1004,
        ReturnRosterTwoOffers = 1005,

        // 4장 8편 작전 지시(대화 선택지). 서약을 지키고 수송대를 끊으면 4장 9편
        // 신 셴롱 후속대가 ×0.70, 정보 지시를 고르면 같은 후속대가 강하 대신
        // 가장자리로 걸어 들어온다. 투입 지시는 4장 8편 안에서만 끝나 기록하지 않는다.
        ReturnRosterConvoyPledgeKept = 1006,
        ReturnRosterConvoyIntel = 1007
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

            // 솔티버스터는 코어 수집만으로 열리지 않는다. 1장 전선,
            // 개인 코어 복구, 회상 극복이 모두 끝난 뒤에만 허용한다.
            if (milestone == MaidnoidMilestone.SortieBusterUnlocked
                && !MaidnoidSortieTraumaProgression.CanUnlockBuster(this))
            {
                return false;
            }

            // 6장 도입 전 5-6 퀘스트 인스턴스는 이 두 마일스톤을 직접
            // 보유할 수 있다. XML을 고쳐도 이미 저장된 QuestPart는 남으므로,
            // 원본 코어 설치가 먼저 기록되지 않은 조기 지급은 경계에서 막는다.
            if ((milestone == MaidnoidMilestone.ShepherdiRecovered
                    || milestone == MaidnoidMilestone.DaggerRavenUnlocked)
                && !completedMilestones.Contains(
                    MaidnoidMilestone.ShepherdiOriginalRestored))
            {
                return false;
            }

            completedMilestones.Add(milestone);
            NotifyLoreMilestoneCompleted(milestone);
            MaidnoidSortieAbilityProgression.NotifyMilestoneCompleted(
                milestone);
            MagnaFortressArrivalAdapter.NotifyMilestoneCompleted(
                milestone);
            if (milestone == MaidnoidMilestone.VivianDossierTrialCompleted)
            {
                BeginVivianFieldAnalysisPreparation();
            }
            else if (milestone == MaidnoidMilestone.VivianFieldAnalysisCompleted)
            {
                // 0-3·0-4가 1권·3권으로 줄어 누적 10권 해금이 0장 안에 오지 않는다.
                // 비비안 사단 프로토콜은 첫 현장 분석을 마친 시점에 연다.
                MaidCorpsProtocolUtility.Progress?.UnlockVivianProtocol();
            }
            else if (milestone == MaidnoidMilestone.CampaignCompleted)
            {
                MaidnoidCampaignEndingUtility.DefeatLegacyFactions();
                MaidnoidCampaignMusicUtility.PlayGeography();
            }

            // 사단 완결은 그 사단 기체가 전원 해금되면 자동으로 열린다.
            // 여기서 재귀로 부르지 않고 목록을 받아 순차 처리한다.
            // 완결 마일스톤이 또 다른 완결의 전제가 되는 구조는 없지만,
            // 재진입을 만들지 않는 편이 나중에 목록이 늘어도 안전하다.
            List<MaidnoidMilestone> divisions =
                MaidnoidDivisionCompletion.NewlyCompletedDivisions(this);
            if (divisions != null)
            {
                for (int index = 0; index < divisions.Count; index++)
                {
                    MaidnoidMilestone division = divisions[index];
                    if (completedMilestones.Contains(division))
                    {
                        continue;
                    }

                    completedMilestones.Add(division);
                    MaidnoidSortieAbilityProgression.NotifyMilestoneCompleted(
                        division);
                    MagnaFortressArrivalAdapter.NotifyMilestoneCompleted(
                        division);
                }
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

                ReconcileLegacyShepherdiUnlocks();
                ReconcileLegacySortieUnlocks();
            }
        }

        private void ReconcileLegacySortieUnlocks()
        {
            if (!IsScenario
                || completedMilestones.Contains(
                    MaidnoidMilestone.SortieTraumaOvercome))
            {
                return;
            }

            // 초기 골격은 코어 열 개만으로 버스터를 지급했다. 이미 생산된
            // 폰은 건드리지 않고, 조기 해금 기록만 정상 조건으로 되돌린다.
            completedMilestones.Remove(
                MaidnoidMilestone.SortieBusterUnlocked);
            completedMilestones.Remove(
                MaidnoidMilestone.SortieDivisionComplete);
        }

        private void ReconcileLegacyShepherdiUnlocks()
        {
            if (!IsScenario
                || completedMilestones.Contains(
                    MaidnoidMilestone.ShepherdiOriginalRestored)
                || !completedMilestones.Contains(
                    MaidnoidMilestone.ShepherdiTrailLocated))
            {
                return;
            }

            completedMilestones.Remove(
                MaidnoidMilestone.ShepherdiRecovered);
            completedMilestones.Remove(
                MaidnoidMilestone.DaggerRavenUnlocked);
            completedMilestones.Remove(
                MaidnoidMilestone.AzurDivisionComplete);
            ClearPrematureShepherdiOriginalSlot();
        }

        internal void RollbackShepherdiRestoration()
        {
            completedMilestones.Remove(
                MaidnoidMilestone.ShepherdiOriginalRestored);
            completedMilestones.Remove(
                MaidnoidMilestone.ShepherdiRecovered);
            completedMilestones.Remove(
                MaidnoidMilestone.DaggerRavenUnlocked);
            completedMilestones.Remove(
                MaidnoidMilestone.AzurDivisionComplete);
            ClearPrematureShepherdiOriginalSlot();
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
