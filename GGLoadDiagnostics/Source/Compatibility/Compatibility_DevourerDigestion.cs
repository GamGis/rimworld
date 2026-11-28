using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// Integrated Implants는 CompDevourer.CompTick postfix에서 매 틱 새
    /// System.Random을 만들고, 포식귀가 아무것도 소화하지 않는 동안에도
    /// DigestJobFinished를 호출할 수 있다. Meaningful Parties의 해당 메서드
    /// prefix는 DigestingPawn이 항상 있다고 가정하므로 두 모드를 함께 쓰면
    /// 빈 포식귀가 Pawn.Tick에서 NullReferenceException을 낸다.
    ///
    /// 워크숍 원본을 바꾸지 않고 Meaningful Parties의 prefix 자체에 null
    /// 전제만 보완한다. 실제로 폰을 소화 중일 때의 파티 기록과 Integrated
    /// Implants의 탈출 확률은 모두 원본에 맡긴다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class DevourerDigestionCompatibility
    {
        private const string HarmonyId =
            "GG.SpeciesDiversity.DevourerDigestionCompatibility";
        private const string ImplantsPackageId = "lts.I";
        private const string PartiesPackageId = "winggar.meaningfulparties";
        private const string PartiesPatchTypeName =
            "MeaningfulParties.Patches.CompDevourer_DigestJobFinished";

        static DevourerDigestionCompatibility()
        {
            if (!ModsConfig.IsActive(ImplantsPackageId)
                || !ModsConfig.IsActive(PartiesPackageId))
            {
                return;
            }

            try
            {
                Type patchType = AccessTools.TypeByName(PartiesPatchTypeName);
                MethodInfo target = patchType == null
                    ? null
                    : AccessTools.Method(patchType, "Prefix");
                if (target == null)
                {
                    Log.Warning(
                        "[RimNeighbors] 포식귀 소화 호환 대상을 찾지 "
                        + "못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                new Harmony(HarmonyId).Patch(
                    target,
                    prefix: new HarmonyMethod(
                        typeof(DevourerDigestionCompatibility),
                        nameof(SkipPartyRecordWithoutDigestingPawn)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[RimNeighbors] 포식귀 소화 호환 패치를 설치하지 "
                    + "못했습니다. 원본 동작을 유지합니다.\n"
                    + exception);
            }
        }

        private static bool SkipPartyRecordWithoutDigestingPawn(
            CompDevourer __0)
        {
            return __0?.DigestingPawn != null;
        }
    }
}
