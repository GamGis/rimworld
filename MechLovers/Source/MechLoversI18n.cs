using System.Collections.Generic;
using System.Text.RegularExpressions;
using Verse;

namespace MechLovers
{
    // 언어 독립적으로 바닐라 문자열을 인식하기 위한 헬퍼.
    // 이전에는 "결혼식 참여 중" 같은 한국어 리터럴을 직접 매칭해서, 게임 언어가
    // 한국어/영어가 아니면(예: 중국어) 감지·중복 제거·메시지 억제가 전부 깨졌다.
    // 여기서는 바닐라 번역 키를 런타임에 해석하거나 템플릿 고정 조각을 추출해
    // 어떤 언어에서도 동작하도록 한다.
    public static class MechLoversI18n
    {
        // 바닐라 결혼식 Lord 소속 표시. Pawn.GetInspectString이
        // LordReport + ": " + jobReport 형태로 조립하므로, 이 접두어로 라인을 식별한다.
        public static string MarriageLordPrefix => "LordReportAttendingMarriageCeremony".Translate();

        // 키드 템플릿에서 {PAWN1_labelShort} 같은 치환 토큰을 제거한 고정 문자열 조각.
        private static readonly Dictionary<string, string> _longestFragment = new Dictionary<string, string>();
        private static string _cacheLang;

        // 해당 키 템플릿(치환 전)의 가장 긴 고정 조각. 언어가 바뀌면 캐시를 비운다.
        private static string LongestLiteralFragment(string key)
        {
            string lang = LanguageDatabase.activeLanguage?.folderName;
            if (lang != _cacheLang)
            {
                _longestFragment.Clear();
                _cacheLang = lang;
            }

            if (_longestFragment.TryGetValue(key, out string cached))
            {
                return cached;
            }

            string longest = null;
            if (LanguageDatabase.activeLanguage != null
                && LanguageDatabase.activeLanguage.TryGetTextFromKey(key, out TaggedString template)
                && !template.NullOrEmpty())
            {
                foreach (string part in Regex.Split(template.ToString(), "\\{[^}]*\\}"))
                {
                    string s = part.Trim();
                    if (longest == null || s.Length > longest.Length)
                    {
                        longest = s;
                    }
                }
            }

            _longestFragment[key] = longest;
            return longest;
        }

        // text가 해당 키 템플릿의 고정 조각(가장 긴 것)을 포함하는지.
        // 짧은 조사/접속사("and", "(와)과")로 인한 오탐을 피하려 최소 길이를 둔다.
        public static bool ContainsKeyTemplate(string text, string key)
        {
            if (text.NullOrEmpty()) return false;
            string frag = LongestLiteralFragment(key);
            return !string.IsNullOrEmpty(frag) && frag.Length >= 4 && text.Contains(frag);
        }
    }
}
