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

        // All MechLovers RimTalk persona texts.
        // We auto-replace only empty/default/our own texts, preserving user-edited custom personas.
        private static HashSet<string> OurTexts()
        {
            if (_ourTexts != null) return _ourTexts;

            _ourTexts = new HashSet<string>();
            foreach (PersonalityDef pd in DefDatabase<PersonalityDef>.AllDefsListForReading)
            {
                if (!string.IsNullOrEmpty(pd.rimTalkPersona))
                {
                    _ourTexts.Add(Normalize(pd.rimTalkPersona));
                }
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
