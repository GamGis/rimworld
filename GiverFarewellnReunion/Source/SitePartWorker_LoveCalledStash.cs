using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 바닐라 아이템 보관소를 상속하되, 랜덤 보상 대신 '사랑이라 부르던 것' 1개만 놓는다.
    /// 위협(ItemStashQuestThreat)이 함께 붙는 위험한 유적용.
    /// </summary>
    public class SitePartWorker_LoveCalledStash : SitePartWorker_ItemStash
    {
        public override void Notify_GeneratedByQuestGen(SitePart part, Slate slate,
            List<Rule> outExtraDescriptionRules, Dictionary<string, string> outExtraDescriptionConstants)
        {
            base.Notify_GeneratedByQuestGen(part, slate, outExtraDescriptionRules, outExtraDescriptionConstants);

            ThingDef loveDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_LoveCalled");
            if (loveDef == null) return;

            if (part.things != null)
                part.things.ClearAndDestroyContents();
            else
                part.things = new ThingOwner<Thing>(part);

            Thing love = ThingMaker.MakeThing(loveDef);
            love.stackCount = 1;
            part.things.TryAdd(love, false);
        }
    }
}
