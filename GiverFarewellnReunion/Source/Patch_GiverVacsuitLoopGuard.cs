using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GiverFarewellnReunion
{
    // Giver 본체의 진공복 자동 착용이 무한 작업 반복에 빠지는 것을 막는다.
    //
    // [증상]
    //   `WB_Giver started 10 jobs in one tick. newJob=Wear ...` 오류가 뜨고
    //   같은 헬멧을 대상으로 한 Wear 작업 열 개가 한 틱에 쌓인다.
    //
    // [원인]
    //   `WB_JobGiver_VacsuitApparel` 이 헬멧을 고를 때 금지 여부를 보지 않는다.
    //   `JobDriver_Wear` 는 대상이 금지·파괴 상태면 첫 toil 에서 곧바로 실패하는데,
    //   job giver 는 다음 틱에 같은 헬멧을 또 고른다. 이 순환이 림월드의
    //   한 틱 열 개 제한에 걸린다. 습격 드랍이나 캐러밴 짐에서 나온 헬멧은
    //   기본적으로 금지 상태로 떨어지므로 재현이 어렵지 않다.
    //
    // [처리]
    //   작업이 즉시 실패할 것이 확실한 경우에만 그 작업을 취소한다. 실패할
    //   작업을 취소하는 것이라 실제로 잃는 행동은 없다. 다만 진공에서 헬멧을
    //   못 쓰는 상황 자체는 위험하므로, 원인이 된 물건을 로그에 한 번 남겨
    //   플레이어가 금지를 풀 수 있게 한다.
    [StaticConstructorOnStartup]
    public static class Patch_GiverVacsuitLoopGuard
    {
        private const string JobGiverTypeName =
            "seekiworks_GiverTheColonyHelper.WB_JobGiver_VacsuitApparel";

        private const string OurHarmonyId =
            "gamgis.giverfarewellnreunion.vacsuitloopguard";

        // 같은 물건으로 계속 로그를 찍지 않는다. 순환 자체가 초당 수십 번이라
        // 알림을 그대로 흘리면 원래 오류만큼 시끄러워진다.
        private static readonly HashSet<int> ReportedThings = new HashSet<int>();

        static Patch_GiverVacsuitLoopGuard()
        {
            LongEventHandler.ExecuteWhenFinished(Install);
        }

        private static void Install()
        {
            Type jobGiverType = AccessTools.TypeByName(JobGiverTypeName);
            if (jobGiverType == null)
            {
                // Giver 본체가 없거나 이름이 바뀌었다. 할 일이 없다.
                return;
            }

            MethodInfo target = AccessTools.Method(jobGiverType, "TryGiveJob");
            if (target == null)
            {
                Log.Warning(
                    "[GiverFarewellnReunion] 진공복 작업 순환 가드를 걸 대상을 "
                    + "찾지 못했습니다. 기버의 다른 기능은 영향받지 않습니다.");
                return;
            }

            try
            {
                new Harmony(OurHarmonyId).Patch(
                    target,
                    postfix: new HarmonyMethod(
                        typeof(Patch_GiverVacsuitLoopGuard),
                        nameof(TryGiveJobPostfix)));
            }
            catch (Exception e)
            {
                Log.Warning(
                    "[GiverFarewellnReunion] 진공복 작업 순환 가드 설치 실패: "
                    + e.Message);
            }
        }

        private static void TryGiveJobPostfix(ref Job __result, Pawn pawn)
        {
            if (__result == null || pawn == null)
            {
                return;
            }

            Thing target = __result.targetA.Thing;
            if (target == null)
            {
                return;
            }

            string reason = BlockReason(pawn, target);
            if (reason == null)
            {
                return;
            }

            Report(pawn, target, reason);
            __result = null;
        }

        // `JobDriver_Wear` 가 첫 toil 에서 곧바로 실패하는 조건만 본다.
        // 여기서 통과한 작업은 원래대로 진행시킨다.
        private static string BlockReason(Pawn pawn, Thing target)
        {
            if (target.Destroyed)
            {
                return "파괴됨";
            }

            if (target.IsForbidden(pawn))
            {
                return "금지됨";
            }

            if (!pawn.CanReserveAndReach(
                    target,
                    PathEndMode.ClosestTouch,
                    Danger.Deadly))
            {
                return "닿을 수 없거나 이미 예약됨";
            }

            return null;
        }

        private static void Report(Pawn pawn, Thing target, string reason)
        {
            if (!ReportedThings.Add(target.thingIDNumber))
            {
                return;
            }

            Log.Message(
                "[GiverFarewellnReunion] " + pawn.LabelShortCap + "(이)가 "
                + target.LabelCap + "(을)를 입지 못해 작업이 반복되고 있어 "
                + "가드가 취소했습니다. 사유: " + reason
                + ". 진공에서는 위험할 수 있으니 이 물건의 상태를 확인하세요.");
        }
    }
}
