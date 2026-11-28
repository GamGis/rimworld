using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// 바닐라 Pawn_AgeTracker.BirthdayBiological는 새로 열린 작업 종류를 정적 임시
    /// 목록 tmpEnabledWorkTypes에 담는다. 시작할 때는 항상 비우지만 끝에서는 알림을
    /// 보내는 분기에서만 비운다. NPC 생일처럼 그 분기를 타지 않으면 값이 다음 생일까지
    /// 남는다.
    ///
    /// 바닐라에서는 이 목록을 생일 처리 안에서만 읽어서 문제가 없다. 그러나 Defaults는
    /// Pawn.Notify_DisabledWorkTypesChanged postfix에서 이 목록을 읽고, 값이 있으면
    /// 생일 중이라고 판단해 lifeStageAges에서 HumanlikeChild 단계를 First로 찾는다.
    /// Pawn.Kill은 모든 폰에 이 알림을 보내므로, 남은 값이 있을 때 동물이나 메카노이드가
    /// 죽으면 InvalidOperationException이 난다. 그러면 Kill의 뒷부분인 보스 처치 기록과
    /// isBeingKilled 해제가 건너뛰어지고, 정착민은 알림을 받을 때 그 작업의 우선순위가
    /// 기본값으로 되돌아간다.
    ///
    /// 원인인 남은 값만 없앤다. 마무리자라서 생일 처리가 도중에 예외로 끝나도 비우고,
    /// 예외 자체는 그대로 올린다. 바닐라의 읽기는 모두 메서드 안에 있어 영향이 없다.
    /// 생일 처리가 진행되는 동안의 Defaults 동작도 바꾸지 않는다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class StaleEnabledWorkTypesCompatibility
    {
        private const string HarmonyId =
            "GG.LoadDiagnostics.StaleEnabledWorkTypesCompatibility";
        private const string DefaultsPackageId = "defaults.1trickPwnyta";

        static StaleEnabledWorkTypesCompatibility()
        {
            if (!ModsConfig.IsActive(DefaultsPackageId))
            {
                return;
            }

            try
            {
                MethodInfo target = AccessTools.Method(
                    typeof(Pawn_AgeTracker),
                    "BirthdayBiological");
                if (target == null)
                {
                    Log.Warning(
                        "[GGLoadDiagnostics] 생일 작업 목록 호환 대상을 찾지 "
                        + "못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                new Harmony(HarmonyId).Patch(
                    target,
                    finalizer: new HarmonyMethod(
                        typeof(StaleEnabledWorkTypesCompatibility),
                        nameof(ClearEnabledWorkTypes)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[GGLoadDiagnostics] 생일 작업 목록 호환 패치를 설치하지 "
                    + "못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static void ClearEnabledWorkTypes(
            List<WorkTypeDef> ___tmpEnabledWorkTypes)
        {
            ___tmpEnabledWorkTypes?.Clear();
        }
    }
}
