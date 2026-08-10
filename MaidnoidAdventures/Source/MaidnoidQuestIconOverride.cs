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
                var detailsPrefix = new HarmonyMethod(
                    typeof(MaidnoidQuestIconOverride),
                    nameof(SuppressSelectedVanillaIconPrefix))
                {
                    priority = Priority.First
                };
                harmony.Patch(rowTarget, postfix: postfix);
                harmony.Patch(
                    detailsTarget,
                    prefix: detailsPrefix,
                    postfix: detailsPostfix);
                SuppressVefQuestChainIcons(harmony);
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
            Texture2D icon = GetCustomIcon(___selected);
            if (icon == null)
            {
                return;
            }

            Rect iconRect = new Rect(
                innerRect.xMax - 32f - 26f - 32f - 4f,
                innerRect.y,
                32f,
                32f);

            GUI.DrawTexture(iconRect, icon);
        }

        public static bool SuppressSelectedVanillaIconPrefix(
            Quest ___selected)
        {
            return GetCustomIcon(___selected) == null;
        }

        private static Texture2D GetCustomIcon(Quest quest)
        {
            return quest?.root
                ?.GetModExtension<MaidnoidQuestIconExtension>()
                ?.Icon;
        }

        // VEF의 QuestChainExtension도 DoRow/DoCharityIcon postfix에서 같은
        // 좌표에 체인 아이콘을 그린다. 투명 텍스처를 덧그리거나 배경으로 덮으면
        // 각각 아이콘 겹침과 네모난 패널 자국이 생긴다. VEF 전체를 끄지 않고,
        // MA 전용 아이콘을 가진 임무에서만 VEF의 두 그리기 메서드를 건너뛴다.
        private static void SuppressVefQuestChainIcons(Harmony harmony)
        {
            Type rowPatchType = AccessTools.TypeByName(
                "VEF.Storyteller."
                + "VanillaExpandedFramework_MainTabWindow_Quests_DoRow_Patch");
            Type detailsPatchType = AccessTools.TypeByName(
                "VEF.Storyteller."
                + "VanillaExpandedFramework_MainTabWindow_Quests_"
                + "DoCharityIcon_Patch");
            if (rowPatchType == null || detailsPatchType == null)
            {
                return;
            }

            MethodInfo rowPostfix = AccessTools.Method(rowPatchType, "Postfix");
            MethodInfo detailsPostfix =
                AccessTools.Method(detailsPatchType, "Postfix");
            if (rowPostfix == null || detailsPostfix == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] VEF quest-chain icon methods were "
                    + "not found; chapter icons may overlap chain icons.");
                return;
            }

            harmony.Patch(
                rowPostfix,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidQuestIconOverride),
                    nameof(SuppressVefRowIconPrefix)));
            harmony.Patch(
                detailsPostfix,
                prefix: new HarmonyMethod(
                    typeof(MaidnoidQuestIconOverride),
                    nameof(SuppressVefDetailsIconPrefix)));
        }

        // VEF row postfix의 두 번째 원본 인수(Quest quest).
        public static bool SuppressVefRowIconPrefix(Quest __1)
        {
            return GetCustomIcon(__1) == null;
        }

        // VEF details postfix의 세 번째 원본 인수(Quest ___selected).
        public static bool SuppressVefDetailsIconPrefix(Quest __2)
        {
            return GetCustomIcon(__2) == null;
        }
    }
}
