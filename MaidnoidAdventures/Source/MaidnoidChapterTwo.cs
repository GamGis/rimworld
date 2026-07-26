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
                    MaidnoidMilestone.SortieFieldDeploymentCompleted)
                || progress.HasMilestone(
                    MaidnoidMilestone.AzurCorpsUnlocked))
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
        private const string AirWingGroupDefName =
            "MaidnoidAdventures_AirInterception";
        private const int BriefingToRaidDelayTicks = 1200;
        private const int RaidRetryTicks = 2500;

        public float raidPointsFactor = 1f;
        public float raidMinPoints = 450f;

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

            switch (stage)
            {
                case MaidnoidChapterTwoStage.RaidPending:
                    PrepareAndStartRaid();
                    break;
                case MaidnoidChapterTwoStage.RaidActive:
                    if (WaveDefeated())
                    {
                        trackedRaiders.Clear();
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
            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(
                    ShenlongFactionDefName);
            PawnGroupKindDef groupKind =
                DefDatabase<PawnGroupKindDef>.GetNamedSilentFail(
                    AirWingGroupDefName);
            if (targetMap == null || faction == null || groupKind == null)
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            var existingPawnIds = new HashSet<int>();
            IReadOnlyList<Pawn> before =
                targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < before.Count; index++)
            {
                existingPawnIds.Add(before[index].thingIDNumber);
            }

            IncidentParms parms =
                StorytellerUtility.DefaultParmsNow(
                    IncidentCategoryDefOf.ThreatBig,
                    targetMap);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.pawnGroupKind = groupKind;
            parms.points = Mathf.Max(
                raidMinPoints,
                parms.points * raidPointsFactor);
            parms.customLetterLabel =
                "MaidnoidAdventures_ChapterTwo_RaidLabel".Translate();
            parms.customLetterText =
                "MaidnoidAdventures_ChapterTwo_RaidText"
                    .Translate(faction.Name);

            if (!RimWorld.IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            trackedRaiders.Clear();
            IReadOnlyList<Pawn> after =
                targetMap.mapPawns.AllPawnsSpawned;
            for (int index = 0; index < after.Count; index++)
            {
                Pawn pawn = after[index];
                if (pawn?.Faction == faction
                    && !existingPawnIds.Contains(pawn.thingIDNumber))
                {
                    trackedRaiders.Add(pawn);
                }
            }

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

            if (targetMap == null || !targetMap.IsPlayerHome)
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (!AzurtrailArrivalAdapter.TryGrantScenarioAzur(targetMap))
            {
                contactWindowQueued = false;
                Messages.Message(
                    "MaidnoidAdventures_ChapterTwo_JoinRetry"
                        .Translate(),
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            stage = MaidnoidChapterTwoStage.Completed;
            contactWindowQueued = false;
            Complete();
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
            Scribe_Values.Look(
                ref raidPointsFactor,
                "raidPointsFactor",
                1f);
            Scribe_Values.Look(
                ref raidMinPoints,
                "raidMinPoints",
                450f);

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
        public float raidPointsFactor = 1f;
        public float raidMinPoints = 450f;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.SortieFieldDeploymentCompleted)
                && !progress.HasMilestone(
                    MaidnoidMilestone.AzurCorpsUnlocked)
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidChapterTwo
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                raidPointsFactor = raidPointsFactor,
                raidMinPoints = raidMinPoints
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    internal sealed class Dialog_MaidnoidAzurFirstContact : Window
    {
        private const float PortraitWidth = 230f;
        private readonly Action<int> onAccepted;
        private int selectedResponse = -1;
        private static Texture2D portrait;

        public override Vector2 InitialSize => new Vector2(820f, 620f);

        public Dialog_MaidnoidAzurFirstContact(Action<int> onAccepted)
        {
            this.onAccepted = onAccepted;
            forcePause = true;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;
            closeOnAccept = false;
            closeOnCancel = false;
            closeOnClickedOutside = false;
            doCloseX = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 34f),
                "MaidnoidAdventures_ChapterTwo_ContactTitle".Translate());

            Rect portraitRect = new Rect(
                inRect.x,
                inRect.y + 48f,
                PortraitWidth,
                inRect.height - 52f);
            Widgets.DrawMenuSection(portraitRect);
            Texture2D texture = portrait ??=
                ContentFinder<Texture2D>.Get(
                    "Things/Pawn/Mechanoid/Azurtrail/Azurtrail_south",
                    false);
            if (texture != null)
            {
                GUI.DrawTexture(
                    portraitRect.ContractedBy(18f),
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
            }

            Rect contentRect = new Rect(
                portraitRect.xMax + 18f,
                portraitRect.y,
                inRect.xMax - portraitRect.xMax - 18f,
                portraitRect.height);
            Widgets.DrawMenuSection(contentRect);
            Rect inner = contentRect.ContractedBy(18f);

            Text.Font = GameFont.Small;
            string body = selectedResponse < 0
                ? "MaidnoidAdventures_ChapterTwo_ContactIntro".Translate()
                : ("MaidnoidAdventures_ChapterTwo_ContactReply"
                    + (selectedResponse + 1)).Translate();
            float bodyHeight = Text.CalcHeight(body, inner.width);
            Widgets.Label(
                new Rect(inner.x, inner.y, inner.width, bodyHeight),
                body);

            if (selectedResponse < 0)
            {
                DrawResponseButtons(
                    new Rect(
                        inner.x,
                        Mathf.Max(
                            inner.y + bodyHeight + 20f,
                            inner.yMax - 174f),
                        inner.width,
                        154f));
                return;
            }

            Rect acceptRect = new Rect(
                inner.xMax - 210f,
                inner.yMax - 46f,
                210f,
                42f);
            if (Widgets.ButtonText(
                acceptRect,
                "MaidnoidAdventures_ChapterTwo_ContactContinue"
                    .Translate()))
            {
                int response = selectedResponse;
                Close(false);
                onAccepted?.Invoke(response);
            }
        }

        private void DrawResponseButtons(Rect rect)
        {
            const float height = 44f;
            for (int index = 0; index < 3; index++)
            {
                Rect buttonRect = new Rect(
                    rect.x,
                    rect.y + index * (height + 8f),
                    rect.width,
                    height);
                if (Widgets.ButtonText(
                    buttonRect,
                    ("MaidnoidAdventures_ChapterTwo_ContactChoice"
                        + (index + 1)).Translate()))
                {
                    selectedResponse = index;
                }
            }
        }
    }

    public static class MaidnoidChapterTwoDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "1장 4편: 전선 단결 임무 발행",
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
