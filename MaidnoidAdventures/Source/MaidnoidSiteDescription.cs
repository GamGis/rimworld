using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    public sealed class SitePartWorker_MaidnoidOutpost
        : SitePartWorker_Outpost
    {
        public override void Notify_GeneratedByQuestGen(
            SitePart part,
            Slate slate,
            List<Rule> outExtraDescriptionRules,
            Dictionary<string, string> outExtraDescriptionConstants)
        {
            base.Notify_GeneratedByQuestGen(
                part,
                slate,
                outExtraDescriptionRules,
                outExtraDescriptionConstants);

            // Util_GenerateSite keys its natural guarded-outpost sentence
            // from this constant, not from the worker's inheritance type.
            // Custom SitePartDef names otherwise fall through to "[label]...".
            outExtraDescriptionConstants["sitePart"] = "Outpost";
        }
    }
}
