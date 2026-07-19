using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MarinaChoiceIntegration
    {
        private const string DialogTypeName = "Marina.Dialog_MarinaGrantChoice";
        private const string GrantWorldComponentTypeName = "Marina.WorldComp_MarinaOnce";
        private const string PhantomsailDefName = "Mech_Phantomsail";
        private const int RequiredSocialLevel = 15;

        private static FieldInfo centerTextField;
        private static FieldInfo centerActionField;
        private static FieldInfo leftActionField;
        private static FieldInfo rightActionField;
        private static FieldInfo descriptionField;
        private static FieldInfo titleField;
        private static bool jointRecruitmentInProgress;
        private static bool warned;

        public static void TryInstall(Harmony harmony)
        {
            Type dialogType = AccessTools.TypeByName(DialogTypeName);
            if (dialogType == null)
            {
                return;
            }

            centerTextField = AccessTools.Field(dialogType, "buttonCenterText");
            centerActionField = AccessTools.Field(dialogType, "buttonCenterAction");
            leftActionField = AccessTools.Field(dialogType, "buttonLeftAction");
            rightActionField = AccessTools.Field(dialogType, "buttonRightAction");
            descriptionField = AccessTools.Field(dialogType, "text");
            titleField = AccessTools.Field(dialogType, "title");

            if (centerTextField == null
                || centerActionField == null
                || leftActionField == null
                || rightActionField == null
                || descriptionField == null)
            {
                WarnOnce("Stormmarina's choice dialog fields were not found. The joint persuasion option was disabled.");
                return;
            }

            ConstructorInfo[] constructors = dialogType.GetConstructors(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (constructors.Length == 0)
            {
                WarnOnce("Stormmarina's choice dialog constructor was not found. The joint persuasion option was disabled.");
                return;
            }

            var postfix = new HarmonyMethod(
                typeof(MarinaChoiceIntegration),
                nameof(ChoiceDialogConstructorPostfix));

            for (var index = 0; index < constructors.Length; index++)
            {
                harmony.Patch(constructors[index], postfix: postfix);
            }

            Type grantWorldComponentType = AccessTools.TypeByName(GrantWorldComponentTypeName);
            MethodInfo ensureConnection = grantWorldComponentType == null
                ? null
                : AccessTools.Method(
                    grantWorldComponentType,
                    "EnsureMarinaHasConnectHediff",
                    new[] { typeof(Pawn) });
            if (ensureConnection != null)
            {
                harmony.Patch(
                    ensureConnection,
                    prefix: new HarmonyMethod(
                        typeof(MarinaChoiceIntegration),
                        nameof(EnsureConnectionPrefix)));
            }
            else
            {
                WarnOnce("Stormmarina's connection helper was not found. The joint recruitment connection guard was disabled.");
            }
        }

        private static void ChoiceDialogConstructorPostfix(object __instance)
        {
            try
            {
                if (titleField != null)
                {
                    titleField.SetValue(
                        __instance,
                        "MaidnoidAdventures_Marina_Title".Translate().ToString());
                }

                Pawn negotiator = FindBestNegotiator(out int socialLevel);
                if (negotiator == null || socialLevel < RequiredSocialLevel)
                {
                    AppendDescription(
                        __instance,
                        "MaidnoidAdventures_Marina_BothRequirement".Translate(RequiredSocialLevel));
                    return;
                }

                var phantomsailAction = leftActionField.GetValue(__instance) as Action;
                var marinaAction = rightActionField.GetValue(__instance) as Action;
                if (phantomsailAction == null || marinaAction == null)
                {
                    WarnOnce("Stormmarina's original choice actions were not available. The joint persuasion option was disabled.");
                    return;
                }

                string negotiatorName = negotiator.LabelShortCap;
                centerTextField.SetValue(
                    __instance,
                    "MaidnoidAdventures_Marina_BothOption".Translate().ToString());
                centerActionField.SetValue(
                    __instance,
                    (Action)delegate
                    {
                        jointRecruitmentInProgress = true;
                        try
                        {
                            marinaAction();
                            phantomsailAction();
                        }
                        finally
                        {
                            jointRecruitmentInProgress = false;
                        }

                        MarinaFleetProgressUtility.ReconcileFleetConnections();
                        MarinaFleetProgressUtility.ScheduleFleetConnectionReconcile();
                        Messages.Message(
                            "MaidnoidAdventures_Marina_VivianResponse".Translate(),
                            new LookTargets(negotiator),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        Messages.Message(
                            "MaidnoidAdventures_Marina_BothSucceeded".Translate(),
                            new LookTargets(negotiator),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                    });

                AppendDescription(
                    __instance,
                    "MaidnoidAdventures_Marina_BothAvailable".Translate(negotiatorName, socialLevel));
            }
            catch (Exception exception)
            {
                WarnOnce("Could not extend Stormmarina's choice dialog: " + exception.Message);
            }
        }

        private static bool EnsureConnectionPrefix(Pawn __0)
        {
            return !jointRecruitmentInProgress
                || __0?.def?.defName != PhantomsailDefName;
        }

        private static Pawn FindBestNegotiator(out int socialLevel)
        {
            Pawn bestPawn = null;
            socialLevel = -1;

            List<Map> maps = Find.Maps;
            for (var mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                IReadOnlyList<Pawn> colonists = maps[mapIndex].mapPawns.FreeColonistsSpawned;
                for (var pawnIndex = 0; pawnIndex < colonists.Count; pawnIndex++)
                {
                    Pawn pawn = colonists[pawnIndex];
                    SkillRecord social = pawn?.skills?.GetSkill(SkillDefOf.Social);
                    if (social == null || social.Level <= socialLevel)
                    {
                        continue;
                    }

                    bestPawn = pawn;
                    socialLevel = social.Level;
                }
            }

            return bestPawn;
        }

        private static void AppendDescription(object dialog, TaggedString note)
        {
            string current = descriptionField.GetValue(dialog)?.ToString() ?? string.Empty;
            TaggedString updated = current + "\n\n" + note;
            descriptionField.SetValue(dialog, updated);
        }

        private static void WarnOnce(string message)
        {
            if (warned)
            {
                return;
            }

            warned = true;
            Log.Warning("[Maidnoid Adventures] " + message);
        }
    }
}
