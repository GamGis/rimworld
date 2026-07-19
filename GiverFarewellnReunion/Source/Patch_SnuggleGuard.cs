using System;
using System.Reflection;
using HarmonyLib;
using Verse.AI;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// giver 모드의 WB_JobGiver_Snuggle.TryGiveJob 이 스너글 대상이 없을 때
    /// MinBy 를 빈 시퀀스에 호출해 InvalidOperationException("Sequence contains no elements")로
    /// 터지는 버그를 Finalizer로 삼킨다. 예외 발생 시 그냥 job 없음(null)으로 처리 →
    /// 기버는 이번 틱에 스너글을 건너뛰고 다른 행동으로 넘어간다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_SnuggleGuard
    {
        static bool Prepare()
        {
            // 대상 메서드가 존재할 때만 패치 (giver 모드 없거나 구조 바뀌면 자동 무시)
            return AccessTools.Method("seekiworks_GiverTheColonyHelper.WB_JobGiver_Snuggle:TryGiveJob") != null;
        }

        static MethodBase TargetMethod()
        {
            return AccessTools.Method("seekiworks_GiverTheColonyHelper.WB_JobGiver_Snuggle:TryGiveJob");
        }

        static Exception Finalizer(Exception __exception, ref Job __result)
        {
            if (__exception != null) __result = null; // 예외 삼키고 job 없음 처리
            return null;
        }
    }
}
