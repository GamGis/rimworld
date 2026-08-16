using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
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

            Gizmo extra = BuildGizmo(__instance);
            if (extra != null)
            {
                yield return extra;
            }
        }

        private static Gizmo BuildGizmo(Pawn pawn)
        {
            if (pawn == null
                || !pawn.Spawned
                || pawn.Faction != Faction.OfPlayer)
            {
                return null;
            }

            MaidnoidFormPair pair = MaidnoidFormSwitchUtility.FindPair(
                pawn, out bool isDecisive);
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (pair == null
                || campaign?.IsScenario != true
                || !campaign.IsOriginal(pawn))
            {
                return null;
            }

            Comp_MaidnoidDecisiveFormState state =
                MaidnoidFormSwitchUtility.GetState(pawn);
            if (isDecisive && state?.Unlocked == true)
            {
                bool toBaseAppearance = !state.UseBaseAppearance;
                return new Command_Action
                {
                    defaultLabel = toBaseAppearance
                        ? "MaidnoidAdventures_FormSwitch_AppearanceBase".Translate()
                        : "MaidnoidAdventures_FormSwitch_AppearanceDecisive".Translate(),
                    defaultDesc =
                        "MaidnoidAdventures_FormSwitch_AppearanceDesc".Translate(),
                    icon = ContentFinder<UnityEngine.Texture2D>.Get(
                        "UI/Commands/Draft", false),
                    action = delegate
                    {
                        state.SetBaseAppearance(toBaseAppearance);
                        Messages.Message(
                            "MaidnoidAdventures_FormSwitch_AppearanceDone"
                                .Translate(pawn.LabelShortCap),
                            pawn,
                            MessageTypeDefOf.PositiveEvent,
                            false);
                    }
                };
            }

            if (pair.NativeUpgradeOnly)
            {
                return null;
            }

            if (!campaign.HasMilestone(pair.UnlockMilestone))
            {
                return null;
            }

            ThingDef target = MaidnoidFormSwitchUtility.ResolveDecisive(pair);
            if (target == null)
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_FormSwitch_Integrate".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_FormSwitch_IntegrateDesc".Translate(
                        target.LabelCap),
                icon = ContentFinder<UnityEngine.Texture2D>.Get(
                    "UI/Commands/Draft", false),
                action = delegate { ConfirmUpgrade(pawn, pair, target); }
            };

            AcceptanceReport report =
                MaidnoidFormSwitchUtility.CanUpgrade(pawn, pair);
            if (!report.Accepted)
            {
                command.Disable(
                    report.Reason.NullOrEmpty()
                        ? "MaidnoidAdventures_FormSwitch_Unavailable".Translate()
                        : report.Reason);
            }

            return command;
        }

        private static void ConfirmUpgrade(
            Pawn pawn,
            MaidnoidFormPair pair,
            ThingDef target)
        {
            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    "MaidnoidAdventures_FormSwitch_IntegrateConfirm".Translate(
                        pawn.LabelShortCap, target.LabelCap),
                    delegate
                    {
                        Pawn result = MaidnoidFormSwitchUtility.Upgrade(
                            pawn, pair, showBaseAppearance: true);
                        if (result == null)
                        {
                            return;
                        }

                        Messages.Message(
                            "MaidnoidAdventures_FormSwitch_IntegrateDone".Translate(
                                result.LabelShortCap),
                            result,
                            MessageTypeDefOf.PositiveEvent,
                            false);
                    },
                    destructive: false));
        }
    }
}
