using System.Reflection;
using HarmonyLib;
using Verse;

namespace GiverFarewellnReunion
{
    [StaticConstructorOnStartup]
    public static class HarmonyBootstrap
    {
        static HarmonyBootstrap()
        {
            new Harmony("gamgis.giverfarewellnreunion").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    /// <summary>
    /// 모드의 부활 차단 prefix(Patch_ResurrectionUtility.TryResurrect_Prefix) 자체를 패치한다.
    /// 우리 혈청이 동작 중(BypassActive)일 때만, 그 prefix가 'true(원본 실행)'를 반환하도록 강제 →
    /// 바닐라 ResurrectionUtility.TryResurrect 가 정상 실행되어 기버가 부활한다.
    /// 평소에는 손대지 않으므로 기버는 여전히 부활 불가 상태로 유지된다.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_NeutralizeGiverResurrectBlock
    {
        static MethodBase TargetMethod()
        {
            return AccessTools.Method("seekiworks_GiverTheColonyHelper.Patch_ResurrectionUtility:TryResurrect_Prefix");
        }

        // 원래 prefix의 반환값(= '원본 TryResurrect 를 실행할지') 을 __result 로 받아 덮어쓴다.
        static bool Prefix(ref bool __result)
        {
            if (GiverResurrect.BypassActive)
            {
                __result = true;  // 원본 부활 실행 허용
                return false;     // 모드의 차단 로직(원래 prefix 본문) 건너뜀
            }
            return true;          // 평소엔 모드 동작 그대로
        }
    }
}
