using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidQuestIconExtension : DefModExtension
    {
        public string iconPath;

        [Unsaved]
        private Texture2D cachedIcon;

        public Texture2D Icon
        {
            get
            {
                if (cachedIcon == null && !iconPath.NullOrEmpty())
                {
                    cachedIcon = ContentFinder<Texture2D>.Get(
                        iconPath,
                        false);
                }

                return cachedIcon;
            }
        }
    }

    internal static class MaidnoidQuestIconOverride
    {
        public static void TryInstall(Harmony harmony)
        {
            MethodInfo rowTarget = AccessTools.Method(
                typeof(MainTabWindow_Quests),
                "DoRow");
            MethodInfo detailsTarget = AccessTools.Method(
                typeof(MainTabWindow_Quests),
                "DoCharityIcon");
            if (rowTarget == null || detailsTarget == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Quest icon entry points "
                    + "was not found; per-chapter icons are inactive.");
                return;
            }

            try
            {
                var postfix = new HarmonyMethod(
                    typeof(MaidnoidQuestIconOverride),
                        nameof(DrawQuestIconPostfix))
                {
                    priority = Priority.Last
                };
                var detailsPostfix = new HarmonyMethod(
                    typeof(MaidnoidQuestIconOverride),
                    nameof(DrawSelectedQuestIconPostfix))
                {
                    priority = Priority.Last
                };
                harmony.Patch(rowTarget, postfix: postfix);
                harmony.Patch(detailsTarget, postfix: detailsPostfix);
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Per-chapter quest icon patch "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        public static void DrawQuestIconPostfix(Rect rect, Quest quest)
        {
            MaidnoidQuestIconExtension extension =
                quest?.root?.GetModExtension<MaidnoidQuestIconExtension>();
            Texture2D icon = extension?.Icon;
            if (icon == null)
            {
                return;
            }

            Rect timeRect = rect;
            timeRect.xMax -= 4f;
            timeRect.xMin = timeRect.xMax - 35f;

            Rect statusRect = rect;
            statusRect.xMax = timeRect.xMin;
            statusRect.xMin = statusRect.xMax - 60f;
            if (ModsConfig.IdeologyActive
                && quest.charity
                && !quest.Historical
                && !quest.dismissed)
            {
                statusRect.x -= 15f;
            }

            Rect iconRect = new Rect(
                statusRect.x - 15f,
                rect.y + rect.height / 2f - 7f,
                15f,
                15f);
            GUI.DrawTexture(iconRect, icon);
        }

        public static void DrawSelectedQuestIconPostfix(
            Rect innerRect,
            Quest ___selected)
        {
            MaidnoidQuestIconExtension extension =
                ___selected?.root
                    ?.GetModExtension<MaidnoidQuestIconExtension>();
            Texture2D icon = extension?.Icon;
            if (icon == null)
            {
                return;
            }

            bool charity =
                ___selected.charity && ModsConfig.IdeologyActive;
            Rect iconRect = new Rect(
                innerRect.xMax - 32f - 26f - 32f - 4f,
                innerRect.y,
                32f,
                32f);
            if (charity)
            {
                iconRect.x -= 36f;
            }

            GUI.DrawTexture(iconRect, icon);
        }
    }
}
