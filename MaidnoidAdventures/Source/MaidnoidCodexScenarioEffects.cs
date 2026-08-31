using System;
using System.Collections.Generic;
using Verse;

namespace MaidnoidAdventures
{
    // 도감에는 MA 시나리오가 실제로 적용하는 효과만 적는다.
    // 원작 기체 설명이나 단순 해금 가치는 ThingDef 설명과 생산 상태가 맡는다.
    internal static class MaidnoidCodexScenarioEffects
    {
        private static readonly Dictionary<string, string> ScenarioEffectKeys =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Mech_Tiki", "MaidnoidAdventures_Codex_ScenarioEffect_Tiki" },
                { "Mech_Nilokesis", "MaidnoidAdventures_Codex_ScenarioEffect_Nilokesis" }
            };

        private static readonly Dictionary<string, string> CorpsEffectKeys =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Mech_Sortie", "MaidnoidAdventures_Codex_ScenarioEffect_Sortie" },
                { "Mech_SortieBuster", "MaidnoidAdventures_Codex_ScenarioEffect_Sortie" },
                { "Mech_Steelvivian", "MaidnoidAdventures_Codex_ScenarioEffect_Vivian" },
                { "Mech_VivianX", "MaidnoidAdventures_Codex_ScenarioEffect_Vivian" },
                { "Mech_Azurtrail", "MaidnoidAdventures_Codex_ScenarioEffect_Azur" },
                { "Mech_DARaven", "MaidnoidAdventures_Codex_ScenarioEffect_Azur" },
                { "Mech_Marina", "MaidnoidAdventures_Codex_ScenarioEffect_Storm" },
                { "Mech_MarinaX", "MaidnoidAdventures_Codex_ScenarioEffect_Storm" },
                { "Mech_Phantomsail", "MaidnoidAdventures_Codex_ScenarioEffect_Storm" },
                { "Mech_PhantomX", "MaidnoidAdventures_Codex_ScenarioEffect_Storm" }
            };

        internal static string For(MaidnoidCodexEntry entry)
        {
            if (entry == null
                || MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                return null;
            }

            if (ScenarioEffectKeys.TryGetValue(entry.DefName, out string key))
            {
                return "MaidnoidAdventures_Codex_ScenarioEffect"
                    .Translate(key.Translate()).ToString();
            }

            return CorpsEffectKeys.TryGetValue(entry.DefName, out key)
                ? "MaidnoidAdventures_Codex_ScenarioEffect"
                    .Translate(key.Translate()).ToString()
                : null;
        }
    }
}
