using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class MaidnoidQuestDisplayNameExtension : DefModExtension
    {
        public string number;
    }

    internal static class MaidnoidQuestDisplayName
    {
        public static void TryInstall(Harmony harmony)
        {
            TryPatchQuestNameResolution(harmony);
            TryPatchLoadedQuestRepair(harmony);
        }

        private static void TryPatchQuestNameResolution(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(QuestNode_ResolveQuestName),
                nameof(QuestNode_ResolveQuestName.Resolve));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Quest name resolution entry "
                    + "point was not found; chapter numbers are inactive.");
                return;
            }

            try
            {
                harmony.Patch(
                    target,
                    postfix: new HarmonyMethod(
                        typeof(MaidnoidQuestDisplayName),
                        nameof(ResolveQuestNamePostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Quest chapter number patch "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        private static void TryPatchLoadedQuestRepair(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(Quest),
                nameof(Quest.ExposeData));
            if (target == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Loaded quest repair entry "
                    + "point was not found; old ERR names remain unchanged.");
                return;
            }

            try
            {
                harmony.Patch(
                    target,
                    postfix: new HarmonyMethod(
                        typeof(MaidnoidQuestDisplayName),
                        nameof(QuestExposeDataPostfix)));
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[MaidnoidAdventures] Loaded quest name repair "
                    + "could not be installed: "
                    + exception.Message);
            }
        }

        public static void ResolveQuestNamePostfix()
        {
            Quest quest = QuestGen.quest;
            if (!ApplyToQuest(quest) || QuestGen.slate == null)
            {
                return;
            }

            QuestGen.slate.Set("resolvedQuestName", quest.name);
        }

        public static void QuestExposeDataPostfix(Quest __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ApplyToQuest(__instance);
            }
        }

        internal static bool ApplyToQuest(Quest quest)
        {
            MaidnoidQuestDisplayNameExtension extension =
                quest?.root?.GetModExtension<
                    MaidnoidQuestDisplayNameExtension>();
            if (extension?.number.NullOrEmpty() != false)
            {
                return false;
            }

            string title = StripOldGeneratedPrefix(quest.name);
            string formatted = "[" + extension.number + "]"
                + (title.NullOrEmpty() ? string.Empty : " " + title);
            if (string.Equals(quest.name, formatted, StringComparison.Ordinal))
            {
                return false;
            }

            quest.name = formatted;
            return true;
        }

        private static string StripOldGeneratedPrefix(string title)
        {
            title = title?.Trim() ?? string.Empty;
            if (title.StartsWith("ERR:", StringComparison.Ordinal))
            {
                title = title.Substring(4).TrimStart();
            }

            if (title.StartsWith("[", StringComparison.Ordinal))
            {
                int closingBracket = title.IndexOf(']');
                if (closingBracket > 0)
                {
                    title = title.Substring(closingBracket + 1).TrimStart();
                }
            }

            return title;
        }
    }
}
