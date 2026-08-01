using UnityEngine;
using System.Collections.Generic;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// Implemented by pawn comps that expose a character-specific mission status.
    /// RimHUD support consumes this contract instead of depending on individual comps.
    /// </summary>
    public interface IMaidnoidPersonalMissionStatus
    {
        string GetPersonalMissionStatus();

        string GetCompactPersonalMissionStatus();
    }

    public static class MaidnoidPersonalMissionStatusUtility
    {
        public static string GetStatus(Pawn pawn)
        {
            if (pawn?.AllComps == null
                || pawn.Faction == null
                || !pawn.Faction.IsPlayer)
            {
                return null;
            }

            string combined = null;
            for (int i = 0; i < pawn.AllComps.Count; i++)
            {
                if (!(pawn.AllComps[i] is IMaidnoidPersonalMissionStatus source))
                {
                    continue;
                }

                string status = source.GetCompactPersonalMissionStatus();
                if (status.NullOrEmpty())
                {
                    continue;
                }

                combined = combined.NullOrEmpty() ? status : combined + "\n" + status;
            }

            return combined;
        }
    }

    [StaticConstructorOnStartup]
    public static class MagnaScoreStatusCompInjector
    {
        private const string MagnaDefName = "Mech_Magna";

        static MagnaScoreStatusCompInjector()
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(MagnaDefName);
            if (def?.race == null || !def.race.IsMechanoid)
            {
                return;
            }

            if (def.comps == null)
            {
                def.comps = new List<CompProperties>();
            }

            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_MagnaScoreStatus)
                {
                    return;
                }
            }

            def.comps.Add(new CompProperties_MagnaScoreStatus());
        }
    }

    public class CompProperties_MagnaScoreStatus : CompProperties
    {
        public CompProperties_MagnaScoreStatus()
        {
            compClass = typeof(Comp_MagnaScoreStatus);
        }
    }

    public class Comp_MagnaScoreStatus : ThingComp, IMaidnoidPersonalMissionStatus
    {
        public string GetPersonalMissionStatus()
        {
            return GetCompactPersonalMissionStatus();
        }

        public string GetCompactPersonalMissionStatus()
        {
            Pawn pawn = parent as Pawn;
            if (pawn?.Faction == null || !pawn.Faction.IsPlayer)
            {
                return null;
            }

            return "MaidnoidAdventures_RimHUD_MagnaScore".Translate(
                MagnaFortressArrivalAdapter.ReadStoredMorganScore());
        }
    }

    /// <summary>
    /// RimHUD CustomWidget API v1 entry point. This class deliberately has no compile-time
    /// reference to RimHUD so the compatibility remains a soft dependency.
    /// </summary>
    public static class RimHudPersonalMissionWidget
    {
        public static bool OnDraw(Pawn pawn, Rect rect)
        {
            string status = MaidnoidPersonalMissionStatusUtility.GetStatus(pawn);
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
