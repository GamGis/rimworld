using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace HaremBed
{
    /// <summary>
    /// 하렘 침대 위에 포개져 자는 폰들의 지도 이름표만 숨긴다.
    /// 전역 폰 순회 없이 바닐라가 이름표를 그리려는 순간에만 판정한다.
    /// </summary>
    [HarmonyPatch(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay))]
    public static class Patch_PawnUIOverlay_DrawPawnGUIOverlay_HaremBed
    {
        private static readonly Type[] PawnLabelParameters =
        {
            typeof(Pawn),
            typeof(Vector2),
            typeof(float),
            typeof(float),
            typeof(Dictionary<string, string>),
            typeof(GameFont),
            typeof(bool),
            typeof(bool)
        };

        public static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            var codes = new List<CodeInstruction>(instructions);
            MethodInfo original = AccessTools.Method(
                typeof(GenMapUI),
                nameof(GenMapUI.DrawPawnLabel),
                PawnLabelParameters);
            MethodInfo replacement = AccessTools.Method(
                typeof(Patch_PawnUIOverlay_DrawPawnGUIOverlay_HaremBed),
                nameof(DrawMapPawnLabel));

            if (original == null || replacement == null)
            {
                Log.Warning(
                    "[HaremBed] Pawn map-label target was not found; "
                    + "occupant labels will remain visible.");
                return codes;
            }

            bool replaced = false;
            for (int i = 0; i < codes.Count; i++)
            {
                if (!codes[i].Calls(original))
                    continue;

                codes[i].operand = replacement;
                replaced = true;
            }

            if (!replaced)
            {
                Log.Warning(
                    "[HaremBed] Pawn map-label call was not found; "
                    + "occupant labels will remain visible.");
            }

            return codes;
        }

        public static void DrawMapPawnLabel(
            Pawn pawn,
            Vector2 pos,
            float alpha,
            float truncateToWidth,
            Dictionary<string, string> truncatedLabelsCache,
            GameFont font,
            bool alwaysDrawBg,
            bool alignCenter)
        {
            bool hide = HaremBedSettingsMod.HideSleepingOccupantLabels
                && HaremBedUtil.GetCurrentHaremBed(pawn) != null;
            if (hide)
                return;

            GenMapUI.DrawPawnLabel(
                pawn,
                pos,
                alpha,
                truncateToWidth,
                truncatedLabelsCache,
                font,
                alwaysDrawBg,
                alignCenter);
        }
    }
}
