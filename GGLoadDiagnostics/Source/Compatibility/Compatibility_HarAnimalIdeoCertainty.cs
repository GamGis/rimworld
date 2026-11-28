using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// Nemi와 Kyulen은 사람처럼 이념을 가지지만 종족 수명 단계는 동물형
    /// AnimalAdult 하나만 사용한다. HAR 1.6은 기본 이념 확신도 곡선을
    /// 만들 때 HumanlikeChild와 HumanlikeAdult의 시작 나이를 무조건
    /// 조회하므로, 두 단계가 없는 이 폰들은 조회 때마다 오류를 남긴다.
    ///
    /// 원본 종족의 수명 단계를 바꾸지 않고, 확인된 종족에 한해서만
    /// 나이 보정 없는 성인 기본 곡선을 반환한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class HarAnimalIdeoCertaintyCompatibility
    {
        private const string HarmonyId =
            "GG.SpeciesDiversity.HarAnimalIdeoCertaintyCompatibility";
        private const string TargetTypeName = "AlienRace.HarmonyPatches";
        private const string TargetMethodName =
            "IdeoCertaintyChangeFactorHelper";

        private static readonly HashSet<string> SupportedRaceDefNames =
            new HashSet<string>
            {
                "Nemi",
                "Ninetailfox",
                "Ninetailfoxwt",
                "DarkNinetailfox"
            };

        private static readonly SimpleCurve AdultCertaintyCurve =
            new SimpleCurve
            {
                new CurvePoint(0f, 1f)
            };

        static HarAnimalIdeoCertaintyCompatibility()
        {
            try
            {
                Type targetType = AccessTools.TypeByName(TargetTypeName);
                MethodInfo target = targetType == null
                    ? null
                    : AccessTools.Method(
                        targetType,
                        TargetMethodName,
                        new[] { typeof(Pawn) });
                if (target == null)
                {
                    return;
                }

                new Harmony(HarmonyId).Patch(
                    target,
                    prefix: new HarmonyMethod(
                        typeof(HarAnimalIdeoCertaintyCompatibility),
                        nameof(UseAdultCurveForSupportedAnimal)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Species Diversity] HAR 동물형 정착민 이념 호환 "
                    + "패치를 설치하지 못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static bool UseAdultCurveForSupportedAnimal(
            Pawn pawn,
            ref SimpleCurve __result)
        {
            if (pawn?.def == null
                || !SupportedRaceDefNames.Contains(pawn.def.defName))
            {
                return true;
            }

            List<LifeStageAge> stages = pawn.RaceProps?.lifeStageAges;
            if (stages == null)
            {
                return true;
            }

            bool hasHumanlikeChild = false;
            bool hasHumanlikeAdult = false;
            for (int index = 0; index < stages.Count; index++)
            {
                LifeStageDef stage = stages[index]?.def;
                if (stage == LifeStageDefOf.HumanlikeChild)
                {
                    hasHumanlikeChild = true;
                }
                else if (stage == LifeStageDefOf.HumanlikeAdult)
                {
                    hasHumanlikeAdult = true;
                }
            }

            // HAR이 요구하는 두 단계를 원본이 모두 제공하면 즉시 물러난다.
            if (hasHumanlikeChild && hasHumanlikeAdult)
            {
                return true;
            }

            __result = AdultCertaintyCurve;
            return false;
        }
    }
}
