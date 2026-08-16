using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MechBaby
{
    // 메카 연인 관계를 바닐라 LovePartnerRelationUtility에 등록하지 않고도
    // 관계 탭의 임신 접근 방식 UI만 재사용한다. 전역 사랑 관계 게이트를 열면
    // 이별·질투·무드 코드가 humanlike가 아닌 메카까지 받게 되므로 금지한다.
    internal static class MechPregnancyApproachUtility
    {
        private const string MechLoverDefName = "MechLovers_MechLover";
        private const string MechSpouseDefName = "MechLovers_MechSpouse";

        public static bool TryResolvePair(
            Pawn first,
            Pawn second,
            out Pawn human,
            out Pawn mech)
        {
            human = null;
            mech = null;
            if (first?.relations == null
                || second?.relations == null
                || first == second)
            {
                return false;
            }

            bool firstIsMech = first.RaceProps?.IsMechanoid == true;
            bool secondIsMech = second.RaceProps?.IsMechanoid == true;
            if (firstIsMech == secondIsMech)
            {
                return false;
            }

            mech = firstIsMech ? first : second;
            human = firstIsMech ? second : first;
            return human.RaceProps?.Humanlike == true
                && MechBabyValidator.IsValidMech(mech)
                && HasMechLoveRelation(first, second);
        }

        public static bool TryGetApproach(
            Pawn first,
            Pawn second,
            out PregnancyApproach approach)
        {
            approach = PregnancyApproach.Normal;
            if (!TryResolvePair(first, second, out _, out _))
            {
                return false;
            }

            approach = first.relations.GetPregnancyApproachForPartner(second);
            return true;
        }

        public static float ConceptionFactor(
            Pawn first,
            Pawn second,
            out bool hasPersistentApproach)
        {
            hasPersistentApproach = TryGetApproach(
                first, second, out PregnancyApproach approach);
            return hasPersistentApproach
                ? approach.GetPregnancyChanceFactor()
                : 1f;
        }

        public static AcceptanceReport CanConfigure(
            Pawn selected,
            Pawn other)
        {
            if (!TryResolvePair(selected, other, out Pawn human, out Pawn mech))
            {
                return false;
            }

            if (selected.IsWorldPawn())
            {
                return new AcceptanceReport(
                    "PawnIsAway".Translate(selected.Named("PAWN")));
            }

            if (!MechBabyValidator.HasWomb(mech))
            {
                return new AcceptanceReport("MechBaby_NoWomb".Translate());
            }

            if (!HarReproductionBridge.CanSire(human))
            {
                return new AcceptanceReport(
                    "MechBaby_PregnancyApproach_IncompatiblePartner"
                        .Translate(human.LabelShortCap));
            }

            return true;
        }

        public static void SetApproach(
            Pawn first,
            Pawn second,
            PregnancyApproach approach)
        {
            if (TryResolvePair(first, second, out _, out _))
            {
                first.relations.SetPregnancyApproach(second, approach);
            }
        }

        private static bool HasMechLoveRelation(Pawn first, Pawn second)
        {
            return HasDirectMechLoveRelation(first, second)
                || HasDirectMechLoveRelation(second, first);
        }

        private static bool HasDirectMechLoveRelation(Pawn owner, Pawn other)
        {
            List<DirectPawnRelation> relations = owner?.relations?.DirectRelations;
            if (relations == null)
            {
                return false;
            }

            for (int index = 0; index < relations.Count; index++)
            {
                DirectPawnRelation relation = relations[index];
                string defName = relation?.def?.defName;
                if (relation?.otherPawn == other
                    && (defName == MechLoverDefName
                        || defName == MechSpouseDefName))
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch]
    internal static class Patch_SocialCardUtility_RecacheMechPregnancyApproach
    {
        private static MethodBase target;
        private static FieldInfo otherPawnField;
        private static FieldInfo pregnancyApproachField;

        private static bool Prepare()
        {
            target = AccessTools.Method(
                typeof(SocialCardUtility),
                "RecacheEntryInt");
            if (target == null)
            {
                Log.Warning(
                    "[MechBaby] Social card cache hook was not found; "
                    + "mech pregnancy approach UI was skipped.");
                return false;
            }

            Type entryType = target.GetParameters()[0].ParameterType;
            otherPawnField = AccessTools.Field(entryType, "otherPawn");
            pregnancyApproachField = AccessTools.Field(
                entryType, "pregnancyApproach");
            if (otherPawnField == null || pregnancyApproachField == null)
            {
                Log.Warning(
                    "[MechBaby] Social card entry layout changed; "
                    + "mech pregnancy approach UI was skipped.");
                return false;
            }

            return true;
        }

        private static MethodBase TargetMethod()
        {
            return target;
        }

        private static void Postfix(object __0, Pawn __1)
        {
            if (__0 == null || __1 == null)
            {
                return;
            }

            Pawn other = otherPawnField.GetValue(__0) as Pawn;
            if (!MechPregnancyApproachUtility.TryGetApproach(
                    __1, other, out PregnancyApproach approach))
            {
                return;
            }

            pregnancyApproachField.SetValue(
                __0, (PregnancyApproach?)approach);
        }
    }

    [HarmonyPatch]
    internal static class Patch_SocialCardUtility_DrawMechPregnancyApproach
    {
        private static MethodBase target;
        private static FieldInfo otherPawnField;
        private static FieldInfo pregnancyApproachField;

        private static bool Prepare()
        {
            target = AccessTools.Method(
                typeof(SocialCardUtility),
                "DrawPregnancyApproach");
            if (target == null)
            {
                Log.Warning(
                    "[MechBaby] Pregnancy approach drawing hook was not found; "
                    + "mech pregnancy approach UI was skipped.");
                return false;
            }

            Type entryType = target.GetParameters()[0].ParameterType;
            otherPawnField = AccessTools.Field(entryType, "otherPawn");
            pregnancyApproachField = AccessTools.Field(
                entryType, "pregnancyApproach");
            if (otherPawnField == null || pregnancyApproachField == null)
            {
                Log.Warning(
                    "[MechBaby] Social card entry layout changed; "
                    + "mech pregnancy approach drawing was skipped.");
                return false;
            }

            return true;
        }

        private static MethodBase TargetMethod()
        {
            return target;
        }

        private static bool Prefix(object __0, Rect __1, Pawn __2)
        {
            if (__0 == null || __2 == null)
            {
                return true;
            }

            Pawn other = otherPawnField.GetValue(__0) as Pawn;
            if (!MechPregnancyApproachUtility.TryResolvePair(
                    __2, other, out _, out _))
            {
                return true;
            }

            Draw(__0, __1, __2, other);
            return false;
        }

        private static void Draw(
            object entry,
            Rect rect,
            Pawn selected,
            Pawn other)
        {
            if (!Find.Storyteller.difficulty.ChildrenAllowed)
            {
                return;
            }

            object stored = pregnancyApproachField.GetValue(entry);
            PregnancyApproach approach = stored is PregnancyApproach value
                ? value
                : PregnancyApproach.Normal;
            AcceptanceReport report =
                MechPregnancyApproachUtility.CanConfigure(selected, other);

            GUI.color = report.Accepted ? Color.white : Color.grey;
            GUI.DrawTexture(rect, approach.GetIcon());
            GUI.color = Color.white;

            if (Widgets.ButtonInvisible(rect))
            {
                if (report.Accepted)
                {
                    var options = new List<FloatMenuOption>();
                    foreach (PregnancyApproach candidate in
                             Enum.GetValues(typeof(PregnancyApproach)))
                    {
                        PregnancyApproach local = candidate;
                        options.Add(new FloatMenuOption(
                            local.GetDescription(),
                            delegate
                            {
                                MechPregnancyApproachUtility.SetApproach(
                                    selected, other, local);
                            },
                            local.GetIcon(),
                            Color.white));
                    }

                    Find.WindowStack.Add(new FloatMenu(options));
                }
                else
                {
                    Messages.Message(
                        "PregnancyNotPossible".Translate(),
                        null,
                        MessageTypeDefOf.RejectInput,
                        false);
                }
            }

            if (Mouse.IsOver(rect))
            {
                TooltipHandler.TipRegion(
                    rect,
                    report.Accepted
                        ? "PregnancyApproach".Translate()
                            .Colorize(ColoredText.TipSectionTitleColor)
                            + "\n" + approach.GetDescription()
                            + "\n\n"
                            + "ClickToChangePregnancyApproach".Translate()
                                .Colorize(ColoredText.SubtleGrayColor)
                        : "PregnancyNotPossible".Translate().Resolve()
                            + ": " + report.Reason.CapitalizeFirst());
            }
        }
    }
}
