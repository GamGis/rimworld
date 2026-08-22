using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// MA 도감의 자동 태그, 개인 태그, 검색을 한곳에서 소유한다.
    /// 자동 태그는 Def에 확정된 값만 사용하고 개인 태그는 모드 설정에 저장한다.
    /// </summary>
    internal static class MaidnoidCodexTags
    {
        public const int MaxTagLength = 16;

        public const int MaxPersonalTagsPerEntry = 12;

        private static readonly Dictionary<string, List<string>> AutoCache =
            new Dictionary<string, List<string>>();

        private static Dictionary<string, List<string>> Store =>
            MaidnoidAdventuresMod.Settings?.personalCodexTags;

        public static IReadOnlyList<string> AutoTags(
            MaidnoidCodexEntry entry)
        {
            if (entry?.ThingDef == null)
            {
                return Array.Empty<string>();
            }

            if (AutoCache.TryGetValue(entry.DefName, out List<string> cached))
            {
                return cached;
            }

            var tags = new List<string>();
            ThingDef def = entry.ThingDef;

            Add(tags, MaidnoidCodexCatalog
                .DivisionLabelKey(entry.DivisionId)
                .Translate());

            RecipeDef recipe = entry.ProductionRecipe;
            if (recipe?.researchPrerequisite != null)
            {
                Add(tags, recipe.researchPrerequisite.LabelCap);
            }
            if (recipe != null
                && !recipe.researchPrerequisites.NullOrEmpty())
            {
                foreach (ResearchProjectDef project
                         in recipe.researchPrerequisites)
                {
                    Add(tags, project?.LabelCap);
                }
            }

            MechWeightClassDef weight = def.race?.mechWeightClass;
            if (weight != null)
            {
                Add(tags, weight.LabelCap);
            }

            float bandwidth = def.GetStatValueAbstract(
                StatDefOf.BandwidthCost);
            if (bandwidth > 0f)
            {
                Add(tags, "MaidnoidAdventures_Codex_TagBandwidth".Translate(
                    bandwidth.ToString("0.##")));
            }

            List<WorkTypeDef> works = def.race?.mechEnabledWorkTypes;
            if (!works.NullOrEmpty())
            {
                foreach (WorkTypeDef work in works)
                {
                    if (work == null)
                    {
                        continue;
                    }

                    string label = work.labelShort.NullOrEmpty()
                        ? work.label
                        : work.labelShort;
                    Add(tags, label.CapitalizeFirst());
                }
            }

            AutoCache[entry.DefName] = tags;
            return tags;
        }

        private static void Add(List<string> tags, TaggedString value)
        {
            Add(tags, value.ToString());
        }

        private static void Add(List<string> tags, string value)
        {
            if (value.NullOrEmpty())
            {
                return;
            }

            string trimmed = value.Trim();
            if (trimmed.Length == 0
                || tags.Any(existing => Matches(existing, trimmed)))
            {
                return;
            }

            tags.Add(trimmed);
        }

        public static IReadOnlyList<string> PersonalTags(string defName)
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null || defName.NullOrEmpty())
            {
                return Array.Empty<string>();
            }

            return store.TryGetValue(defName, out List<string> tags)
                   && tags != null
                ? (IReadOnlyList<string>)tags
                : Array.Empty<string>();
        }

        public static bool AddPersonalTag(string defName, string raw)
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null || defName.NullOrEmpty())
            {
                return false;
            }

            string tag = Normalize(raw);
            if (tag.NullOrEmpty())
            {
                return false;
            }

            if (!store.TryGetValue(defName, out List<string> tags)
                || tags == null)
            {
                tags = new List<string>();
                store[defName] = tags;
            }

            if (tags.Count >= MaxPersonalTagsPerEntry
                || tags.Any(existing => Matches(existing, tag)))
            {
                return false;
            }

            tags.Add(tag);
            MaidnoidAdventuresMod.SaveSettings();
            return true;
        }

        public static void RemovePersonalTag(string defName, string tag)
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null || defName.NullOrEmpty()
                || !store.TryGetValue(defName, out List<string> tags)
                || tags == null)
            {
                return;
            }

            tags.RemoveAll(existing => Matches(existing, tag));
            if (tags.Count == 0)
            {
                store.Remove(defName);
            }

            MaidnoidAdventuresMod.SaveSettings();
        }

        public static List<string> AllPersonalTags()
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null)
            {
                return new List<string>();
            }

            var result = new List<string>();
            foreach (List<string> tags in store.Values)
            {
                if (tags == null)
                {
                    continue;
                }

                foreach (string tag in tags)
                {
                    if (!result.Any(existing => Matches(existing, tag)))
                    {
                        result.Add(tag);
                    }
                }
            }

            result.Sort(string.CompareOrdinal);
            return result;
        }

        public static string Normalize(string raw)
        {
            if (raw == null)
            {
                return string.Empty;
            }

            string tag = raw
                .Replace(
                    MaidnoidAdventuresSettings.CodexTagSeparator,
                    string.Empty)
                .Trim()
                .TrimStart('#')
                .Trim();
            if (tag.Length > MaxTagLength)
            {
                tag = tag.Substring(0, MaxTagLength);
            }

            return tag;
        }

        /// <summary>
        /// 이름, 화면에 보이는 일련번호, 자동 태그, 개인 태그를 AND 검색한다.
        /// 미식별 기체는 이름과 능력치를 공개하지 않고 이미 보이는 일련번호만 찾는다.
        /// </summary>
        public static bool MatchesSearch(
            MaidnoidCodexEntry entry,
            MaidnoidCodexState state,
            string query)
        {
            if (query.NullOrEmpty())
            {
                return true;
            }

            if (entry == null)
            {
                return false;
            }

            string[] words = query
                .Split(' ')
                .Select(word => word.Trim().TrimStart('#'))
                .Where(word => word.Length > 0)
                .ToArray();
            if (words.Length == 0)
            {
                return true;
            }

            var haystack = new List<string> { entry.SerialCode };
            if (state != MaidnoidCodexState.Unknown)
            {
                haystack.Add(entry.Label.ToString());
                haystack.AddRange(AutoTags(entry));
                haystack.AddRange(PersonalTags(entry.DefName));
            }

            return words.All(word => haystack.Any(value =>
                !value.NullOrEmpty()
                && value.IndexOf(
                    word,
                    StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static bool Matches(string left, string right)
        {
            return string.Equals(
                left?.Trim(),
                right?.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
