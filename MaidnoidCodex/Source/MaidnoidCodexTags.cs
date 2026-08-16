using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MaidnoidCodex
{
    // 도감 태그.
    //
    // [왜 두 층인가] (창작마당 의견에서 출발)
    //   제안된 예시가 두 종류를 섞고 있었다.
    //     #소환 #운반 #4티어 #비전투 #대역폭4   <- def 에 이미 있는 값
    //     #동생 #누나 #아내 #마망              <- 사람마다 다른 값
    //
    //   앞쪽을 손으로 달게 하면 40기가 넘는 목록을 일일이 타이핑해야 하고,
    //   밸런스 패치로 대역폭이 바뀌면 태그가 거짓말이 된다.
    //   그래서 def 에서 뽑을 수 있는 것은 자동으로 만들고, 개인 분류만 저장한다.
    //
    //   검색은 둘을 구분하지 않는다. 쓰는 사람은 차이를 몰라도 된다.
    //
    // [자동 태그의 원칙]
    //   추측하지 않는다. def 에 그대로 있는 값만 태그로 만든다.
    //   "전투/비전투"는 넣지 않았다. 작업 목록이 비었다고 전투기가 아니고
    //   (터널러는 채굴과 전투를 겸한다) combatPower 의 경계도 자의적이다.
    //   근거 없는 자동 태그는 개인 태그보다 나쁘다. 틀렸는데 고칠 수가 없기 때문이다.
    //   그 구분이 필요한 사람은 개인 태그로 달면 된다.
    //
    // [개인 태그를 세이브가 아니라 설정에 두는 이유]
    //   "이 기체는 나에게 누나다"는 판단은 세이브에 속한 사실이 아니라 취향이다.
    //   새 게임을 시작해도 유지되는 편이 맞다.
    internal static class MaidnoidCodexTags
    {
        // 태그 하나의 최대 길이. UI 가 깨지지 않을 정도로만 제한한다.
        public const int MaxTagLength = 16;

        // 한 기체에 달 수 있는 개인 태그 수. 화면에 들어가는 선.
        public const int MaxPersonalTagsPerEntry = 12;

        // ---------- 자동 태그 ----------

        private static readonly Dictionary<string, List<string>> AutoCache =
            new Dictionary<string, List<string>>();

        public static void ClearCache()
        {
            AutoCache.Clear();
        }

        public static IReadOnlyList<string> AutoTags(MaidnoidCodexEntry entry)
        {
            if (entry?.ThingDef == null)
            {
                return new List<string>();
            }

            if (AutoCache.TryGetValue(entry.DefName, out List<string> cached))
            {
                return cached;
            }

            var tags = new List<string>();
            ThingDef def = entry.ThingDef;

            // 사단
            string divisionKey =
                MaidnoidCodexCatalog.DivisionLabelKey(entry.DivisionId);
            if (!divisionKey.NullOrEmpty())
            {
                Add(tags, divisionKey.Translate());
            }

            // 연구 단계
            string tierKey = MaidnoidCodexCatalog.ResearchTierLabelKey(
                MaidnoidCodexCatalog.ResearchTier(entry));
            if (!tierKey.NullOrEmpty())
            {
                Add(tags, tierKey.Translate());
            }

            // 체급
            MechWeightClassDef weight = def.race?.mechWeightClass;
            if (weight != null)
            {
                Add(tags, weight.LabelCap);
            }

            // 대역폭. 소수점이 붙는 값은 없지만 형식은 맞춰 둔다.
            float bandwidth = def.GetStatValueAbstract(StatDefOf.BandwidthCost);
            if (bandwidth > 0f)
            {
                Add(tags, "MaidnoidCodex_TagBandwidth".Translate(
                    bandwidth.ToString("0.##")));
            }

            // 가능한 작업. 운반, 채굴 같은 것이 여기서 나온다.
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

        private static void Add(List<string> tags, string value)
        {
            if (value.NullOrEmpty())
            {
                return;
            }

            string trimmed = value.Trim();
            if (trimmed.Length == 0 || tags.Contains(trimmed))
            {
                return;
            }

            tags.Add(trimmed);
        }

        // ---------- 개인 태그 ----------

        private static Dictionary<string, List<string>> Store =>
            MaidnoidCodexMod.Settings?.personalTags;

        public static IReadOnlyList<string> PersonalTags(string defName)
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null || defName.NullOrEmpty())
            {
                return new List<string>();
            }

            return store.TryGetValue(defName, out List<string> tags)
                   && tags != null
                ? (IReadOnlyList<string>)tags
                : new List<string>();
        }

        // 태그를 더한다. 이미 있으면 아무 일도 하지 않는다.
        // 반환값은 실제로 추가됐는가.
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

            if (tags.Count >= MaxPersonalTagsPerEntry)
            {
                return false;
            }

            if (tags.Any(existing => Matches(existing, tag)))
            {
                return false;
            }

            tags.Add(tag);
            MaidnoidCodexMod.SaveSettings();
            return true;
        }

        public static void RemovePersonalTag(string defName, string tag)
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null || defName.NullOrEmpty())
            {
                return;
            }

            if (!store.TryGetValue(defName, out List<string> tags)
                || tags == null)
            {
                return;
            }

            tags.RemoveAll(existing => Matches(existing, tag));
            if (tags.Count == 0)
            {
                // 빈 목록을 남기면 저장 파일만 커진다.
                store.Remove(defName);
            }

            MaidnoidCodexMod.SaveSettings();
        }

        // 지금까지 쓴 개인 태그 전부. 입력할 때 추천 목록으로 쓴다.
        // 40기를 넘는 목록에서 같은 태그를 손으로 다시 치게 하면 오타로 갈라진다.
        public static List<string> AllPersonalTags()
        {
            Dictionary<string, List<string>> store = Store;
            if (store == null)
            {
                return new List<string>();
            }

            var all = new List<string>();
            foreach (List<string> tags in store.Values)
            {
                if (tags == null)
                {
                    continue;
                }

                foreach (string tag in tags)
                {
                    if (!all.Any(existing => Matches(existing, tag)))
                    {
                        all.Add(tag);
                    }
                }
            }

            all.Sort(string.CompareOrdinal);
            return all;
        }

        // 앞의 # 과 공백을 떼고 길이를 자른다.
        // 사용자는 "#아내" 라고 칠 수도 있고 "아내" 라고 칠 수도 있다. 같은 것으로 본다.
        public static string Normalize(string raw)
        {
            if (raw == null)
            {
                return string.Empty;
            }

            // 구분자는 저장 형식이 쓰므로 태그에 들어가면 안 된다.
            string tag = raw
                .Replace(MaidnoidCodexSettings.TagSeparator, string.Empty)
                .Trim()
                .TrimStart('#')
                .Trim();
            if (tag.Length > MaxTagLength)
            {
                tag = tag.Substring(0, MaxTagLength);
            }

            return tag;
        }

        private static bool Matches(string left, string right)
        {
            return string.Equals(
                left?.Trim(),
                right?.Trim(),
                System.StringComparison.OrdinalIgnoreCase);
        }

        // ---------- 검색 ----------

        // 이름, 일련번호, 자동 태그, 개인 태그를 한 번에 훑는다.
        // 공백으로 나눈 여러 낱말은 전부 만족해야 한다(AND).
        // "대역폭4 누나" 처럼 자동 태그와 개인 태그를 섞어 좁힐 수 있게 하려는 것이다.
        public static bool MatchesSearch(MaidnoidCodexEntry entry, string query)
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

            // 화면에 보이는 것만 찾는다.
            //
            // `DefName` 은 넣지 않는다. 한국어로 플레이하면서 "sti" 를 치면
            // `Mech_Misti`, `Mech_Sisti`, `Mech_Consti` 가 한꺼번에 걸렸다(사용자 제보).
            // 보이지도 않는 영문 defName 이 걸리면 왜 나왔는지 알 수가 없다.
            // 라벨은 언어에 따라 번역되므로, 이렇게 해야 어느 언어로 플레이하든
            // "화면에 보이는 이름으로 찾는다" 는 규칙이 똑같이 성립한다.
            // 일련번호(ST-05 등)는 카드에 표시되므로 남긴다.
            var haystack = new List<string>
            {
                entry.Label.ToString(),
                entry.SerialCode
            };
            haystack.AddRange(AutoTags(entry));
            haystack.AddRange(PersonalTags(entry.DefName));

            foreach (string word in words)
            {
                bool hit = haystack.Any(value =>
                    !value.NullOrEmpty()
                    && value.IndexOf(
                        word,
                        System.StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hit)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
