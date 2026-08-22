using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// [AV] Mechanoid orbital traders의 무작위 메카 상자 낙하가
    /// MA 시나리오의 메이드노이드 합류·생산선을 우회하지 않게 한다.
    /// </summary>
    internal static class MechcrateDropCompatibility
    {
        private const string WorkerTypeName =
            "AV_Mechcrate.IncidentWorker_MechTransportPodCrash";
        private const string CrateCompPropertiesTypeName =
            "AV_Mechcrate.CompProperties_Mechcrate";

        private static MethodInfo createDropList;
        private static FieldInfo dropListField;
        private static Type crateCompPropertiesType;
        private static FieldInfo kindDefField;

        public static void TryInstall(Harmony harmony)
        {
            Type workerType = AccessTools.TypeByName(WorkerTypeName);
            if (workerType == null)
            {
                return;
            }

            createDropList = AccessTools.Method(
                workerType,
                "CreateMechDropList",
                Type.EmptyTypes);
            MethodInfo tryExecute = AccessTools.Method(
                workerType,
                "TryExecuteWorker",
                new[] { typeof(IncidentParms) });
            dropListField = AccessTools.Field(workerType, "defList");
            crateCompPropertiesType = AccessTools.TypeByName(
                CrateCompPropertiesTypeName);
            kindDefField = AccessTools.Field(
                crateCompPropertiesType,
                "kindDef");

            if (createDropList == null
                || tryExecute == null
                || dropListField == null
                || crateCompPropertiesType == null
                || kindDefField == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Mechcrate is active, but its "
                    + "transport-pod candidate API differs from 1.04.04. "
                    + "The scenario maidnoid drop guard was skipped.");
                return;
            }

            harmony.Patch(
                createDropList,
                postfix: new HarmonyMethod(
                    typeof(MechcrateDropCompatibility),
                    nameof(FilterDropListPostfix)));
            harmony.Patch(
                tryExecute,
                prefix: new HarmonyMethod(
                    typeof(MechcrateDropCompatibility),
                    nameof(RequireRemainingCandidatePrefix)));
        }

        // 사건의 원래 설정·가격·가중치 계산은 그대로 두고, 최종 후보에서만
        // 메이드노이드를 제거한다. 일반 모드와 다른 상자 획득 경로는 비변경이다.
        private static void FilterDropListPostfix(object __instance)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true
                || !(dropListField.GetValue(__instance)
                    is List<ThingDef> dropList))
            {
                return;
            }

            dropList.RemoveAll(IsMaidnoidCrate);
        }

        // 개발자 강제 실행처럼 CanFireNow 검사를 건너뛰는 경로에서도
        // 빈 목록으로 RandomElementByWeight를 호출하지 않게 조용히 실패시킨다.
        private static bool RequireRemainingCandidatePrefix(
            object __instance,
            ref bool __result)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return true;
            }

            createDropList.Invoke(__instance, null);
            if (dropListField.GetValue(__instance)
                is List<ThingDef> dropList
                && dropList.Count > 0)
            {
                return true;
            }

            __result = false;
            return false;
        }

        private static bool IsMaidnoidCrate(ThingDef crateDef)
        {
            List<CompProperties> comps = crateDef?.comps;
            if (comps == null)
            {
                return false;
            }

            for (int index = 0; index < comps.Count; index++)
            {
                CompProperties comp = comps[index];
                if (comp == null
                    || !crateCompPropertiesType.IsInstanceOfType(comp))
                {
                    continue;
                }

                return MaidnoidRaceUtil.IsMaidnoid(
                    kindDefField.GetValue(comp) as PawnKindDef);
            }

            return false;
        }
    }
}
