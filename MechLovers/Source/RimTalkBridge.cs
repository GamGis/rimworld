using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MechLovers
{
    // RimTalk integration bridge.
    // RimTalk is optional; this bridge silently disables itself when RimTalk is not loaded.
    //
    // RimTalk 1.6 structure confirmed from DLL:
    // - PersonaEditorWindow reads PersonaService.GetPersonality(pawn).
    // - PersonaService.Get/SetPersonality reads/writes Hediff_Persona.GetOrAddNew(pawn).Personality.
    // - We use PersonaService first and fall back to direct Hediff_Persona.Personality access.
    public static class RimTalkBridge
    {
        private static bool _init;

        private static Type _personaServiceType;
        private static MethodInfo _getPersonality;
        private static MethodInfo _setPersonality;

        private static Type _hediffPersonaType;
        private static MethodInfo _getOrAddNew;
        private static FieldInfo _personalityField;

        private static Type _constantType;
        private static MethodInfo _personaMechGetter;
        private static PropertyInfo _personalityDataPersonaProp;

        private static string _defaultMech;
        private static HashSet<string> _ourTexts;

        private static void Init()
        {
            if (_init) return;
            _init = true;

            _personaServiceType = AccessTools.TypeByName("RimTalk.Data.PersonaService");
            if (_personaServiceType != null)
            {
                _getPersonality = AccessTools.Method(_personaServiceType, "GetPersonality", new[] { typeof(Pawn) });
                _setPersonality = AccessTools.Method(_personaServiceType, "SetPersonality", new[] { typeof(Pawn), typeof(string) });
            }

            _hediffPersonaType = AccessTools.TypeByName("RimTalk.Data.Hediff_Persona");
            if (_hediffPersonaType != null)
            {
                _getOrAddNew = AccessTools.Method(_hediffPersonaType, "GetOrAddNew", new[] { typeof(Pawn) });
                _personalityField = AccessTools.Field(_hediffPersonaType, "Personality");
            }

            _constantType = AccessTools.TypeByName("RimTalk.Data.Constant");
            if (_constantType != null)
            {
                _personaMechGetter = AccessTools.PropertyGetter(_constantType, "PersonaMech");
            }

            Type personalityDataType = AccessTools.TypeByName("RimTalk.Data.PersonalityData");
            if (personalityDataType != null)
            {
                _personalityDataPersonaProp = personalityDataType.GetProperty("Persona", BindingFlags.Public | BindingFlags.Instance);
            }

            _defaultMech = ResolveDefaultMechPersona();
        }

        private static string ResolveDefaultMechPersona()
        {
            // 1) Prefer RimTalk's own default mech persona object.
            //    This stays correct across languages and minor translation changes.
            try
            {
                if (_personaMechGetter != null && _personalityDataPersonaProp != null)
                {
                    object defaultMechData = _personaMechGetter.Invoke(null, null);
                    string persona = _personalityDataPersonaProp.GetValue(defaultMechData) as string;
                    if (!string.IsNullOrEmpty(persona)) return persona;
                }
            }
            catch { }

            // 2) Fallback: current RimTalk translation key.
            try
            {
                string translated = "RimTalk.Persona.Mech".Translate();
                if (!string.IsNullOrEmpty(translated)) return translated;
            }
            catch { }

            return null;
        }

        public static bool Active
        {
            get
            {
                Init();
                bool serviceReady = _personaServiceType != null && _getPersonality != null && _setPersonality != null;
                bool directReady = _hediffPersonaType != null && _getOrAddNew != null && _personalityField != null;
                return serviceReady || directReady;
            }
        }

        // MechLovers가 적용한 RimTalk 페르소나 텍스트 집합.
        // 비어있음/기본값/우리 텍스트일 때만 자동 교체하고, 사용자가 수정한 커스텀 페르소나는 보존한다.
        //
        // 언어 교차 버그 수정: DefDatabase의 rimTalkPersona는 "현재 언어" 값만 담는다.
        // 한국어로 페르소나가 적용되어 세이브에 저장된 뒤 중국어 등으로 켜면, 저장된 한국어
        // 텍스트가 이 집합(현재=중국어)에 없어서 "사용자 커스텀"으로 오인 → 재번역이 막혔다.
        // 그래서 우리가 배포한 모든 언어(한국어 원본 + 영어)의 페르소나 원문을 상시 포함시켜,
        // 이전 언어로 적용된 페르소나도 우리 것으로 인식하고 활성 언어로 다시 번역되게 한다.
        // ※ PersonalityDefs.xml(한국어 원본) 및 English DefInjected와 동기화 유지.
        private static readonly string[] ShippedPersonaTexts =
        {
            // 한국어 (Def 원본)
            "충직한 메카노이드: 주인을 향한 헌신과 보호 본능 - 따뜻하지만 단호하고, 늘 곁을 지키려는 어조.",
            "새침한 메카노이드: 무뚝뚝하고 거리를 두지만 속은 다정 - 툴툴대면서도 챙기고, 칭찬에 약한 어조.",
            "응석받이 메카노이드: 주인을 졸졸 따르며 관심을 갈구 - 어리광 섞이고, 외로움을 잘 타는 어조.",
            "우아한 메카노이드: 품위 있고 도도함 - 세련되고 정제된 표현, 가끔 콧대 높은 어조.",
            "상냥한 메카노이드: 다정하고 배려 깊음 - 부드럽고 따뜻하게 위로하는 어조.",
            "성실한 메카노이드: 묵묵하고 근면 - 임무와 효율을 중시하는 간결하고 차분한 어조.",
            "덜렁대는 메카노이드: 허당스럽고 실수 잦지만 밝음 - 엉뚱하고 친근한 어조.",
            // English (DefInjected)
            "Loyal Guardian-bot: Devoted and protective of its owner - warm yet firm, always staying close.",
            "Prim Machine: Brusque and distant but soft inside - grumbles while caring, weak to praise.",
            "Clingy Machine: Follows its owner around craving attention - childish, easily lonely tone.",
            "Elegant Machine: Graceful and haughty - refined phrasing, occasionally proud.",
            "Kind Machine: Gentle and considerate - soft, warm, comforting tone.",
            "Diligent Machine: Quiet and hardworking - concise, calm, values duty and efficiency.",
            "Clumsy Machine: Ditzy and error-prone but cheerful - quirky, friendly tone.",
        };

        private static HashSet<string> OurTexts()
        {
            if (_ourTexts != null) return _ourTexts;

            _ourTexts = new HashSet<string>();
            // 활성 언어의 현재 def 값
            foreach (PersonalityDef pd in DefDatabase<PersonalityDef>.AllDefsListForReading)
            {
                if (!string.IsNullOrEmpty(pd.rimTalkPersona))
                {
                    _ourTexts.Add(Normalize(pd.rimTalkPersona));
                }
            }
            // 배포된 모든 언어의 원문(이전 세션에서 다른 언어로 적용됐던 경우 인식용)
            foreach (string t in ShippedPersonaTexts)
            {
                _ourTexts.Add(Normalize(t));
            }

            return _ourTexts;
        }

        private static string Normalize(string text)
        {
            if (text == null) return null;
            return string.Join(" ", text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        private static bool LooksLikeRimTalkDefaultMech(string cur)
        {
            string normalizedCur = Normalize(cur);
            if (string.IsNullOrEmpty(normalizedCur)) return true;

            string normalizedDefault = Normalize(_defaultMech);
            if (!string.IsNullOrEmpty(normalizedDefault) && normalizedCur == normalizedDefault) return true;

            // Conservative fallback for translated/default mech persona text.
            if (normalizedCur.Contains("로봇") && normalizedCur.Contains("차갑") && normalizedCur.Contains("논리") && normalizedCur.Contains("데이터")) return true;
            if (normalizedCur.IndexOf("robot", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("logical", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("data", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            return false;
        }

        private static string GetCurrentPersona(Pawn mech)
        {
            // 1) RimTalk service path.
            try
            {
                if (_getPersonality != null)
                {
                    string cur = _getPersonality.Invoke(null, new object[] { mech }) as string;
                    if (cur != null) return cur;
                }
            }
            catch { }

            // 2) Fallback: direct Hediff_Persona.Personality field.
            try
            {
                object hediff = _getOrAddNew?.Invoke(null, new object[] { mech });
                if (hediff != null && _personalityField != null)
                {
                    return _personalityField.GetValue(hediff) as string;
                }
            }
            catch { }

            return null;
        }

        private static bool SetPersona(Pawn mech, string ourText)
        {
            // 1) RimTalk service path.
            try
            {
                if (_setPersonality != null)
                {
                    _setPersonality.Invoke(null, new object[] { mech, ourText });
                    string after = GetCurrentPersona(mech);
                    if (Normalize(after) == Normalize(ourText)) return true;
                }
            }
            catch { }

            // 2) Fallback: direct Hediff_Persona.Personality field.
            try
            {
                object hediff = _getOrAddNew?.Invoke(null, new object[] { mech });
                if (hediff != null && _personalityField != null)
                {
                    _personalityField.SetValue(hediff, ourText);
                    string after = _personalityField.GetValue(hediff) as string;
                    return Normalize(after) == Normalize(ourText);
                }
            }
            catch { }

            return false;
        }

        public static void TryApply(Pawn mech, string ourText)
        {
            if (mech == null || string.IsNullOrEmpty(ourText)) return;
            if (!Active) return;

            // Do not block on VocalLinkImplant/RimTalk_PersonaData defName checks.
            // RimTalk's PersonaService can create/update the hidden persona data itself,
            // and some RimTalk builds/translations use different defNames for visible access hediffs.
            string cur = GetCurrentPersona(mech);
            string nCur = Normalize(cur);
            string nOur = Normalize(ourText);

            if (nCur == nOur) return;

            bool safe = string.IsNullOrEmpty(nCur)
                || LooksLikeRimTalkDefaultMech(cur)
                || OurTexts().Contains(nCur);

            if (!safe) return;

            SetPersona(mech, ourText);
        }
    }
}
