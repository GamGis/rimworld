using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MaidnoidAdventures
{
    internal enum MaidnoidChapterPState
    {
        Dormant = 0,
        AwaitingNegotiation = 1,
        AwaitingInitialArrival = 2,
        AwaitingCertification = 3,
        AwaitingRecoveryContact = 4,
        RecoveryMissionIssued = 5,
        AwaitingRecoveredArrival = 6,
        Completed = 7
    }

    internal enum MaidnoidMarinaSelection
    {
        None = 0,
        Stormmarina = 1,
        Phantomsail = 2,
        Both = 3
    }

    public sealed class MaidnoidChapterPWorldComponent : WorldComponent
    {
        private const string StormDefName = "Mech_Marina";
        private const string PhantomDefName = "Mech_Phantomsail";
        private const string SeirenDefName = "Mech_Seiren";
        private const string GravEngineDefName = "GravEngine";
        private const string MinifiedGravEngineDefName =
            "MinifiedGravEngine";
        private const int DialogueIntervalTicks = 250;
        private const int NegotiationDelayTicks = 15000;
        private const int RecoveryContactDelayTicks = 120000;
        private const int ArrivalRetryDelayTicks = 2500;
        private const int RequiredSocialLevel = 12;

        private MaidnoidChapterPState state;
        private MaidnoidMarinaSelection selection;
        private int nextActionTick = -1;
        private bool dialogueQueued;
        private bool initialArrivalDialogueShown;
        private bool reunionDialogueShown;
        private bool seirenDialogueQueued;

        public MaidnoidChapterPWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref state,
                "maidnoidChapterPState",
                MaidnoidChapterPState.Dormant);
            Scribe_Values.Look(
                ref selection,
                "maidnoidChapterPSelection",
                MaidnoidMarinaSelection.None);
            Scribe_Values.Look(
                ref nextActionTick,
                "maidnoidChapterPNextActionTick",
                -1);
            Scribe_Values.Look(
                ref initialArrivalDialogueShown,
                "maidnoidChapterPInitialArrivalDialogueShown",
                false);
            Scribe_Values.Look(
                ref reunionDialogueShown,
                "maidnoidChapterPReunionDialogueShown",
                false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                dialogueQueued = false;
                seirenDialogueQueued = false;
            }
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            LongEventHandler.ExecuteWhenFinished(ReconcileOwnedMaidnoids);
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (Find.TickManager == null
                || Find.TickManager.TicksGame % DialogueIntervalTicks != 0
                || MaidnoidCampaignUtility.Progress?.IsScenario != true
                || !MarinaFleetProgressUtility.ModuleAvailable)
            {
                return;
            }

            ReconcileOwnedMaidnoids();
            TryAdvanceChapterP();
            TryUnlockSeiren();
        }

        private void TryAdvanceChapterP()
        {
            Map homeMap = Find.AnyPlayerHomeMap;
            if (homeMap == null
                || dialogueQueued
                || seirenDialogueQueued
                || MaidnoidDialogueWindowOpen())
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;

            // Chapter P is the two sisters together, however they arrived. A
            // colony on the gestation route (or one that gestated the missing
            // sister mid-route) completes it as soon as it owns both; the
            // recovered-arrival state keeps its own reunion scene below.
            if (state != MaidnoidChapterPState.Completed
                && state != MaidnoidChapterPState.AwaitingRecoveredArrival
                && campaign?.HasMilestone(
                    MaidnoidMilestone.MarinaGestationRouteOpened) == true
                && PlayerHas(StormDefName)
                && PlayerHas(PhantomDefName))
            {
                CompleteGestatedReunion();
                return;
            }

            switch (state)
            {
                case MaidnoidChapterPState.Dormant:
                    if (!MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint()
                        || campaign?.HasMilestone(
                            MaidnoidMilestone.VivianCorpsUnlocked) != true)
                    {
                        break;
                    }

                    if (!PlayerHasGravEngine())
                    {
                        // Steelvivian's offer needs a grav engine to catch the
                        // route. Without one, the colony gestates both sisters.
                        OpenGestationRoute(campaign);
                    }
                    else if (!PlayerHas(StormDefName)
                        && !PlayerHas(PhantomDefName))
                    {
                        QueueCoreContact();
                    }

                    break;

                case MaidnoidChapterPState.AwaitingNegotiation:
                    if (now >= nextActionTick)
                    {
                        QueueNegotiation(homeMap);
                    }

                    break;

                case MaidnoidChapterPState.AwaitingInitialArrival:
                    if (InitialSelectionHasArrived())
                    {
                        CompleteInitialArrival();
                    }
                    else if (now >= nextActionTick)
                    {
                        RetryInitialGrant(homeMap);
                    }

                    break;

                case MaidnoidChapterPState.AwaitingCertification:
                    if (SelectedMaidnoidCertified())
                    {
                        state =
                            MaidnoidChapterPState.AwaitingRecoveryContact;
                        nextActionTick = now + RecoveryContactDelayTicks;
                    }

                    break;

                case MaidnoidChapterPState.AwaitingRecoveryContact:
                    if (now >= nextActionTick)
                    {
                        QueueRecoveryContact();
                    }

                    break;

                case MaidnoidChapterPState.RecoveryMissionIssued:
                    if (RecoverySiteCleared())
                    {
                        TryGrantMissingMaidnoid(homeMap);
                    }

                    break;

                case MaidnoidChapterPState.AwaitingRecoveredArrival:
                    if (PlayerHas(StormDefName)
                        && PlayerHas(PhantomDefName))
                    {
                        CompleteReunion();
                    }
                    else if (now >= nextActionTick)
                    {
                        TryGrantMissingMaidnoid(homeMap);
                    }

                    break;
            }
        }

        private void QueueCoreContact()
        {
            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapterP.core_contact",
                    "Mech_Steelvivian",
                    "MaidnoidAdventures_ChapterP_CoreTitle".Translate(),
                    "MaidnoidAdventures_ChapterP_CoreIntro".Translate(),
                    "Things/Pawn/Mechanoid/Steelvivian/Steelvivian_south",
                    BuildChoices(
                        "MaidnoidAdventures_ChapterP_Core",
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Playful),
                    delegate
                    {
                        dialogueQueued = false;
                        MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                            MaidnoidMilestone.MarinaCoreContacted);
                        state =
                            MaidnoidChapterPState.AwaitingNegotiation;
                        nextActionTick =
                            Find.TickManager.TicksGame
                            + NegotiationDelayTicks;
                    },
                    continueLabel:
                        "MaidnoidAdventures_Dialogue_ContinueTransmission"
                            .Translate()));
        }

        private void QueueNegotiation(Map homeMap)
        {
            Pawn negotiator = FindBestNegotiator(out int socialLevel);
            bool canRecruitBoth = negotiator != null
                && socialLevel >= RequiredSocialLevel;
            string intro = canRecruitBoth
                ? "MaidnoidAdventures_ChapterP_NegotiationIntroBoth"
                    .Translate(
                        negotiator.LabelShortCap,
                        socialLevel,
                        RequiredSocialLevel)
                : "MaidnoidAdventures_ChapterP_NegotiationIntroSingle"
                    .Translate(
                        negotiator?.LabelShortCap
                            ?? "MaidnoidAdventures_ChapterP_NoNegotiator"
                                .Translate(),
                        Math.Max(0, socialLevel),
                        RequiredSocialLevel);

            var choices = new List<MaidnoidDialogueChoice>
            {
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterP_NegotiationStormChoice"
                        .Translate(),
                    "MaidnoidAdventures_ChapterP_NegotiationStormReply"
                        .Translate(),
                    MaidnoidDialogueTone.Direct,
                    replyPortraitPath:
                        "Things/Pawn/Mechanoid/Marina/Marina_south")
            };
            var choiceSelections = new List<MaidnoidMarinaSelection>
            {
                MaidnoidMarinaSelection.Stormmarina
            };

            choices.Add(
                new MaidnoidDialogueChoice(
                    "MaidnoidAdventures_ChapterP_NegotiationPhantomChoice"
                        .Translate(),
                    "MaidnoidAdventures_ChapterP_NegotiationPhantomReply"
                        .Translate(),
                    MaidnoidDialogueTone.Playful,
                    replyPortraitPath:
                        "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south"));
            choiceSelections.Add(MaidnoidMarinaSelection.Phantomsail);

            if (canRecruitBoth)
            {
                choices.Add(
                    new MaidnoidDialogueChoice(
                        "MaidnoidAdventures_ChapterP_NegotiationBothChoice"
                            .Translate(),
                        "MaidnoidAdventures_ChapterP_NegotiationBothReply"
                            .Translate(negotiator.LabelShortCap),
                        MaidnoidDialogueTone.Warm,
                        replyPortraitPath:
                            "Things/Pawn/Mechanoid/Marina/Marina_south",
                        replySecondaryPortraitPath:
                            "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south"));
                choiceSelections.Add(MaidnoidMarinaSelection.Both);
            }

            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapterP.negotiation",
                    "Mech_Marina",
                    "MaidnoidAdventures_ChapterP_NegotiationTitle"
                        .Translate(),
                    intro,
                    "Things/Pawn/Mechanoid/Marina/Marina_south",
                    choices,
                    selected =>
                    {
                        dialogueQueued = false;
                        MaidnoidMarinaSelection requested =
                            choiceSelections[selected];
                        BeginInitialGrant(homeMap, requested);
                    },
                    continueLabel:
                        "MaidnoidAdventures_Dialogue_ContinueTransmission"
                            .Translate(),
                    replyPortraitPath:
                        "Things/Pawn/Mechanoid/Marina/Marina_south",
                    secondaryPortraitPath:
                        "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south",
                    portraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette,
                    secondaryPortraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette));
        }

        private void BeginInitialGrant(
            Map homeMap,
            MaidnoidMarinaSelection requested)
        {
            selection = requested;
            StormmarinaArrivalAdapter.MarkOriginalGrantResolved();

            bool granted = requested switch
            {
                MaidnoidMarinaSelection.Stormmarina =>
                    StormmarinaArrivalAdapter.TryGrantScenarioPawn(
                        homeMap,
                        StormDefName),
                MaidnoidMarinaSelection.Phantomsail =>
                    StormmarinaArrivalAdapter.TryGrantScenarioPawn(
                        homeMap,
                        PhantomDefName),
                MaidnoidMarinaSelection.Both =>
                    StormmarinaArrivalAdapter.TryGrantScenarioPawn(
                        homeMap,
                        StormDefName)
                    & StormmarinaArrivalAdapter.TryGrantScenarioPawn(
                        homeMap,
                        PhantomDefName),
                _ => false
            };

            if (!granted)
            {
                Messages.Message(
                    "MaidnoidAdventures_ChapterP_GrantFailed".Translate(),
                    MessageTypeDefOf.RejectInput,
                    false);
            }

            state = MaidnoidChapterPState.AwaitingInitialArrival;
            nextActionTick =
                Find.TickManager.TicksGame + ArrivalRetryDelayTicks;
        }

        private void RetryInitialGrant(Map homeMap)
        {
            BeginInitialGrant(homeMap, selection);
        }

        private bool InitialSelectionHasArrived()
        {
            return selection switch
            {
                MaidnoidMarinaSelection.Stormmarina =>
                    PlayerHas(StormDefName),
                MaidnoidMarinaSelection.Phantomsail =>
                    PlayerHas(PhantomDefName),
                MaidnoidMarinaSelection.Both =>
                    PlayerHas(StormDefName) && PlayerHas(PhantomDefName),
                _ => false
            };
        }

        private void CompleteInitialArrival()
        {
            ReconcileOwnedMaidnoids();
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.GravshipCommandChoiceUnlocked);
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MarinaProductionUnlocked);

            if (selection == MaidnoidMarinaSelection.Both)
            {
                CompleteChapterP();
                if (!initialArrivalDialogueShown)
                {
                    initialArrivalDialogueShown = true;
                    QueueJointArrival();
                }

                return;
            }

            state = MaidnoidChapterPState.AwaitingCertification;
            nextActionTick = -1;
            if (!initialArrivalDialogueShown)
            {
                initialArrivalDialogueShown = true;
                QueueSingleArrival();
            }
        }

        private bool SelectedMaidnoidCertified()
        {
            MarinaFleetProgressWorldComponent progress =
                MarinaFleetProgressUtility.Progress;
            return selection switch
            {
                MaidnoidMarinaSelection.Stormmarina =>
                    progress?.StormRewardUnlocked == true,
                MaidnoidMarinaSelection.Phantomsail =>
                    progress?.PhantomsailRewardUnlocked == true,
                _ => false
            };
        }

        private void QueueRecoveryContact()
        {
            bool missingStorm =
                selection == MaidnoidMarinaSelection.Phantomsail;
            string prefix = missingStorm
                ? "MaidnoidAdventures_ChapterP_MissingStorm"
                : "MaidnoidAdventures_ChapterP_MissingPhantom";
            string portraitPath = missingStorm
                ? "Things/Pawn/Mechanoid/Marina/Marina_south"
                : "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south";
            string revealedPortraitPath = missingStorm
                ? "Things/Pawn/Mechanoid/Marina/Marina_south"
                : "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south";
            string speakerDefName = missingStorm
                ? StormDefName
                : PhantomDefName;

            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    missingStorm
                        ? "chapterP.missing_storm_contact"
                        : "chapterP.missing_phantom_contact",
                    speakerDefName,
                    (prefix + "Title").Translate(),
                    (prefix + "Intro").Translate(),
                    portraitPath,
                    BuildChoices(
                        prefix,
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Playful),
                    delegate
                    {
                        dialogueQueued = false;
                        MaidnoidCampaignUtility.Progress
                            ?.TryCompleteMilestone(
                                missingStorm
                                    ? MaidnoidMilestone
                                        .MarinaStormRecoveryMissionUnlocked
                                    : MaidnoidMilestone
                                        .MarinaPhantomsailRecoveryMissionUnlocked);
                        state =
                            MaidnoidChapterPState.RecoveryMissionIssued;
                    },
                    continueLabel:
                        "MaidnoidAdventures_Dialogue_ContinueTransmission"
                            .Translate(),
                    replyPortraitPath: revealedPortraitPath,
                    portraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette));
        }

        private bool RecoverySiteCleared()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            return selection switch
            {
                MaidnoidMarinaSelection.Stormmarina =>
                    progress?.HasMilestone(
                        MaidnoidMilestone
                            .MarinaPhantomsailRecoverySiteCleared)
                    == true,
                MaidnoidMarinaSelection.Phantomsail =>
                    progress?.HasMilestone(
                        MaidnoidMilestone
                            .MarinaStormRecoverySiteCleared)
                    == true,
                _ => false
            };
        }

        private void TryGrantMissingMaidnoid(Map homeMap)
        {
            string missingDefName =
                selection == MaidnoidMarinaSelection.Stormmarina
                    ? PhantomDefName
                    : StormDefName;
            StormmarinaArrivalAdapter.TryGrantScenarioPawn(
                homeMap,
                missingDefName);
            state = MaidnoidChapterPState.AwaitingRecoveredArrival;
            nextActionTick =
                Find.TickManager.TicksGame + ArrivalRetryDelayTicks;
        }

        private void OpenGestationRoute(
            MaidnoidCampaignWorldComponent campaign)
        {
            if (campaign == null
                || !campaign.TryCompleteMilestone(
                    MaidnoidMilestone.MarinaGestationRouteOpened))
            {
                return;
            }

            Find.LetterStack.ReceiveLetter(
                "MaidnoidAdventures_ChapterP_GestationRouteLabel".Translate(),
                "MaidnoidAdventures_ChapterP_GestationRouteText".Translate(),
                LetterDefOf.PositiveEvent);
        }

        private void CompleteGestatedReunion()
        {
            ReconcileOwnedMaidnoids();
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MarinaProductionUnlocked);
            CompleteChapterP();
            if (!reunionDialogueShown)
            {
                reunionDialogueShown = true;
                dialogueQueued = true;
                Find.WindowStack.Add(
                    new Dialog_MaidnoidChoiceDialogue(
                        "chapterP.gestated_reunion",
                        PhantomDefName,
                        "MaidnoidAdventures_ChapterP_GestatedReunionTitle"
                            .Translate(),
                        "MaidnoidAdventures_ChapterP_GestatedReunionIntro"
                            .Translate(),
                        "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south",
                        BuildChoices(
                            "MaidnoidAdventures_ChapterP_GestatedReunion",
                            MaidnoidDialogueTone.Warm,
                            MaidnoidDialogueTone.Direct,
                            MaidnoidDialogueTone.Playful),
                        delegate { dialogueQueued = false; }));
            }
        }

        private void CompleteReunion()
        {
            ReconcileOwnedMaidnoids();
            CompleteChapterP();
            if (!reunionDialogueShown)
            {
                reunionDialogueShown = true;
                QueueReunion();
            }
        }

        private void CompleteChapterP()
        {
            state = MaidnoidChapterPState.Completed;
            nextActionTick = -1;
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MarinaBothRecruited);
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                MaidnoidMilestone.MarinaChapterPCompleted);
            MarinaFleetProgressUtility.ReconcileFleetConnections();
            MarinaFleetProgressUtility.ScheduleFleetConnectionReconcile();
        }

        private void QueueSingleArrival()
        {
            bool storm = selection == MaidnoidMarinaSelection.Stormmarina;
            string prefix = storm
                ? "MaidnoidAdventures_ChapterP_StormArrival"
                : "MaidnoidAdventures_ChapterP_PhantomArrival";
            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    storm
                        ? "chapterP.storm_arrival"
                        : "chapterP.phantom_arrival",
                    storm ? StormDefName : PhantomDefName,
                    (prefix + "Title").Translate(),
                    (prefix + "Intro").Translate(),
                    storm
                        ? "Things/Pawn/Mechanoid/Marina/Marina_south"
                        : "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south",
                    BuildChoices(
                        prefix,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Playful),
                    delegate { dialogueQueued = false; }));
        }

        private void QueueJointArrival()
        {
            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapterP.joint_arrival",
                    StormDefName,
                    "MaidnoidAdventures_ChapterP_JointArrivalTitle"
                        .Translate(),
                    "MaidnoidAdventures_ChapterP_JointArrivalIntro"
                        .Translate(),
                    "Things/Pawn/Mechanoid/Marina/Marina_south",
                    BuildChoices(
                        "MaidnoidAdventures_ChapterP_JointArrival",
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Playful),
                    delegate { dialogueQueued = false; }));
        }

        private void QueueReunion()
        {
            dialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapterP.reunion",
                    PhantomDefName,
                    "MaidnoidAdventures_ChapterP_ReunionTitle".Translate(),
                    "MaidnoidAdventures_ChapterP_ReunionIntro".Translate(),
                    "Things/Pawn/Mechanoid/Phantomsail/Phantomsail_south",
                    BuildChoices(
                        "MaidnoidAdventures_ChapterP_Reunion",
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Playful),
                    delegate { dialogueQueued = false; }));
        }

        private void TryUnlockSeiren()
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            MarinaFleetProgressWorldComponent fleet =
                MarinaFleetProgressUtility.Progress;
            if (dialogueQueued
                || seirenDialogueQueued
                || MaidnoidDialogueWindowOpen()
                || campaign == null
                || campaign.HasMilestone(
                    MaidnoidMilestone.MarinaSeirenUnlocked)
                || !PlayerHas(StormDefName))
            {
                return;
            }

            // Seiren is required for the ending, so a colony that never flies a
            // gravship must still reach her: finishing chapter P (the two
            // captains reunited) unlocks her too, with its own introduction.
            bool launched = fleet != null && fleet.GravshipLaunches >= 1;
            if (!launched
                && !campaign.HasMilestone(
                    MaidnoidMilestone.MarinaChapterPCompleted))
            {
                return;
            }

            seirenDialogueQueued = true;
            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "chapterP.seiren_protocol",
                    SeirenDefName,
                    "MaidnoidAdventures_ChapterP_SeirenTitle".Translate(),
                    (launched
                        ? "MaidnoidAdventures_ChapterP_SeirenIntro"
                        : "MaidnoidAdventures_ChapterP_SeirenIntroLogs")
                        .Translate(),
                    "Things/Pawn/Mechanoid/Seiren/Seiren_south",
                    BuildChoices(
                        "MaidnoidAdventures_ChapterP_Seiren",
                        MaidnoidDialogueTone.Warm,
                        MaidnoidDialogueTone.Direct,
                        MaidnoidDialogueTone.Playful),
                    delegate
                    {
                        seirenDialogueQueued = false;
                        campaign.TryCompleteMilestone(
                            MaidnoidMilestone.MarinaSeirenUnlocked);
                        Messages.Message(
                            "MaidnoidAdventures_ChapterP_SeirenUnlocked"
                                .Translate(),
                            MessageTypeDefOf.PositiveEvent,
                            false);
                    },
                    continueLabel:
                        "MaidnoidAdventures_Dialogue_ContinueTransmission"
                            .Translate(),
                    portraitPresentation:
                        MaidnoidPortraitPresentation.Silhouette));
        }

        private void ReconcileOwnedMaidnoids()
        {
            MaidnoidCampaignWorldComponent campaign =
                MaidnoidCampaignUtility.Progress;
            if (campaign?.IsScenario != true)
            {
                return;
            }

            bool hasStorm = PlayerHas(StormDefName);
            bool hasPhantom = PlayerHas(PhantomDefName);
            if (hasStorm)
            {
                campaign.TryCompleteMilestone(
                    MaidnoidMilestone.MarinaStormRecruited);
            }

            if (hasPhantom)
            {
                campaign.TryCompleteMilestone(
                    MaidnoidMilestone.MarinaPhantomsailRecruited);
            }

            if (hasStorm || hasPhantom)
            {
                StormmarinaArrivalAdapter.MarkOriginalGrantResolved();
            }

            if (hasStorm && hasPhantom)
            {
                campaign.TryCompleteMilestone(
                    MaidnoidMilestone.MarinaBothRecruited);
            }
        }

        private static bool PlayerHas(string defName)
        {
            foreach (Pawn pawn
                in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                if (pawn?.Faction == Faction.OfPlayer
                    && MaidnoidFormSwitchUtility.MatchesFamily(pawn, defName))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool PlayerHasGravEngine()
        {
            ThingDef engineDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                GravEngineDefName);
            ThingDef minifiedEngineDef =
                DefDatabase<ThingDef>.GetNamedSilentFail(
                    MinifiedGravEngineDefName);
            if (engineDef == null && minifiedEngineDef == null)
            {
                return false;
            }

            List<Map> maps = Find.Maps;
            for (int index = 0; index < maps.Count; index++)
            {
                Map map = maps[index];
                if (!map.IsPlayerHome)
                {
                    continue;
                }

                if ((engineDef != null
                        && map.listerThings.ThingsOfDef(engineDef).Count > 0)
                    || (minifiedEngineDef != null
                        && map.listerThings
                            .ThingsOfDef(minifiedEngineDef).Count > 0))
                {
                    return true;
                }
            }

            return false;
        }

        private static Pawn FindBestNegotiator(out int socialLevel)
        {
            Pawn bestPawn = null;
            socialLevel = -1;
            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                IReadOnlyList<Pawn> colonists =
                    maps[mapIndex].mapPawns.FreeColonistsSpawned;
                for (int pawnIndex = 0;
                    pawnIndex < colonists.Count;
                    pawnIndex++)
                {
                    Pawn pawn = colonists[pawnIndex];
                    SkillRecord social =
                        pawn?.skills?.GetSkill(SkillDefOf.Social);
                    if (social == null || social.Level <= socialLevel)
                    {
                        continue;
                    }

                    bestPawn = pawn;
                    socialLevel = social.Level;
                }
            }

            return bestPawn;
        }

        private static bool MaidnoidDialogueWindowOpen()
        {
            return Find.WindowStack
                ?.IsOpen<Dialog_MaidnoidChoiceDialogue>() == true;
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices(
            string prefix,
            params MaidnoidDialogueTone[] tones)
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < tones.Length; index++)
            {
                choices.Add(
                    new MaidnoidDialogueChoice(
                        (prefix + "Choice" + (index + 1)).Translate(),
                        (prefix + "Reply" + (index + 1)).Translate(),
                        tones[index]));
            }

            return choices;
        }
    }
}
