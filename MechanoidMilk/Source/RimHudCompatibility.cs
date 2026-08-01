using UnityEngine;
using Verse;

namespace MechanoidMilk
{
    public static class MilkingStatusUtility
    {
        public static string GetStatus(Pawn pawn)
        {
            if (pawn == null
                || pawn.Dead
                || pawn.RaceProps == null
                || !pawn.RaceProps.IsMechanoid
                || !MilkRegistry.IsMilkable(pawn.def)
                || pawn.Faction == null
                || !pawn.Faction.IsPlayer)
            {
                return null;
            }

            if (MechBabyCompat.IsMechBabyLoaded
                && MechanoidMilkSettings.requireMotherhood
                && !MechBabyCompat.HasMotherhood(pawn))
            {
                return null;
            }

            MilkTracker tracker = MilkTracker.Get;
            MilkEntry entry = MilkRegistry.GetEntry(pawn.def);
            if (tracker == null || entry == null)
            {
                return null;
            }

            if (tracker.CanBeMilked(pawn))
            {
                return "MechMilk_ReadyToMilk".Translate();
            }

            float progress = tracker.GetMilkProgress(pawn);
            float daysRemaining = Mathf.Max(
                0f,
                (1f - progress) * ((float)entry.EffectiveIntervalTicks / 60000f));
            return "MechMilk_NextMilking".Translate(daysRemaining.ToString("F1"));
        }
    }

    /// <summary>
    /// RimHUD CustomWidget API v1 entry point. RimHUD remains an optional dependency.
    /// </summary>
    public static class RimHudMilkingStatusWidget
    {
        public static bool OnDraw(Pawn pawn, Rect rect)
        {
            string status = MilkingStatusUtility.GetStatus(pawn);
            if (status.NullOrEmpty())
            {
                return false;
            }

            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            bool previousWordWrap = Text.WordWrap;
            try
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.WordWrap = true;
                Widgets.Label(rect, status);
            }
            finally
            {
                Text.Font = previousFont;
                Text.Anchor = previousAnchor;
                Text.WordWrap = previousWordWrap;
            }

            return true;
        }

        public static float GetMaxHeight()
        {
            return 24f;
        }
    }
}
