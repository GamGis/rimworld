using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using VEF.Storyteller;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    internal enum MaidnoidChapterOneStage
    {
        AwaitingArchive,
        AwaitingContact,
        FirstRaidPending,
        FirstRaidActive,
        SecondRaidPending,
        SecondRaidActive,
        Completed
    }

    internal static class MaidnoidChapterOneUtility
    {
        public const string QuestDefName =
            "MaidnoidAdventures_ChapterOne_SortieLion";
        public const string PresentArchiveJobDefName =
            "MaidnoidAdventures_PresentST01Archive";

        private static JobDef presentArchiveJobDef;

        public static JobDef PresentArchiveJobDef =>
            presentArchiveJobDef ??=
                DefDatabase<JobDef>.GetNamedSilentFail(
                    PresentArchiveJobDefName);

        public static Quest FindActiveQuest()
        {
            QuestScriptDef def =
                DefDatabase<QuestScriptDef>.GetNamedSilentFail(QuestDefName);
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (def == null || quests == null)
            {
                return null;
            }

            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest?.root == def && quest.State == QuestState.Ongoing)
                {
                    return quest;
                }
            }

            return null;
        }

        public static QuestPart_MaidnoidChapterOne FindActivePart()
        {
            Quest quest = FindActiveQuest();
            if (quest == null)
            {
                return null;
            }

            IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index] is QuestPart_MaidnoidChapterOne part)
                {
                    return part;
                }
            }

            return null;
        }

        public static bool TrySchedule()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true
                || !progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted)
                || progress.HasMilestone(
                    MaidnoidMilestone.SortieCorpsUnlocked))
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

        public static bool IsVivianEndpoint(Thing endpoint)
        {
            Pawn vivian = endpoint as Pawn;
            return vivian?.Faction == Faction.OfPlayer
                && VivianResearchUtility.IsSupportedVivian(vivian)
                && vivian.Spawned
                && !vivian.Dead
                && !vivian.Downed;
        }

        public static bool IsUsableEndpoint(Thing endpoint)
        {
            return MaidnoidDossierTrialUtility.IsPoweredComms(endpoint)
                || IsVivianEndpoint(endpoint);
        }

        public static Thing FindReachableArchive(Pawn worker)
        {
            ThingDef def = MaidnoidVivianFinalPrimerUtility.ArchiveDef;
            Map map = worker?.Map;
            if (def == null || map == null)
            {
                return null;
            }

            List<Thing> archives = map.listerThings.ThingsOfDef(def);
            Thing best = null;
            float bestDistance = float.MaxValue;
            for (int index = 0; index < archives.Count; index++)
            {
                Thing archive = archives[index];
                if (archive == null
                    || archive.Destroyed
                    || archive.IsForbidden(worker)
                    || !worker.CanReserveAndReach(
                        archive,
                        PathEndMode.ClosestTouch,
                        Danger.Deadly))
                {
                    continue;
                }

                float distance = worker.Position.DistanceToSquared(
                    archive.Position);
                if (distance < bestDistance)
                {
                    best = archive;
                    bestDistance = distance;
                }
            }

            return best;
        }

        public static FloatMenuOption CreatePresentOption(
            Pawn worker,
            Thing endpoint,
            string label)
        {
            if (endpoint?.def?.defName == "CommsConsole"
                && !MaidnoidDossierTrialUtility.IsPoweredComms(endpoint))
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_ChapterOne_NoPower".Translate()
                        + ")",
                    null);
            }

            Thing archive = FindReachableArchive(worker);
            if (archive == null)
            {
                return new FloatMenuOption(
                    label
                        + " ("
                        + "MaidnoidAdventures_ChapterOne_NoArchive"
                            .Translate()
                        + ")",
                    null);
            }

            if (!worker.CanReserveAndReach(
                    endpoint,
                    PathEndMode.Touch,
                    Danger.Deadly))
            {
                return new FloatMenuOption(
                    label + " (" + "CannotReach".Translate() + ")",
                    null);
            }

            return new FloatMenuOption(
                label,
                delegate
                {
                    QuestPart_MaidnoidChapterOne part = FindActivePart();
                    JobDef jobDef = PresentArchiveJobDef;
                    if (part?.CanAcceptArchive != true
                        || jobDef == null
                        || !IsUsableEndpoint(endpoint))
                    {
                        return;
                    }

                    Job job = JobMaker.MakeJob(
                        jobDef,
                        archive,
                        endpoint);
                    job.count = 1;
                    worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                },
                MenuOptionPriority.High,
                null,
                endpoint);
        }

        public static Faction FindLivingFaction(string defName)
        {
            FactionDef def =
                DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            Faction faction =
                def == null ? null : Find.FactionManager?.FirstFactionOfDef(def);
            return faction != null && !faction.defeated ? faction : null;
        }
    }

    public sealed class QuestPart_MaidnoidChapterOne
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const int ContactToRaidDelayTicks = 1200;
        private const int BetweenRaidsDelayTicks = 2500;
        private const int RaidRetryTicks = 2500;

        public float firstRaidPointsFactor = 0.75f;
        public float firstRaidMinPoints = 300f;
        public float secondRaidPointsFactor = 0.25f;
        public float secondRaidMinPoints = 150f;

        private MaidnoidChapterOneStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private List<Pawn> trackedRaiders = new List<Pawn>();
        private bool contactWindowQueued;
        private bool hostileIntroIntegrated;
        private int balanceRevision = 1;

        public bool CanAcceptArchive =>
            stage == MaidnoidChapterOneStage.AwaitingArchive;

        public override string DescriptionPart
        {
            get
            {
                switch (stage)
                {
                    case MaidnoidChapterOneStage.AwaitingContact:
                        return "MaidnoidAdventures_ChapterOne_ContactPending"
                            .Translate();
                    case MaidnoidChapterOneStage.FirstRaidPending:
                        return "MaidnoidAdventures_ChapterOne_FirstRaidPending"
                            .Translate();
                    case MaidnoidChapterOneStage.FirstRaidActive:
                        return "MaidnoidAdventures_ChapterOne_FirstRaidActive"
                            .Translate();
                    case MaidnoidChapterOneStage.SecondRaidPending:
                        return "MaidnoidAdventures_ChapterOne_SecondRaidPending"
                            .Translate();
                    case MaidnoidChapterOneStage.SecondRaidActive:
                        return "MaidnoidAdventures_ChapterOne_SecondRaidActive"
                            .Translate();
                    case MaidnoidChapterOneStage.Completed:
                        return "MaidnoidAdventures_ChapterOne_Complete"
                            .Translate();
                    default:
                        return "MaidnoidAdventures_ChapterOne_AwaitingArchive"
                            .Translate();
                }
            }
        }

        public bool TryPresentArchive(Map map)
        {
            if (!CanAcceptArchive || map == null || !map.IsPlayerHome)
            {
                return false;
            }

            targetMap = map;
            stage = MaidnoidChapterOneStage.AwaitingContact;
            contactWindowQueued = false;
            return true;
        }

        public void AcceptSortieContact(int response)
        {
            if (stage != MaidnoidChapterOneStage.AwaitingContact)
            {
                return;
            }

            stage = MaidnoidChapterOneStage.FirstRaidPending;
            nextActionTick =
                (Find.TickManager?.TicksGame ?? 0)
                + ContactToRaidDelayTicks;
            contactWindowQueued = false;

            Messages.Message(
                "MaidnoidAdventures_ChapterOne_ContactAccepted"
                    .Translate(),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();

            if (Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            IntegrateHostileIntroduction();
            MaintainThreatReservation();

            switch (stage)
            {
                case MaidnoidChapterOneStage.AwaitingContact:
                    QueueContactWindow();
                    break;
                case MaidnoidChapterOneStage.FirstRaidPending:
                    TryStartRaid(
                        UnicaFactionDefName,
                        firstRaidPointsFactor,
                        firstRaidMinPoints,
                        true);
                    break;
                case MaidnoidChapterOneStage.FirstRaidActive:
                    if (WaveDefeated())
                    {
                        trackedRaiders.Clear();
                        MaidnoidCampaignThreatUtility.NotifyWaveEnded(
                            targetMap,
                            quest.id);
                        stage = MaidnoidChapterOneStage.SecondRaidPending;
                        nextActionTick =
                            Find.TickManager.TicksGame
                            + BetweenRaidsDelayTicks;
                        Find.LetterStack?.ReceiveLetter(
                            "MaidnoidAdventures_ChapterOne_SecondWarningLabel"
                                .Translate(),
                            "MaidnoidAdventures_ChapterOne_SecondWarningText"
                                .Translate(),
                            LetterDefOf.ThreatSmall,
                            new TargetInfo(
                                targetMap.Center,
                                targetMap));
                    }
                    break;
                case MaidnoidChapterOneStage.SecondRaidPending:
                    TryStartRaid(
                        ShenlongFactionDefName,
                        secondRaidPointsFactor,
                        secondRaidMinPoints,
                        false);
                    break;
                case MaidnoidChapterOneStage.SecondRaidActive:
                    if (WaveDefeated())
                    {
                        TryCompleteChapter();
                    }
                    break;
            }
        }

        private void IntegrateHostileIntroduction()
        {
            if (hostileIntroIntegrated)
            {
                return;
            }

            MaidnoidHostileIntroWorldComponent hostileIntro =
                Find.World?.GetComponent<MaidnoidHostileIntroWorldComponent>();
            if (hostileIntro == null)
            {
                return;
            }

            bool storyHasNotReachedRaid =
                stage <= MaidnoidChapterOneStage.FirstRaidPending;
            hostileIntro.NotifyScenarioChapterOneStarted(
                storyHasNotReachedRaid);
            hostileIntroIntegrated = true;
        }

        private void QueueContactWindow()
        {
            if (contactWindowQueued)
            {
                return;
            }

            contactWindowQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (stage != MaidnoidChapterOneStage.AwaitingContact)
                {
                    contactWindowQueued = false;
                    return;
                }

                Find.WindowStack.Add(
                    new Dialog_MaidnoidSortieFirstContact(
                        AcceptSortieContact));
            });
        }

        private void TryStartRaid(
            string factionDefName,
            float pointsFactor,
            float minimumPoints,
            bool firstWave)
        {
            int now = Find.TickManager.TicksGame;
            if (nextActionTick >= 0 && now < nextActionTick)
            {
                return;
            }

            if (targetMap == null || !targetMap.IsPlayerHome)
            {
                targetMap = Find.AnyPlayerHomeMap;
            }

            if (targetMap == null
                || !MaidnoidCampaignThreatUtility.CanLaunch(
                    targetMap,
                    quest.id))
            {
                nextActionTick = now + RaidRetryTicks;
                return;
            }

            Faction faction =
                MaidnoidChapterOneUtility.FindLivingFaction(factionDefName);
            if (targetMap == null || faction == null)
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
            parms.points = Mathf.Max(
                minimumPoints,
                parms.points * pointsFactor);
            parms.customLetterLabel = (
                firstWave
                    ? "MaidnoidAdventures_ChapterOne_FirstRaidLabel"
                    : "MaidnoidAdventures_ChapterOne_SecondRaidLabel")
                .Translate();
            parms.customLetterText = (
                firstWave
                    ? "MaidnoidAdventures_ChapterOne_FirstRaidText"
                    : "MaidnoidAdventures_ChapterOne_SecondRaidText")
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

            stage = firstWave
                ? MaidnoidChapterOneStage.FirstRaidActive
                : MaidnoidChapterOneStage.SecondRaidActive;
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

        private void TryCompleteChapter()
        {
            if (!SortieLionArrivalAdapter.TryGrantScenarioSortie(targetMap))
            {
                nextActionTick =
                    Find.TickManager.TicksGame + RaidRetryTicks;
                return;
            }

            trackedRaiders.Clear();
            stage = MaidnoidChapterOneStage.Completed;
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            Complete();
        }

        private void MaintainThreatReservation()
        {
            switch (stage)
            {
                case MaidnoidChapterOneStage.FirstRaidPending:
                case MaidnoidChapterOneStage.FirstRaidActive:
                case MaidnoidChapterOneStage.SecondRaidPending:
                case MaidnoidChapterOneStage.SecondRaidActive:
                    if (targetMap != null)
                    {
                        MaidnoidCampaignThreatUtility.Reserve(
                            targetMap,
                            quest.id);
                    }
                    break;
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
                MaidnoidChapterOneStage.AwaitingArchive);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            Scribe_Values.Look(
                ref firstRaidPointsFactor,
                "firstRaidPointsFactor",
                0.75f);
            Scribe_Values.Look(
                ref firstRaidMinPoints,
                "firstRaidMinPoints",
                300f);
            Scribe_Values.Look(
                ref secondRaidPointsFactor,
                "secondRaidPointsFactor",
                0.25f);
            Scribe_Values.Look(
                ref secondRaidMinPoints,
                "secondRaidMinPoints",
                150f);
            Scribe_Values.Look(
                ref hostileIntroIntegrated,
                "hostileIntroIntegrated",
                false);
            Scribe_Values.Look(
                ref balanceRevision,
                "balanceRevision",
                0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
                contactWindowQueued = false;
                if (balanceRevision < 1)
                {
                    if (stage
                        <= MaidnoidChapterOneStage.FirstRaidPending)
                    {
                        firstRaidPointsFactor = 0.75f;
                        firstRaidMinPoints = 300f;
                    }

                    if (stage
                        <= MaidnoidChapterOneStage.SecondRaidPending)
                    {
                        secondRaidPointsFactor = 0.25f;
                        secondRaidMinPoints = 150f;
                    }
                }

                balanceRevision = 1;
            }
        }
    }

    public sealed class QuestNode_MaidnoidChapterOne : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public float firstRaidPointsFactor = 0.75f;
        public float firstRaidMinPoints = 300f;
        public float secondRaidPointsFactor = 0.25f;
        public float secondRaidMinPoints = 150f;

        protected override bool TestRunInt(Slate slate)
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return progress?.IsScenario == true
                && progress.HasMilestone(
                    MaidnoidMilestone.VivianFinalPrimerCompleted)
                && !progress.HasMilestone(
                    MaidnoidMilestone.SortieCorpsUnlocked)
                && MaidnoidVivianFinalPrimerUtility.ArchiveDef != null
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = RimWorld.QuestGen.QuestGen.slate;
            var part = new QuestPart_MaidnoidChapterOne
            {
                inSignalEnable =
                    RimWorld.QuestGen.QuestGen.quest.InitiateSignal,
                firstRaidPointsFactor = firstRaidPointsFactor,
                firstRaidMinPoints = firstRaidMinPoints,
                secondRaidPointsFactor = secondRaidPointsFactor,
                secondRaidMinPoints = secondRaidMinPoints
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            RimWorld.QuestGen.QuestGen.quest.AddPart(part);
        }
    }

    public sealed class FloatMenuOptionProvider_PresentST01ArchiveAtComms
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Thing clickedThing,
            FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (MaidnoidChapterOneUtility.FindActivePart()
                    ?.CanAcceptArchive != true
                || clickedThing?.def?.defName != "CommsConsole"
                || clickedThing.Faction != Faction.OfPlayer
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            yield return MaidnoidChapterOneUtility.CreatePresentOption(
                worker,
                clickedThing,
                "MaidnoidAdventures_ChapterOne_TransmitArchive"
                    .Translate());
        }
    }

    public sealed class FloatMenuOptionProvider_PresentST01ArchiveToVivian
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (MaidnoidChapterOneUtility.FindActivePart()
                    ?.CanAcceptArchive != true
                || !MaidnoidChapterOneUtility.IsVivianEndpoint(clickedPawn)
                || worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid)
            {
                yield break;
            }

            yield return MaidnoidChapterOneUtility.CreatePresentOption(
                worker,
                clickedPawn,
                "MaidnoidAdventures_ChapterOne_PresentArchive"
                    .Translate(clickedPawn.LabelShort));
        }
    }

    public sealed class JobDriver_PresentST01Archive : JobDriver
    {
        private const int PresentTicks = 240;

        private Thing Archive => job.GetTarget(TargetIndex.A).Thing;
        private Thing Endpoint => job.GetTarget(TargetIndex.B).Thing;
        private Pawn VivianEndpoint => Endpoint as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                    Archive,
                    job,
                    1,
                    1,
                    null,
                    errorOnFailed)
                && pawn.Reserve(
                    Endpoint,
                    job,
                    1,
                    -1,
                    null,
                    errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(
                () => Archive == null
                    || Archive.Destroyed
                    || !MaidnoidChapterOneUtility.IsUsableEndpoint(Endpoint)
                    || MaidnoidChapterOneUtility.FindActivePart()
                        ?.CanAcceptArchive != true);

            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(
                TargetIndex.A,
                false,
                false,
                false);
            yield return Toils_Goto.GotoThing(
                TargetIndex.B,
                PathEndMode.Touch);

            if (VivianEndpoint != null)
            {
                yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                    pawn,
                    () => VivianEndpoint);
            }

            Toil present = Toils_General.Wait(
                PresentTicks,
                TargetIndex.B);
            present.WithProgressBarToilDelay(TargetIndex.B);
            present.handlingFacing = true;
            present.tickAction = delegate
            {
                if (Endpoint != null)
                {
                    pawn.rotationTracker.FaceTarget(Endpoint);
                    VivianEndpoint?.rotationTracker.FaceTarget(pawn);
                }
            };
            if (VivianEndpoint != null)
            {
                MaidnoidDeliveryUtility.AttachRelease(
                    present,
                    pawn,
                    () => VivianEndpoint);
            }
            yield return present;

            Toil finish = new Toil();
            finish.initAction = delegate
            {
                Thing carried = pawn.carryTracker?.CarriedThing;
                QuestPart_MaidnoidChapterOne part =
                    MaidnoidChapterOneUtility.FindActivePart();
                if (carried?.def
                        != MaidnoidVivianFinalPrimerUtility.ArchiveDef
                    || part?.TryPresentArchive(pawn.Map) != true)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                carried.Destroy(DestroyMode.Vanish);
                Messages.Message(
                    VivianEndpoint != null
                        ? "MaidnoidAdventures_ChapterOne_ArchivePresented"
                            .Translate(
                                pawn.LabelShort,
                                VivianEndpoint.LabelShort)
                        : "MaidnoidAdventures_ChapterOne_ArchiveTransmitted"
                            .Translate(pawn.LabelShort),
                    new LookTargets(pawn, Endpoint),
                    MessageTypeDefOf.PositiveEvent,
                    false);
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    internal sealed class Dialog_MaidnoidSortieFirstContact : Window
    {
        private const float PortraitWidth = 230f;
        private readonly Action<int> onAccepted;
        private int selectedResponse = -1;
        private static Texture2D portrait;

        public override Vector2 InitialSize => new Vector2(820f, 620f);

        public Dialog_MaidnoidSortieFirstContact(Action<int> onAccepted)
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
                "MaidnoidAdventures_ChapterOne_ContactTitle".Translate());

            Rect portraitRect = new Rect(
                inRect.x,
                inRect.y + 48f,
                PortraitWidth,
                inRect.height - 52f);
            Widgets.DrawMenuSection(portraitRect);
            Texture2D texture = portrait ??=
                ContentFinder<Texture2D>.Get(
                    "Things/Pawn/Mechanoid/Sortie/Sortie_south",
                    false);
            if (texture != null)
            {
                Rect imageRect = portraitRect.ContractedBy(18f);
                GUI.DrawTexture(
                    imageRect,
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
                ? "MaidnoidAdventures_ChapterOne_ContactIntro".Translate()
                : ("MaidnoidAdventures_ChapterOne_ContactReply"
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
                        Mathf.Max(inner.y + bodyHeight + 20f, inner.yMax - 174f),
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
                "MaidnoidAdventures_ChapterOne_ContactContinue"
                    .Translate()))
            {
                int response = selectedResponse;
                Close(false);
                onAccepted?.Invoke(response);
            }
        }

        private void DrawResponseButtons(Rect rect)
        {
            float height = 44f;
            for (int index = 0; index < 3; index++)
            {
                Rect buttonRect = new Rect(
                    rect.x,
                    rect.y + index * (height + 8f),
                    rect.width,
                    height);
                if (Widgets.ButtonText(
                    buttonRect,
                    ("MaidnoidAdventures_ChapterOne_ContactChoice"
                        + (index + 1)).Translate()))
                {
                    selectedResponse = index;
                }
            }
        }
    }

    public static class MaidnoidChapterOneDebugActions
    {
        [DebugAction(
            "Maidnoid Adventures",
            "1장 1편: 솔티라이언 임무 발행",
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void IssueQuest()
        {
            bool scheduled = MaidnoidChapterOneUtility.TrySchedule();
            Messages.Message(
                scheduled
                    ? "MaidnoidAdventures_ChapterOne_DebugIssued".Translate()
                    : "MaidnoidAdventures_ChapterOne_DebugIssueFailed"
                        .Translate(),
                scheduled
                    ? MessageTypeDefOf.PositiveEvent
                    : MessageTypeDefOf.RejectInput,
                false);
        }
    }
}
