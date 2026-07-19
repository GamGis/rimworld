using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 바닐라 아이템 보관소를 상속하되, 랜덤 보상 대신 '해진 인형' 1개만 놓는다.
    /// 퀘스트 설명은 내용물을 나열하지 않고 분위기 텍스트만 쓰므로(아래 QuestScriptDef),
    /// base가 만든 랜덤 내용물 설명 규칙은 참조되지 않는다.
    /// </summary>
    public class SitePartWorker_WornDollStash : SitePartWorker_ItemStash
    {
        public override void Notify_GeneratedByQuestGen(SitePart part, Slate slate,
            List<Rule> outExtraDescriptionRules, Dictionary<string, string> outExtraDescriptionConstants)
        {
            base.Notify_GeneratedByQuestGen(part, slate, outExtraDescriptionRules, outExtraDescriptionConstants);

            ThingDef dollDef = DefDatabase<ThingDef>.GetNamedSilentFail("WB_FnR_WornDoll");
            if (dollDef == null) return;

            // base가 채운 랜덤 보상을 비우고, 해진 인형 하나만 남긴다.
            if (part.things != null)
                part.things.ClearAndDestroyContents();
            else
                part.things = new ThingOwner<Thing>(part);

            Thing doll = ThingMaker.MakeThing(dollDef);
            doll.stackCount = 1;
            part.things.TryAdd(doll, false);
        }
    }
}
