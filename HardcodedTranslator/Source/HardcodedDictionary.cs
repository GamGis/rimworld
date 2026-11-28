using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using RimWorld.IO;
using Verse;

namespace HardcodedTranslator
{
    /// <summary>
    /// 다른 모드 DLL에 박혀 있는 문자열을 화면에 그리기 직전에 바꾸는 사전.
    ///
    /// [사전 위치]
    /// 실행 중인 모든 모드의 Languages/(현재 언어)/Hardcoded/*.xml 을 읽는다.
    /// 번역 폴더에 Keyed, DefInjected 와 나란히 Hardcoded 폴더만 두면 되므로,
    /// 개별 번역 모드든 RMK 같은 통합팩이든 따로 설정할 필요가 없다.
    /// 경로는 LoadedLanguage.AllDirectories 가 LoadFolders 규칙대로 골라 준다.
    ///
    /// [규칙 종류]
    ///   from     : 문자열 전체가 정확히 같을 때 바꾼다.
    ///   pattern  : 정규식이 문자열 전체와 맞을 때 바꾼다. to 에서 $1 같은 그룹을 쓴다.
    ///   fragment : 문자열 어디에 있든 그 부분만 바꾼다. "A " + 값 + " B" 처럼
    ///              코드에서 이어 붙인 문장의 고정된 조각에 쓴다.
    /// 순서는 from, pattern(처음 맞는 하나), fragment(전부) 순이다.
    ///
    /// [성능]
    /// 글자 그리기는 프레임마다 수천 번 불린다. 한 번 계산한 결과는 원문을 키로
    /// 캐시하므로 같은 문자열은 사전 조회 한 번으로 끝난다. 숫자가 바뀌는 문장처럼
    /// 원문이 계속 새로 생기면 캐시가 커지므로 상한을 넘으면 비운다.
    /// 규칙이 하나도 없으면 아무것도 하지 않는다.
    ///
    /// [조사]
    /// 여기서 바꾼 문자열은 Translate 를 거치지 않으므로 (이)가 같은 조사 표기가
    /// 풀리지 않는다. 사전의 to 에는 조사 없는 문장을 쓴다.
    /// </summary>
    internal static class HardcodedDictionary
    {
        private const string FolderName = "Hardcoded";
        private const int CacheLimit = 20000;
        private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(25);

        private static readonly Dictionary<string, string> Exact =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly List<KeyValuePair<Regex, string>> Patterns =
            new List<KeyValuePair<Regex, string>>();
        private static readonly List<KeyValuePair<string, string>> Fragments =
            new List<KeyValuePair<string, string>>();
        // 두 세대 캐시. 시계나 좌표처럼 매번 바뀌는 글자가 캐시를 채우는데, 한도에서 통째로
        // 비우면 늘 쓰는 글자까지 한꺼번에 다시 계산해야 한다. 가득 찬 세대를 `이전`으로 넘기고,
        // 이전 세대에서 다시 쓰인 글자만 현재 세대로 올린다. 쓰이지 않는 글자는 다음 교체 때 사라진다.
        private const int GenerationLimit = CacheLimit / 2;
        private static Dictionary<string, string> Cache =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static Dictionary<string, string> Previous =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly object Gate = new object();

        internal static bool Active { get; private set; }

        internal static string Apply(string text)
        {
            if (!Active || string.IsNullOrEmpty(text))
            {
                return text;
            }
            lock (Gate)
            {
                if (Cache.TryGetValue(text, out string cached))
                {
                    return cached;
                }
                if (!Previous.TryGetValue(text, out string result))
                {
                    result = Compute(text);
                }
                if (Cache.Count >= GenerationLimit)
                {
                    Dictionary<string, string> recycled = Previous;
                    Previous = Cache;
                    recycled.Clear();
                    Cache = recycled;
                }
                Cache[text] = result;
                return result;
            }
        }

