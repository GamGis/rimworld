using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    internal static class MaidnoidEnemyXenotypeUtility
    {
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const string GuildmasterKindDefName =
            "MaidnoidAdventures_ShenlongGuildmaster";
        private const string PigskinXenotypeDefName = "Pigskin";

        public static void ReconcileShenlongGuildmaster()
        {
            FactionDef factionDef =
                DefDatabase<FactionDef>.GetNamedSilentFail(
                    ShenlongFactionDefName);
            Faction faction = factionDef == null
                ? null
                : Find.FactionManager?.FirstFactionOfDef(factionDef);
            Pawn leader = faction?.leader;
            XenotypeDef pigskin =
                DefDatabase<XenotypeDef>.GetNamedSilentFail(
                    PigskinXenotypeDefName);
            if (leader?.kindDef?.defName != GuildmasterKindDefName
                || leader.genes == null
                || pigskin == null
                || leader.genes.Xenotype == pigskin)
            {
                return;
            }

            // Temporary existing-save migration. Remove after the user's
            // current test save has loaded, converted, and been saved once.
            leader.genes.SetXenotype(pigskin);
            PortraitsCache.SetDirty(leader);
        }
    }
}
