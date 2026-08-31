using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace MaidnoidAdventures
{
    /// <summary>
    /// MA 시나리오에서는 모르건의 첫 체이서 구매를 완성 기체 배송이 아니라
    /// 하베스터 계보에 적용할 규격 운용 권한으로 취급한다. 원작 상점의 점수와
    /// 구매 횟수 필드를 그대로 사용하고, 체이서 항목의 폰 생성만 건너뛴다.
    /// </summary>
    internal static class MorganChaserAuthorizationCompatibility
    {
        private const string DialogTypeName =
            "proj.morgan.Dialog_Morgan_Choice3_Detail";
        private const string ComponentTypeName =
            "proj.morgan.MorganGameComponent";
        private const string ChaserDefName = "Mech_Chaser";

        private static FieldInfo mechDefNameField;
        private static FieldInfo scoreField;
        private static FieldInfo chaserGrantField;

        internal static void TryInstall(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            Type dialogType = GenTypes.GetTypeInAnyAssembly(DialogTypeName);
            Type componentType = GenTypes.GetTypeInAnyAssembly(
                ComponentTypeName);
            if (dialogType == null || componentType == null)
            {
                return;
            }

            MethodInfo target = AccessTools.DeclaredMethod(
                dialogType,
                "TryPurchase",
                new[] { componentType, typeof(int) });
            mechDefNameField = AccessTools.Field(dialogType, "mechDefName");
            scoreField = AccessTools.Field(componentType, "MorganScore");
            chaserGrantField = AccessTools.Field(
                componentType,
                "Chasergrant");
            MethodInfo prefix = AccessTools.Method(
                typeof(MorganChaserAuthorizationCompatibility),
                nameof(TryPurchasePrefix));

            if (target == null
                || mechDefNameField == null
                || scoreField == null
                || chaserGrantField == null
                || prefix == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 모르건 체이서 권한 구매 경로가 "
                    + "달라 기체 배송 억제를 설치하지 못했습니다.");
                return;
            }

            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
        }

        // Harmony의 __0, __1은 원작 private 메서드의 첫째·둘째 인자다.
        private static bool TryPurchasePrefix(
            object __instance,
            object __0,
            int __1)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true
                || !string.Equals(
                    mechDefNameField?.GetValue(__instance) as string,
                    ChaserDefName,
                    StringComparison.Ordinal))
            {
                return true;
            }

            object morgan = __0;
            int currentCost = __1;
            if (morgan == null
                || Find.CurrentMap == null
                || !(scoreField?.GetValue(morgan) is int score)
                || !(chaserGrantField?.GetValue(morgan) is int grant))
            {
                Reject();
                return false;
            }

            if (grant > 0)
            {
                Messages.Message(
                    "MaidnoidAdventures_ChaserAuthorization_AlreadyOwned"
                        .Translate(),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                Reject();
                return false;
            }

            if (score < currentCost)
            {
                Reject();
                return false;
            }

            try
            {
                scoreField.SetValue(morgan, score - currentCost);
                chaserGrantField.SetValue(morgan, grant + 1);
            }
            catch (Exception exception)
            {
                try
                {
                    scoreField.SetValue(morgan, score);
                    chaserGrantField.SetValue(morgan, grant);
                }
                catch
                {
                    // 두 필드는 설치 시 검증된다. 복구 실패는 원인을 남긴다.
                }

                Log.Error(
                    "[MaidnoidAdventures] 체이서 규격 권한 구매 기록에 실패했습니다: "
                    + exception.GetBaseException().Message);
                Reject();
                return false;
            }

            Messages.Message(
                "MaidnoidAdventures_ChaserAuthorization_Acquired".Translate(),
                MessageTypeDefOf.PositiveEvent,
                historical: false);
            return false;
        }

        private static void Reject()
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
        }
    }
}
