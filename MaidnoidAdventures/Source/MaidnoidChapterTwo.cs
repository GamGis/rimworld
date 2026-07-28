using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.Grammar;

namespace MaidnoidAdventures
{
    internal enum MaidnoidChapterTwoStage
    {
        RaidPending,
        RaidActive,
        AwaitingAzurContact,
        Completed
    }

    internal static class MaidnoidChapterTwoUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_ChapterTwo_FrontlineUnity";

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.SortieFrontReportReady)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted))
            {
                return false;
            }

            QuestScriptDef questDef =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(
                    QuestDefName);
            GameComponent_QuestChains chains =
                Current.Game?.GetComponent<GameComponent_QuestChains>();
            return questDef != null
                && chains != null
                && chains.TryScheduleQuest(questDef);
        }
    }

    public sealed class QuestPart_MaidnoidChapterTwo
        : QuestPartActivable
    {
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const string ShurikeKindDefName = "Mech_Shurike";
        private const string HoneywingKindDefName = "Mech_Honeywing";
        private const int BriefingToRaidDelayTicks = 120000;
        private const int RaidRetryTicks = 2500;

        private MaidnoidChapterTwoStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private bool briefingSent;
        private bool contactWindowQueued;

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidChapterTwoStage.RaidActive:
                        return "MaidnoidAdventures_ChapterTwo_RaidActive"
                            .Translate();
                    case MaidnoidChapterTwoStage.AwaitingAzurContact:
                        return "MaidnoidAdventures_ChapterTwo_ContactPending"
                            .Translate();
                    case MaidnoidChapterTwoStage.Completed:
                        return "MaidnoidAdventures_ChapterTwo_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_ChapterTwo_RaidPending"
                            .Translate();
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            MaintainThreatReservation();
            switch (stage)
            {
                case MaidnoidChapterTwoStage.RaidPending:
                    PrepareAndStartRaid();
                    break;
                case MaidnoidChapterTwoStage.RaidActive:
                    if (WaveDefeated())
                    {
                        trackedRaiders.Clear();
                        MaidnoidCampaignThreatUtility.Release(
                            targetMap,
                            quest.id);
                        stage =
                            MaidnoidChapterTwoStage.AwaitingAzurContact;
                        QueueAzurContact();
                    }
                    break;
                case MaidnoidChapterTwoStage.AwaitingAzurContact:
                    QueueAzurContact();
                    break;
            }
        }

        private void PrepareAndStartRaid()
        {
            int now = Find.TickManager.TicksGame;
            if (targetMap == null || !targetMap.IsPlayerHome)
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(
                    targetMap,
                    quest.id);
            }

            if (!briefingSent)
            {
                briefingSent = true;
                nextActionTick = now + BriefingToRaidDelayTicks;
                if (targetMap != null)
                {
                    Find.LetterStack?.ReceiveLetter(
                        "MaidnoidAdventures_ChapterTwo_BriefingLabel"
                            .Translate(),
                        "MaidnoidAdventures_ChapterTwo_BriefingText"
                            .Translate(),
                        LetterDefOf.ThreatSmall,
                        new TargetInfo(targetMap.Center, targetMap));
                }
            }

            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            TryStartAirRaid(now);
        }

        private void TryStartAirRaid(int now)
        {
            if (targetMap == null
                || !MaidnoidCampaignThreatUtility.CanLaunch(
                    targetMap,
                    quest.id))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    ShenlongFactionDefName);
            PawnKindDef shurike =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    ShurikeKindDefName);
            PawnKindDef honeywing =
                DefDatabase<PawnKindDef>.GetNamedSilentFail(
                    HoneywingKindDefName);
            if (targetMap == null
                || faction == null
                || shurike == null
                || honeywing == null)
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            var roster = new List<PawnKindDef>
            {
                shurike,
                shurike,
                shurike,
                honeywing,
                honeywing,
                honeywing
            };
            if (!MaidnoidFixedRaidUtility.TrySpawnEdgeAssault(
                targetMap,
                faction,
                roster,
                "MaidnoidAdventures_ChapterTwo_RaidLabel".Translate(),
                "MaidnoidAdventures_ChapterTwo_RaidText"
                    .Translate(faction.Name),
                out List<Pawn> spawnedPawns))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            trackedRaiders = spawnedPawns;
            stage = MaidnoidChapterTwoStage.RaidActive;
            nextActionTick = -1;
        }

        private bool WaveDefeated()
        {
            if (trackedRaiders == null || trackedRaiders.Count == 0)
            {
                return true;
            }

            for (int index = trackedRaiders.Count - 1; index >= 0; index--)
            {
                Pawn pawn = trackedRaiders[index];
                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || !pawn.Spawned
                    || pawn.Map != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        private void QueueAzurContact()
        {
            if (contactWindowQueued)
            {
                return;
            }

            contactWindowQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (stage
                    != MaidnoidChapterTwoStage.AwaitingAzurContact)
                {
                    contactWindowQueued = false;
                    return;
                }

                Find.WindowStack.Add(
                    new Dialog_MaidnoidAzurFirstContact(
                        AcceptAzurContact));
            });
        }

        private void AcceptAzurContact(int response)
        {
            if (stage != MaidnoidChapterTwoStage.AwaitingAzurContact)
            {
                return;
            }

            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.AzurContactUnlocked);
            stage = MaidnoidChapterTwoStage.Completed;
            contactWindowQueued = false;
            Complete();
        }

        private void MaintainThreatReservation()
        {
            if ((stage == MaidnoidChapterTwoStage.RaidPending
                 || stage == MaidnoidChapterTwoStage.RaidActive)
                && targetMap != null)
            {
                MaidnoidCampaignThreatUtility.Reserve(
                    targetMap,
                    quest.id);
            }
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidChapterTwoStage.RaidPending);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_Values.Look(ref briefingSent, "briefingSent", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
                contactWindowQueued = false;
            }
        }
    }

    public sealed class QuestNode_MaidnoidChapterTwo : QuestNode
    {
        public SlateRef<string> outSignalComplete;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieFrontReportReady)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidChapterTwo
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

    internal sealed class Dialog_MaidnoidAzurFirstContact
        : Dialog_MaidnoidChoiceDialogue
    {
        public Dialog_MaidnoidAzurFirstContact(Action<int> onAccepted)
            : base(
                "chapter2.azur.first_contact",
                "Mech_Azurtrail",
                "MaidnoidAdventures_ChapterTwo_ContactTitle"
                    .Translate(),
                "MaidnoidAdventures_ChapterTwo_ContactIntro"
                    .Translate(),
                "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south",
                BuildChoices(),
                onAccepted,
                "MaidnoidAdventures_ChapterTwo_ContactContinue"
                    .Translate())
        {
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices()
        {
            var tones = new[]
            {
                MaidnoidDialogueTone.Direct,
                MaidnoidDialogueTone.Warm,
                MaidnoidDialogueTone.Playful
            };
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < tones.Length; index++)
            {
                choices.Add(
                    new MaidnoidDialogueChoice(
                        ("MaidnoidAdventures_ChapterTwo_ContactChoice"
                            + (index + 1)).Translate(),
                        ("MaidnoidAdventures_ChapterTwo_ContactReply"
                            + (index + 1)).Translate(),
                        tones[index]));
            }

            return choices;
        }
    }

    public static class MaidnoidChapterTwoDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "1장 9편: 전선 단결 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled = MaidnoidChapterTwoUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_ChapterTwo_DebugIssued"
                        .Translate()
                    : "MaidnoidAdventures_ChapterTwo_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
