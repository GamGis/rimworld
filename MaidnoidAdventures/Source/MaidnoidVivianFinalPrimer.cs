using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using VEF.Storyteller;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal static class MaidnoidVivianFinalPrimerUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_VivianFinalPrimer";
        public const string ArchiveDefName =
            "MaidnoidAdventures_ST01CommandArchive";

        private static ThingDef archiveDef;

        public static ThingDef ArchiveDef =>
            archiveDef ??=
                DefDatabase<ThingDef>.GetNamedSilentFail(ArchiveDefName);

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted)
                || progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted))
            {
                return false;
            }

            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }

        public static Quest FindActiveQuest()
        {
            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (questDef == null || quests == null)
            {
                return null;
            }

            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest?.root == questDef
                    && quest.State == QuestState.Ongoing)
                {
                    return quest;
                }
            }

            return null;
        }

        public static bool ArchiveIsHeldByPlayer()
        {
            ThingDef def = ArchiveDef;
            if (def == null)
            {
                return false;
            }

            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (map?.IsPlayerHome == true
                    && map.listerThings.ThingsOfDef(def).Count > 0)
                {
                    return true;
                }
            }

            foreach (Pawn pawn in PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction)
            {
                if (pawn?.carryTracker?.CarriedThing?.def == def)
                {
                    return true;
                }

                ThingOwner<Thing> inventory = pawn?.inventory?.innerContainer;
                if (inventory == null)
                {
                    continue;
                }

                for (int index = 0; index < inventory.Count; index++)
                {
                    if (inventory[index]?.def == def)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public sealed class SitePartWorker_MaidnoidST01Archive
        : SitePartWorker_ItemStash
    {
        public override void Notify_GeneratedByQuestGen(
            SitePart part,
            Slate slate,
            List<Rule> outExtraDescriptionRules,
            Dictionary<string, string> outExtraDescriptionConstants)
        {
            ThingDef archiveDef =
                MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            if (archiveDef == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] ST-01 command archive Def "
                    + "was not found while generating the final primer site.");
                return;
            }

            outExtraDescriptionRules.AddRange(
                GrammarUtility.RulesForDef("", part.def));
            outExtraDescriptionConstants.Add("sitePart", part.def.defName);

            Thing archive = ThingMaker.MakeThing(archiveDef);
            var contents = new List<Thing> { archive };
            part.things = new ThingOwner<Thing>(part, false);
            part.things.TryAdd(archive);

            slate.Set("generatedItemStashThings", contents);
            outExtraDescriptionRules.Add(
                new Rule_String(
                    "itemStashContents",
                    GenLabel.ThingsLabel(contents)));
            outExtraDescriptionRules.Add(
                new Rule_String(
                    "itemStashContentsValue",
                    GenThing.GetMarketValue(contents).ToStringMoney()));
        }
    }

    public sealed class QuestPart_MaidnoidVivianFinalPrimer
        : QuestPartActivable
    {
        private bool completed;

        public override string DescriptionPart =>
            completed
                ? "MaidnoidAdventures_FinalPrimer_Complete".Translate()
                : "MaidnoidAdventures_FinalPrimer_Progress".Translate();

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (completed
                || Find.TickManager.TicksGame % 60 != quest.id % 60
                || !MaidnoidVivianFinalPrimerUtility.ArchiveIsHeldByPlayer())
            {
                return;
            }

            CompleteRecovery();
        }

        public void CompleteRecovery()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            Complete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidVivianFinalPrimer : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianFieldAnalysisCompleted)
                && !progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted)
                && MaidnoidVivianFinalPrimerUtility.ArchiveDef != null
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidVivianFinalPrimer
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public static class MaidnoidVivianFinalPrimerDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "0장 마지막: 지휘 기록 회수 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled = MaidnoidVivianFinalPrimerUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_FinalPrimer_DebugIssued".Translate()
                    : "MaidnoidAdventures_FinalPrimer_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }

        [DebugAction(
            "Maidnoid Adventures",
            "0장 마지막: 지휘 기록 회수 즉시 완료",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteQuest()
        {
            Quest quest = MaidnoidVivianFinalPrimerUtility.FindActiveQuest();
            if (quest != null)
            {
                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int index = 0; index < parts.Count; index++)
                {
                    if (parts[index]
                        is QuestPart_MaidnoidVivianFinalPrimer part)
                    {
                        part.CompleteRecovery();
                        Messages.Message(
                            "MaidnoidAdventures_FinalPrimer_DebugCompleted"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                        return;
                    }
                }
            }

            Messages.Message(
                "MaidnoidAdventures_FinalPrimer_DebugNoQuest".Translate(),
                MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