        private static string Compute(string text)
        {
            if (Exact.TryGetValue(text, out string exact))
            {
                return exact;
            }
            for (int i = 0; i < Patterns.Count; i++)
            {
                try
                {
                    Match match = Patterns[i].Key.Match(text);
                    if (match.Success)
                    {
                        return match.Result(Patterns[i].Value);
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    // All UI uses this entry point. Disable a pathological rule once,
                    // keeping ordinary labels and the remaining dictionary usable.
                    Log.Warning("[HardcodedTranslator] 처리 시간 초과로 정규식 사용 중지: " + Patterns[i].Key);
                    Patterns.RemoveAt(i--);
                }
            }
            string result = text;
            for (int i = 0; i < Fragments.Count; i++)
            {
                if (result.IndexOf(Fragments[i].Key, StringComparison.Ordinal) >= 0)
                {
                    result = result.Replace(Fragments[i].Key, Fragments[i].Value);
                }
            }
            return result;
        }

        internal static void Load()
        {
            Exact.Clear();
            Patterns.Clear();
            Fragments.Clear();
            Cache.Clear();
            Previous.Clear();
            Active = false;

            LoadedLanguage language = LanguageDatabase.activeLanguage;
            if (language == null)
            {
                return;
            }
            int files = 0;
            foreach (Tuple<VirtualDirectory, ModContentPack, string> entry in language.AllDirectories)
            {
                VirtualDirectory folder = entry.Item1.GetDirectory(FolderName);
                if (!folder.Exists)
                {
                    continue;
                }
                foreach (VirtualFile file in folder.GetFiles("*.xml", SearchOption.AllDirectories))
                {
                    try
                    {
                        LoadFile(file);
                        files++;
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("[HardcodedTranslator] 사전 파일을 읽지 못했습니다: " + file.FullPath + "\n" + ex.Message);
                    }
                }
            }
            Active = Exact.Count + Patterns.Count + Fragments.Count > 0;
            if (Active)
            {
                Log.Message("[HardcodedTranslator] " + language.folderName + ": 파일 " + files + "개, 정확 일치 "
                    + Exact.Count + "개, 정규식 " + Patterns.Count + "개, 조각 " + Fragments.Count + "개");
            }
        }

        private static void LoadFile(VirtualFile file)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(file.ReadAllText());
            if (doc.DocumentElement == null)
            {
                return;
            }
            foreach (XmlNode node in doc.DocumentElement.ChildNodes)
            {
                if (node.NodeType != XmlNodeType.Element)
                {
                    continue;
                }
                string to = Unescape(node["to"]?.InnerText);
                if (to == null)
                {
                    continue;
                }
                string from = Unescape(node["from"]?.InnerText);
                string pattern = node["pattern"]?.InnerText;
                string fragment = Unescape(node["fragment"]?.InnerText);
                if (!string.IsNullOrEmpty(from))
                {
                    // 같은 원문이 여러 파일에 있으면 먼저 읽힌 쪽을 쓴다(로드 순서상 위의 모드).
                    if (!Exact.ContainsKey(from))
                    {
                        Exact[from] = to;
                    }
                }
                else if (!string.IsNullOrEmpty(pattern))
                {
                    try
                    {
                        // $ also matches just before a final newline; dictionaries require the entire input.
                        Regex regex = new Regex(@"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant, PatternTimeout);
                        Patterns.Add(new KeyValuePair<Regex, string>(regex, to));
                    }
                    catch (ArgumentException ex)
                    {
                        Log.Warning("[HardcodedTranslator] 잘못된 정규식 건너뜀 (" + file.Name + "): " + pattern + "\n" + ex.Message);
                    }
                }
                else if (!string.IsNullOrEmpty(fragment))
                {
                    Fragments.Add(new KeyValuePair<string, string>(fragment, to));
                }
            }
        }

        // Keyed 와 같은 표기를 쓴다: \n 은 줄바꿈.
        private static string Unescape(string value)
        {
            return value?.Replace("\\n", "\n");
        }
    }
}
