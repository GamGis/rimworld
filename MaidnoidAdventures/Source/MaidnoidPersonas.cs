using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// RimTalk 페르소나 연동 (MechLovers의 RimTalkBridge 패턴 이식).
    /// RimTalk이 없으면 조용히 비활성화되는 소프트 연동이며,
    /// 비어 있거나 RimTalk 기본값이거나 우리가 쓴 텍스트만 교체해
    /// 사용자가 직접 수정한 페르소나는 보존한다.
    /// </summary>
    public static class MaidnoidRimTalkBridge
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

        private static void Init()
        {
            if (_init)
            {
                return;
            }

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
                _personalityDataPersonaProp = personalityDataType.GetProperty(
                    "Persona", BindingFlags.Public | BindingFlags.Instance);
            }

            _defaultMech = ResolveDefaultMechPersona();
        }

        private static string ResolveDefaultMechPersona()
        {
            try
            {
                if (_personaMechGetter != null && _personalityDataPersonaProp != null)
                {
                    object defaultMechData = _personaMechGetter.Invoke(null, null);
                    string persona = _personalityDataPersonaProp.GetValue(defaultMechData) as string;
                    if (!string.IsNullOrEmpty(persona))
                    {
                        return persona;
                    }
                }
            }
            catch { }

            try
            {
                string translated = "RimTalk.Persona.Mech".Translate();
                if (!string.IsNullOrEmpty(translated))
                {
                    return translated;
                }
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

        private static string Normalize(string text)
        {
            if (text == null)
            {
                return null;
            }

            return string.Join(
                " ",
                text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        private static bool LooksLikeRimTalkDefaultMech(string cur)
        {
            string normalizedCur = Normalize(cur);
            if (string.IsNullOrEmpty(normalizedCur))
            {
                return true;
            }

            string normalizedDefault = Normalize(_defaultMech);
            if (!string.IsNullOrEmpty(normalizedDefault) && normalizedCur == normalizedDefault)
            {
                return true;
            }

            if (normalizedCur.Contains("로봇") && normalizedCur.Contains("차갑")
                && normalizedCur.Contains("논리") && normalizedCur.Contains("데이터"))
            {
                return true;
            }

            if (normalizedCur.IndexOf("robot", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("logical", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("data", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private static string GetCurrentPersona(Pawn mech)
        {
            try
            {
                if (_getPersonality != null)
                {
                    string cur = _getPersonality.Invoke(null, new object[] { mech }) as string;
                    if (cur != null)
                    {
                        return cur;
                    }
                }
            }
            catch { }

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
            try
            {
                if (_setPersonality != null)
                {
                    _setPersonality.Invoke(null, new object[] { mech, ourText });
                    string after = GetCurrentPersona(mech);
                    if (Normalize(after) == Normalize(ourText))
                    {
                        return true;
                    }
                }
            }
            catch { }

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
            if (mech == null || string.IsNullOrEmpty(ourText) || !Active)
            {
                return;
            }

            string cur = GetCurrentPersona(mech);
            string nCur = Normalize(cur);
            string nOur = Normalize(ourText);
            if (nCur == nOur)
            {
                return;
            }

            bool safe = string.IsNullOrEmpty(nCur)
                || LooksLikeRimTalkDefaultMech(cur)
                || MaidnoidPersonaUtility.IsReplaceablePersonaText(nCur);
            if (!safe)
            {
                return;
            }

            SetPersona(mech, ourText);
        }
    }

    /// <summary>메이드노이드 캐릭터별 RimTalk 페르소나 정의와 부여.</summary>
    public static class MaidnoidPersonaUtility
    {
        // race defName -> Keyed 번역 키. SortieBuster는 Sortie의 페르소나를 공유한다.
        private static readonly Dictionary<string, string> PersonaKeys = new Dictionary<string, string>
        {
            { "Mech_Marina", "MaidnoidAdventures_Persona_Marina" },
            { "Mech_Phantomsail", "MaidnoidAdventures_Persona_Phantomsail" },
            { "Mech_Steelvivian", "MaidnoidAdventures_Persona_Vivian" },
            { "Mech_Sortie", "MaidnoidAdventures_Persona_Sortie" },
            { "Mech_SortieBuster", "MaidnoidAdventures_Persona_Sortie" },
            { "Mech_Azurtrail", "MaidnoidAdventures_Persona_Azurtrail" },
        };

        private static HashSet<string> ourTexts;

        public static IReadOnlyDictionary<string, string> Keys => PersonaKeys;

        public static string PersonaTextFor(Pawn pawn)
        {
            string defName = pawn?.def?.defName;
            if (defName == null || !PersonaKeys.TryGetValue(defName, out string key))
            {
                return null;
            }

            return key.Translate();
        }

        // 이 캐릭터들의 페르소나는 MA가 우선한다: 우리 텍스트뿐 아니라
        // MechLovers 성격 시스템(PersonalityDef.rimTalkPersona)이 써 둔 텍스트도
        // 교체 가능으로 취급한다. 사용자가 직접 쓴 커스텀 텍스트는 계속 보존된다.
        public static bool IsReplaceablePersonaText(string normalizedText)
        {
            if (ourTexts == null)
            {
                ourTexts = new HashSet<string>();
                foreach (string key in PersonaKeys.Values)
                {
                    AddNormalized(key.Translate());
                }

                CollectMechLoversPersonaTexts();
            }

            return ourTexts.Contains(normalizedText);
        }

        private static void AddNormalized(string text)
        {
            if (text.NullOrEmpty())
            {
                return;
            }

            ourTexts.Add(string.Join(
                " ",
                text.Split(
                    new[] { ' ', '\t', '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries)).Trim());
        }

        private static void CollectMechLoversPersonaTexts()
        {
            try
            {
                Type personalityDefType = HarmonyLib.AccessTools.TypeByName("MechLovers.PersonalityDef");
                if (personalityDefType == null)
                {
                    return;
                }

                System.Reflection.FieldInfo personaField =
                    HarmonyLib.AccessTools.Field(personalityDefType, "rimTalkPersona");
                if (personaField == null)
                {
                    return;
                }

                foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(personalityDefType))
                {
                    AddNormalized(personaField.GetValue(def) as string);
                }
            }
            catch { }
        }

        public static void TryApplyTo(Pawn pawn)
        {
            if (pawn == null || pawn.Faction != Faction.OfPlayer)
            {
                return;
            }

            string text = PersonaTextFor(pawn);
            if (!text.NullOrEmpty())
            {
                MaidnoidRimTalkBridge.TryApply(pawn, text);
            }
        }
    }

    [StaticConstructorOnStartup]
    public static class MaidnoidPersonaInjector
    {
        static MaidnoidPersonaInjector()
        {
            foreach (string defName in MaidnoidPersonaUtility.Keys.Keys)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def?.race == null || !def.race.IsMechanoid)
                {
                    continue;
                }

                if (def.comps == null)
                {
                    def.comps = new List<CompProperties>();
                }

                bool exists = false;
                for (int i = 0; i < def.comps.Count; i++)
                {
                    if (def.comps[i] is CompProperties_MaidnoidPersona)
                    {
                        exists = true;
                        break;
                    }
                }

                if (!exists)
                {
                    def.comps.Add(new CompProperties_MaidnoidPersona());
                }
            }
        }
    }

    public class CompProperties_MaidnoidPersona : CompProperties
    {
        public CompProperties_MaidnoidPersona()
        {
            compClass = typeof(Comp_MaidnoidPersona);
        }
    }

    public class Comp_MaidnoidPersona : ThingComp
    {
        private const int RetryIntervalTicks = 2500;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MaidnoidPersonaUtility.TryApplyTo(parent as Pawn);
        }

        // 영입/세력 변경이 스폰 이후에 일어나는 경우를 대비한 저비용 재시도.
        // 이미 적용된 뒤에는 TryApply가 초반에 빠져나간다.
        public override void CompTickRare()
        {
            base.CompTickRare();
            Pawn pawn = parent as Pawn;
            if (pawn != null && pawn.IsHashIntervalTick(RetryIntervalTicks))
            {
                MaidnoidPersonaUtility.TryApplyTo(pawn);
            }
        }
    }
}
