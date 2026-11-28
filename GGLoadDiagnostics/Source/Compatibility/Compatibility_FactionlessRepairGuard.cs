using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace SpeciesDiversity
{
    /// <summary>
    /// 바닐라 WorkGiver_Repair.ShouldSkip은 listerBuildingsRepairable.RepairableBuildings(pawn.Faction)을
    /// 바로 읽는다. 이 목록은 진영을 키로 하는 사전이라 진영이 없는 폰이 작업 선택에 들어오면
    /// ArgumentNullException(key)이 나고, JobGiver_Work 전체가 그 자리에서 끝난다. 그 폰이 일감을
    /// 찾을 때마다(몇 초 간격) 같은 오류가 반복된다.
    ///
    /// 진영 없는 폰은 수리할 "자기 진영 건물"이 없으므로 이 작업자만 건너뛴다. 다른 작업 선택은
    /// 그대로 진행된다. 원인 폰을 찾을 수 있게 폰마다 한 번만 이름·위치·로드·의무를 기록한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class FactionlessRepairGuardCompatibility
    {
        private const string HarmonyId = "GG.LoadDiagnostics.FactionlessRepairGuard";
        private static readonly HashSet<int> Reported = new HashSet<int>();

        static FactionlessRepairGuardCompatibility()
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(WorkGiver_Repair), nameof(WorkGiver_Repair.ShouldSkip));
                if (target == null)
                {
                    Log.Warning("[GGLoadDiagnostics] 수리 작업자 진영 가드 대상을 찾지 못했습니다. 원본 동작을 유지합니다.");
                    return;
                }

                new Harmony(HarmonyId).Patch(
                    target,
                    prefix: new HarmonyMethod(typeof(FactionlessRepairGuardCompatibility), nameof(SkipWithoutFaction)));
            }
            catch (Exception exception)
            {
                Log.Warning("[GGLoadDiagnostics] 수리 작업자 진영 가드를 설치하지 못했습니다. 원본 동작을 유지합니다.\n" + exception);
            }
        }

        private static bool SkipWithoutFaction(Pawn pawn, ref bool __result)
        {
            if (pawn == null || pawn.Faction != null)
            {
                return true;
            }

            __result = true;
            if (Reported.Add(pawn.thingIDNumber))
            {
                try
                {
                    Lord lord = pawn.GetLord();
                    Log.Message(
                        "[GGLoadDiagnostics] 진영 없는 폰이 작업을 찾아 수리 작업자를 건너뜀: "
                        + pawn.LabelShortCap + " (" + pawn.def.defName + ", " + pawn.ThingID + ")"
                        + " 위치=" + (pawn.Spawned ? pawn.Position.ToString() : "미배치")
                        + " 로드=" + (lord?.LordJob?.GetType().Name ?? "없음")
                        + " 의무=" + (pawn.mindState?.duty?.def?.defName ?? "없음"));
                }
                catch
                {
                }
            }

            return false;
        }
    }
}
