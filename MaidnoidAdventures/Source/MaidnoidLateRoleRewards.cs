using System;
using System.Collections.Generic;
using Verse;

namespace MaidnoidAdventures
{
    // 후반 해금의 투자 가치를 도감에 설명하는 단일 표.
    // 원작 기체의 고유 역할과 MA가 실제로 여는 지원 회선만 기록한다.
    internal static class MaidnoidLateRoleRewards
    {
        private static readonly Dictionary<string, string> BenefitKeys =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Mech_Linlin", "MaidnoidAdventures_Codex_Benefit_Linlin" },
                { "Mech_Fulmina", "MaidnoidAdventures_Codex_Benefit_Fulmina" },
                { "Mech_Parvati", "MaidnoidAdventures_Codex_Benefit_Parvati" },
                { "Mech_TriSera", "MaidnoidAdventures_Codex_Benefit_TriSera" },
                { "Mech_Aurora", "MaidnoidAdventures_Codex_Benefit_Aurora" },
                { "Mech_Magellan", "MaidnoidAdventures_Codex_Benefit_Magellan" },
                { "Mech_Sortie", "MaidnoidAdventures_Codex_Benefit_Sortie" },
                { "Mech_SortieBuster", "MaidnoidAdventures_Codex_Benefit_Sortie" },
                { "Mech_Steelvivian", "MaidnoidAdventures_Codex_Benefit_Vivian" },
                { "Mech_VivianX", "MaidnoidAdventures_Codex_Benefit_Vivian" },
                { "Mech_Azurtrail", "MaidnoidAdventures_Codex_Benefit_Azur" },
                { "Mech_DARaven", "MaidnoidAdventures_Codex_Benefit_Azur" },
                { "Mech_Marina", "MaidnoidAdventures_Codex_Benefit_Marina" },
                { "Mech_MarinaX", "MaidnoidAdventures_Codex_Benefit_Marina" },
                { "Mech_Phantomsail", "MaidnoidAdventures_Codex_Benefit_Marina" },
                { "Mech_PhantomX", "MaidnoidAdventures_Codex_Benefit_Marina" }
            };

        internal static string For(MaidnoidCodexEntry entry)
        {
            return entry != null
                && BenefitKeys.TryGetValue(entry.DefName, out string key)
                ? "MaidnoidAdventures_Codex_UnlockBenefit"
                    .Translate(key.Translate()).ToString()
                : null;
        }
    }
}
