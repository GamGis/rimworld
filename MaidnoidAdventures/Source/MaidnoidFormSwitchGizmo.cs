using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    // 전환 기즈모를 대상 기체에 붙인다.
    //
    // comp 주입 대신 `Pawn.GetGizmos` postfix 를 쓰는 이유는 대상 ThingDef 가
    // 전부 선택적 외부 모드 소유이기 때문이다. 그쪽 def 에 comp 를 밀어 넣으면
    // 원본을 건드리게 되고, 모드가 없을 때 처리도 따로 필요해진다.
    // 여기서 판정하면 짝 목록에 없는 폰은 즉시 빠져나간다.
    //
    // [등록 주의] MA 의 부트스트랩은 `PatchAll` 을 부르지 않고 명시 등록만 한다.
    // 특성만 붙여 두면 이 패치는 영영 적용되지 않는다.
    // ML 에서 사회 상호작용 패치 4개가 같은 이유로 죽어 있었다.
    // 반드시 `MaidnoidAdventuresBootstrap` 의 TryInstall 목록에 있어야 한다.
    public static class Patch_Pawn_GetGizmos_MaidnoidFormSwitch
    {
        public static void TryInstall(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.GetGizmos)),
                postfix: new HarmonyMethod(
                    typeof(Patch_Pawn_GetGizmos_MaidnoidFormSwitch),
                    nameof(Postfix)));
        }

        public static IEnumerable<Gizmo> Postfix(
            IEnumerable<Gizmo> values, Pawn __instance)
        {
            foreach (Gizmo gizmo in values)
            {
                yield return gizmo;
            }

            Gizmo extra = BuildSwitchGizmo(__instance);
            if (extra != null)
            {
                yield return extra;
            }
        }

        private static Gizmo BuildSwitchGizmo(Pawn pawn)
        {
            if (pawn == null
                || !pawn.Spawned
                || pawn.Faction != Faction.OfPlayer)
            {
                return null;
            }

            MaidnoidFormPair pair =
                MaidnoidFormSwitchUtility.FindPair(pawn, out bool isDecisive);
            if (pair == null)
            {
                return null;
            }

            // 해금 전에는 아예 보여 주지 않는다. 존재 자체가 스포일러다.
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign == null || !campaign.HasMilestone(pair.UnlockMilestone))
            {
                return null;
            }

            ThingDef target =
                MaidnoidFormSwitchUtility.ResolveTarget(pair, isDecisive);
            if (target == null)
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel = isDecisive
                    ? "MaidnoidAdventures_FormSwitch_ToBase".Translate()
                    : "MaidnoidAdventures_FormSwitch_ToDecisive".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_FormSwitch_Desc".Translate(
                        target.LabelCap),
                icon = ContentFinder<UnityEngine.Texture2D>.Get(
                    "UI/Commands/Draft", false),
                action = delegate { Confirm(pawn, target); }
            };

            AcceptanceReport report =
                MaidnoidFormSwitchUtility.CanSwitch(pawn, target);
            if (!report.Accepted)
            {
                // 숨기지 않고 사유를 붙여 비활성으로 보여 준다.
                // 대역폭이 모자라 못 바꾸는 것인지 조건이 안 된 것인지 알 수 있어야 한다.
                command.Disable(
                    report.Reason.NullOrEmpty()
                        ? "MaidnoidAdventures_FormSwitch_Unavailable".Translate()
                        : report.Reason);
            }

            return command;
        }

        // 전환은 되돌리기 어려운 조작이라 한 번 확인을 받는다.
        private static void Confirm(Pawn pawn, ThingDef target)
        {
            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    "MaidnoidAdventures_FormSwitch_Confirm".Translate(
                        pawn.LabelShortCap, target.LabelCap),
                    delegate
                    {
                        Pawn result =
                            MaidnoidFormSwitchUtility.Switch(pawn, target);
                        if (result == null)
                        {
                            return;
                        }

                        Messages.Message(
                            "MaidnoidAdventures_FormSwitch_Done".Translate(
                                result.LabelShortCap),
                            result, MessageTypeDefOf.PositiveEvent, false);
                    },
                    destructive: false));
        }
    }
}
