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
            MethodInfo target = AccessTools.Method(
                typeof(MainTabWindow_Quests),
                "DoRow");
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Quest row icon entry point "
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
                harmony.Patch(target, postfix: postfix);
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
    }
}
