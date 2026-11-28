using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // ============================================================
    //  궤도 귀환 엔딩 검증용 디버그 액션
    //
    //  엔딩 조건은 마일스톤 두 개, 오리지널 명단 전원 생존, 필수 외전 전부 완료,
    //  그리고 열두 기체와의 호감도 100이다. 정상 플레이로 이 상태를 다시 만들려면
    //  캠페인을 통째로 다시 돌아야 해서 엔딩 연출 한 줄을 고치는 데도 비용이 크다.
    //
    //  `조건 채우기`는 데이터로 만들 수 있는 것만 채운다. 오리지널 기체 자체가
    //  없으면 그건 못 만들어 준다. 스폰까지 대신 하면 계보 기록과 감독자 연결이
    //  꼬여서 오히려 엔딩 판정이 이상해진다. 그래서 남은 것을 보고서로 보여 주고
    //  판단은 사람에게 넘긴다.
    //
    //  `즉시 시작`은 조건 검사를 건너뛰고 1막을 바로 연다. 연출과 대사만 보고
    //  싶을 때 쓴다.
    // ============================================================
    internal static class MaidnoidOrbitalReturnDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "엔딩 조건 채우기",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void FillEndingRequirements()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (!RequireScenario(progress))
            {
                return;
            }

            int milestones = 0;
            if (progress.TryCompleteMilestone(
                    MaidnoidMilestone.CampaignCompleted))
            {
                milestones++;
            }

            if (progress.TryCompleteMilestone(
                    MaidnoidMilestone.ShepherdiOriginalRestored))
            {
                milestones++;
            }

            int stories = 0;
            List<MaidnoidSideStoryDef> required = DefDatabase<
                    MaidnoidSideStoryDef>
                .AllDefsListForReading
                .Where(story => story.requiredForEnding)
                .ToList();
            for (int index = 0; index < required.Count; index++)
            {
                if (progress.TryCompleteSideStory(required[index]))
                {
                    stories++;
                }
            }

            int affinity = progress.FillEndingAffinityForDebug();

            MaidnoidOrbitalReturnReport report =
                progress.EvaluateOrbitalReturn();
            Messages.Message(
                "마일스톤 " + milestones + "개, 외전 " + stories
                + "개, 호감도 " + affinity + "기를 채웠습니다. "
                + (report.Ready
                    ? "엔딩 조건이 모두 충족됐습니다."
                    : "아직 남은 조건이 있습니다. 상태 창을 확인하세요."),
                report.Ready
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.CautionInput,
                historical: false);

            progress.OpenOrbitalReturnStatus();
        }

        [DebugAction(
            "Maidnoid Adventures",
            "엔딩 즉시 시작 (조건 무시)",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ForceStartEnding()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (!RequireScenario(progress))
            {
                return;
            }

            if (progress.OrbitalReturnPhase
                != MaidnoidOrbitalReturnPhase.None)
            {
                Messages.Message(
                    "이미 진행 중이거나 끝난 엔딩입니다. 현재 단계: "
                    + progress.OrbitalReturnPhase
                    + ". 되돌리려면 `엔딩 진행 초기화`를 쓰세요.",
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            progress.ForceBeginOrbitalReturnForDebug();
        }

        [DebugAction(
            "Maidnoid Adventures",
            "엔딩 준비 시간 건너뛰기",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SkipEndingWait()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (!RequireScenario(progress))
            {
                return;
            }

            if (!progress.SkipOrbitalReturnWaitForDebug())
            {
                Messages.Message(
                    "지금은 기다리는 중이 아닙니다. 현재 단계: "
                    + progress.OrbitalReturnPhase,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            Messages.Message(
                "준비 시간을 건너뛰었습니다.",
                MessageTypeDefOf.PositiveEvent,
                historical: false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "엔딩 진행 초기화",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ResetEnding()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (!RequireScenario(progress))
            {
                return;
            }

            progress.ResetOrbitalReturnForDebug();
            Messages.Message(
                "엔딩 진행을 초기화했습니다. 다시 시작할 수 있습니다.",
                MessageTypeDefOf.NeutralEvent,
                historical: false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "엔딩 상태 창 열기",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void OpenEndingStatus()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (!RequireScenario(progress))
            {
                return;
            }

            progress.OpenOrbitalReturnStatus();
        }

        private static bool RequireScenario(
            MaidnoidCampaignWorldComponent progress)
        {
            if (progress == null)
            {
                Messages.Message(
                    "캠페인 진행도를 찾지 못했습니다.",
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return false;
            }

            if (!progress.IsScenario)
            {
                Messages.Message(
                    "궤도 귀환 엔딩은 시나리오 모드 전용입니다.",
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return false;
            }

            return true;
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        /// <summary>
        /// 현재 지도에 있고 감독자가 붙은 엔딩 명단 기체의 호감도를 100으로 올린다.
        /// 기체가 없거나 감독자가 없으면 건너뛴다. 그건 데이터가 아니라 배치의
        /// 문제라 디버그 액션이 대신 만들어 줄 수 없다.
        /// </summary>
        internal int FillEndingAffinityForDebug()
        {
            MaidnoidAffinityWorldComponent affinity =
                MaidnoidAffinityUtility.Progress;
            if (affinity == null)
            {
                return 0;
            }

            int filled = 0;
            for (int index = 0;
                index < EndingAffinityLineages.Length;
                index++)
            {
                string lineageDefName = EndingAffinityLineages[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName
                        == lineageDefName);
                Pawn pawn = record?.Pawn;
                if (pawn == null
                    || !MaidnoidAffinityProfiles.TryGet(
                        pawn,
                        out MaidnoidAffinityProfile profile))
                {
                    continue;
                }

                Pawn controller = MechanitorUtility.GetOverseer(pawn);
                if (controller == null)
                {
                    continue;
                }

                if (affinity.SetAffinityForDebug(
                        profile,
                        pawn,
                        controller,
                        100))
                {
                    filled++;
                }
            }

            return filled;
        }

        /// <summary>
        /// 조건 검사를 건너뛰고 엔딩 1막을 연다. 연출과 대사만 확인할 때 쓴다.
        /// </summary>
        internal void ForceBeginOrbitalReturnForDebug()
        {
            ShowOrbitalReturnActOne();
        }

        /// <summary>준비 대기를 즉시 끝낸다.</summary>
        internal bool SkipOrbitalReturnWaitForDebug()
        {
            if (orbitalReturnPhase != MaidnoidOrbitalReturnPhase.Preparing
                || orbitalReturnDepartureTick < 0)
            {
                return false;
            }

            orbitalReturnDepartureTick = Find.TickManager?.TicksGame ?? 0;
            return true;
        }

        /// <summary>
        /// 엔딩 진행을 처음 상태로 되돌린다. 이미 끝난 엔딩도 다시 볼 수 있게
        /// 되돌리므로 디버그 전용이다.
        /// </summary>
        internal void ResetOrbitalReturnForDebug()
        {
            ResetOrbitalReturn();
        }
    }
}
