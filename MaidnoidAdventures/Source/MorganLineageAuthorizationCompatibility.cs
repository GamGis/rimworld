using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace MaidnoidAdventures
{
    /// <summary>
    /// MA 시나리오에서는 모르건 상점의 계보 개조형 구매를 완성 기체 배송이 아니라
    /// 해당 오리지널 계보에 적용할 규격 운용 권한으로 취급한다. 원작 상점의 점수와
    /// 구매 횟수 필드를 그대로 사용하고, 해당 항목의 폰 생성만 건너뛴다.
    /// </summary>
    internal static class MorganLineageAuthorizationCompatibility
    {
        private const string DialogTypeName =
            "proj.morgan.Dialog_Morgan_Choice3_Detail";
        private const string ComponentTypeName =
            "proj.morgan.MorganGameComponent";
        private static FieldInfo mechDefNameField;
        private static FieldInfo scoreField;
        private static readonly AuthorizationSpec[] Specs =
        {
            new AuthorizationSpec(
                "Mech_Chaser",
                "Chasergrant",
                "MaidnoidAdventures_ChaserAuthorization_Acquired",
                "MaidnoidAdventures_ChaserAuthorization_AlreadyOwned"),
            new AuthorizationSpec(
                "Mech_RedKnight",
                "RKgrant",
                "MaidnoidAdventures_RedKnightAuthorization_Acquired",
                "MaidnoidAdventures_RedKnightAuthorization_AlreadyOwned")
        };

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
            int validSpecs = 0;
            for (int index = 0; index < Specs.Length; index++)
            {
                Specs[index].GrantField = AccessTools.Field(
                    componentType,
                    Specs[index].GrantFieldName);
                if (Specs[index].GrantField != null)
                {
                    validSpecs++;
                }
            }
            MethodInfo prefix = AccessTools.Method(
                typeof(MorganLineageAuthorizationCompatibility),
                nameof(TryPurchasePrefix));

            if (target == null
                || mechDefNameField == null
                || scoreField == null
                || validSpecs == 0
                || prefix == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] 모르건 계보 권한 구매 경로가 "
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
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return true;
            }

            string mechDefName =
                mechDefNameField?.GetValue(__instance) as string;
            AuthorizationSpec spec = FindSpec(mechDefName);
            if (spec?.GrantField == null)
            {
                return true;
            }

            object morgan = __0;
            int currentCost = __1;
            if (morgan == null
                || Find.CurrentMap == null
                || !(scoreField?.GetValue(morgan) is int score)
                || !(spec.GrantField.GetValue(morgan) is int grant))
            {
                Reject();
                return false;
            }

            if (grant > 0)
            {
                Messages.Message(
                    spec.AlreadyOwnedKey.Translate(),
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
                spec.GrantField.SetValue(morgan, grant + 1);
            }
            catch (Exception exception)
            {
                try
                {
                    scoreField.SetValue(morgan, score);
                    spec.GrantField.SetValue(morgan, grant);
                }
                catch
                {
                    // 두 필드는 설치 시 검증된다. 복구 실패는 원인을 남긴다.
                }

                Log.Error(
                    "[MaidnoidAdventures] " + mechDefName
                    + " 규격 권한 구매 기록에 실패했습니다: "
                    + exception.GetBaseException().Message);
                Reject();
                return false;
            }

            Messages.Message(
                spec.AcquiredKey.Translate(),
                MessageTypeDefOf.PositiveEvent,
                historical: false);
            return false;
        }

        private static void Reject()
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
        }

        private static AuthorizationSpec FindSpec(string mechDefName)
        {
            if (mechDefName.NullOrEmpty())
            {
                return null;
            }

            for (int index = 0; index < Specs.Length; index++)
            {
                if (string.Equals(
                        Specs[index].MechDefName,
                        mechDefName,
                        StringComparison.Ordinal))
                {
                    return Specs[index];
                }
            }

            return null;
        }

        private sealed class AuthorizationSpec
        {
            internal readonly string MechDefName;
            internal readonly string GrantFieldName;
            internal readonly string AcquiredKey;
            internal readonly string AlreadyOwnedKey;
            internal FieldInfo GrantField;

            internal AuthorizationSpec(
                string mechDefName,
                string grantFieldName,
                string acquiredKey,
                string alreadyOwnedKey)
            {
                MechDefName = mechDefName;
                GrantFieldName = grantFieldName;
                AcquiredKey = acquiredKey;
                AlreadyOwnedKey = alreadyOwnedKey;
            }
        }
    }
}
