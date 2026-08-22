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
                ThingDef baseDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    pair.BaseDefName);
                ThingDef decisiveDef = DefDatabase<ThingDef>
                    .GetNamedSilentFail(pair.DecisiveDefName);
                string current = state.UseBaseAppearance
                    ? (baseDef?.LabelCap ?? pair.BaseDefName)
                    : (decisiveDef?.LabelCap ?? pair.DecisiveDefName);
                return new Command_Action
                {
                    defaultLabel =
                        "MaidnoidAdventures_FormSwitch_Appearance".Translate(
                            current),
                    defaultDesc =
                        "MaidnoidAdventures_FormSwitch_AppearanceDesc".Translate(),
                    icon = TexCommand.GatherSpotActive,
                    action = delegate { OpenAppearanceMenu(
                        pawn,
                        state,
                        baseDef,
                        decisiveDef); }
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
                icon = TexCommand.Install,
                action = delegate { ConfirmUpgrade(pawn, pair, target); }
            };

            System.Collections.Generic.Dictionary<ThingDef, int> materials =
                MaidnoidFormSwitchUtility.MaterialCostFor(pair);
            if (materials.Count > 0)
            {
                command.defaultDesc += "\n\n"
                    + "MaidnoidAdventures_LineageUpgrade_Materials".Translate(
                        MaidnoidLineageUpgradeUtility.FormatRequirements(
                            materials));
            }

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

        private static void OpenAppearanceMenu(
            Pawn pawn,
            Comp_MaidnoidDecisiveFormState state,
            ThingDef baseDef,
            ThingDef decisiveDef)
        {
            var options = new System.Collections.Generic.List<FloatMenuOption>
            {
                AppearanceOption(
                    pawn,
                    state,
                    true,
                    baseDef?.LabelCap ?? "MaidnoidAdventures_FormSwitch_AppearanceBase"
                        .Translate()),
                AppearanceOption(
                    pawn,
                    state,
                    false,
                    decisiveDef?.LabelCap
                        ?? "MaidnoidAdventures_FormSwitch_AppearanceDecisive"
                            .Translate())
            };
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static FloatMenuOption AppearanceOption(
            Pawn pawn,
            Comp_MaidnoidDecisiveFormState state,
            bool useBase,
            string label)
        {
            bool selected = state.UseBaseAppearance == useBase;
            return new FloatMenuOption(
                selected ? "✓ " + label : label,
                delegate
                {
                    if (selected)
                    {
                        return;
                    }

                    state.SetBaseAppearance(useBase);
                    Messages.Message(
                        "MaidnoidAdventures_FormSwitch_AppearanceDone"
                            .Translate(pawn.LabelShortCap),
                        pawn,
                        MessageTypeDefOf.PositiveEvent,
                        false);
                });
        }

        private static void ConfirmUpgrade(
            Pawn pawn,
            MaidnoidFormPair pair,
            ThingDef target)
        {
            System.Collections.Generic.Dictionary<ThingDef, int> materials =
                MaidnoidFormSwitchUtility.MaterialCostFor(pair);
            TaggedString confirmation =
                "MaidnoidAdventures_FormSwitch_IntegrateConfirm".Translate(
                    pawn.LabelShortCap,
                    target.LabelCap);
            if (materials.Count > 0)
            {
                confirmation += "\n\n"
                    + "MaidnoidAdventures_LineageUpgrade_Materials".Translate(
                        MaidnoidLineageUpgradeUtility.FormatRequirements(
                            materials));
            }

            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    confirmation,
                    delegate
                    {
                        MaidnoidFormSwitchUtility.StartUpgradeJob(pawn, pair);
                    },
                    destructive: false));
        }
    }
}
