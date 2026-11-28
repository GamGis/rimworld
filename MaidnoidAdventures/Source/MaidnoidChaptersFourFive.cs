using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public sealed class QuestPart_MaidnoidCharacterDialogue
        : QuestPartActivable
    {
        public string sceneId;
        public string speakerDefName;
        public string title;
        public string intro;
        public string presentSpeakerIntro;
        public bool presentSpeakerMustBeOriginal;
        public string portraitPath;
        public string replyPortraitPath;
        public MaidnoidPortraitPresentation portraitPresentation;
        public MaidnoidPortraitPresentation replyPortraitPresentation;
        public string continueLabel;
        public string presentSpeakerContinueLabel;
        public List<string> choiceLabels = new List<string>();
        public List<string> choiceReplies = new List<string>();
        public List<MaidnoidDialogueTone> choiceTones =
            new List<MaidnoidDialogueTone>();
        // Optional per-choice quest signals, index-aligned with the choices. Most scenes leave
        // this empty because every answer leads to the same result.
        public List<string> choiceSignals = new List<string>();

        private bool completed;
        private bool dialogueQueued;

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled
                || completed
                || dialogueQueued
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            dialogueQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (State != QuestPartState.Enabled
                    || completed
                    || Find.WindowStack == null)
                {
                    dialogueQueued = false;
                    return;
                }

                if (Find.WindowStack
                    .IsOpen<Dialog_MaidnoidChoiceDialogue>())
                {
                    dialogueQueued = false;
                    return;
                }

                MaidnoidCodexUtility.Discover(speakerDefName);

                var choices = new List<MaidnoidDialogueChoice>();
                int count = Math.Min(choiceLabels.Count, choiceReplies.Count);
                for (int index = 0; index < count; index++)
                {
                    MaidnoidDialogueTone tone = index < choiceTones.Count
                        ? choiceTones[index]
                        : MaidnoidDialogueTone.Neutral;
                    choices.Add(
                        new MaidnoidDialogueChoice(
                            choiceLabels[index],
                            choiceReplies[index],
                            tone));
                }

                if (choices.Count == 0)
                {
                    Log.Error(
                        "[MaidnoidAdventures] Character dialogue has no "
                        + "valid choices: " + sceneId);
                    completed = true;
                    dialogueQueued = false;
                    Complete();
                    return;
                }

                Find.WindowStack.Add(
                    new Dialog_MaidnoidChoiceDialogue(
                        sceneId,
                        speakerDefName,
                        title,
                        ResolveIntroForCurrentSpeakerLocation(),
                        portraitPath,
                        choices,
                        Resolve,
                        ResolveContinueLabelForCurrentSpeakerLocation(),
                        replyPortraitPath,
                        portraitPresentation: portraitPresentation,
                        replyPortraitPresentation:
                            replyPortraitPresentation));
            });
        }

        private void Resolve(int choiceIndex)
        {
            if (completed)
            {
                return;
            }

            completed = true;
            dialogueQueued = false;
            if (choiceSignals != null
                && choiceIndex >= 0
                && choiceIndex < choiceSignals.Count
                && !choiceSignals[choiceIndex].NullOrEmpty())
            {
                Find.SignalManager.SendSignal(
                    new Signal(choiceSignals[choiceIndex]));
            }

            Complete();
        }

        private string ResolveIntroForCurrentSpeakerLocation()
        {
            if (presentSpeakerIntro.NullOrEmpty()
                || speakerDefName.NullOrEmpty())
            {
                return intro;
            }

            return IsSpeakerPresent() ? presentSpeakerIntro : intro;
        }

        private string ResolveContinueLabelForCurrentSpeakerLocation()
        {
            if (presentSpeakerContinueLabel.NullOrEmpty()
                || speakerDefName.NullOrEmpty())
            {
                return continueLabel;
            }

            return IsSpeakerPresent()
                ? presentSpeakerContinueLabel
                : continueLabel;
        }

        private bool IsSpeakerPresent()
        {
            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            List<Map> maps = Find.Maps;
            for (int mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                Map map = maps[mapIndex];
                if (map?.IsPlayerHome != true || map.IsPocketMap)
                {
                    continue;
                }

                IReadOnlyList<Pawn> pawns =
                    map.mapPawns?.AllPawnsSpawned;
                if (pawns == null)
                {
                    continue;
                }

                for (int pawnIndex = 0; pawnIndex < pawns.Count; pawnIndex++)
                {
                    Pawn pawn = pawns[pawnIndex];
                    if (pawn?.Faction != Faction.OfPlayer
                        || pawn.def?.defName != speakerDefName
                        || pawn.Dead
                        || (presentSpeakerMustBeOriginal
                            && progress?.IsOriginal(pawn) != true))
                    {
                        continue;
                    }

                    return true;
                }
            }

            return false;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref sceneId, "sceneId");
            Scribe_Values.Look(ref speakerDefName, "speakerDefName");
            Scribe_Values.Look(ref title, "title");
            Scribe_Values.Look(ref intro, "intro");
            Scribe_Values.Look(
                ref presentSpeakerIntro,
                "presentSpeakerIntro");
            Scribe_Values.Look(
                ref presentSpeakerMustBeOriginal,
                "presentSpeakerMustBeOriginal",
                false);
            Scribe_Values.Look(ref portraitPath, "portraitPath");
            Scribe_Values.Look(
                ref replyPortraitPath,
                "replyPortraitPath");
            Scribe_Values.Look(
                ref portraitPresentation,
                "portraitPresentation",
                MaidnoidPortraitPresentation.Normal);
            Scribe_Values.Look(
                ref replyPortraitPresentation,
                "replyPortraitPresentation",
                MaidnoidPortraitPresentation.Normal);
            Scribe_Values.Look(ref continueLabel, "continueLabel");
            Scribe_Values.Look(
                ref presentSpeakerContinueLabel,
                "presentSpeakerContinueLabel");
            Scribe_Collections.Look(
                ref choiceLabels,
                "choiceLabels",
                LookMode.Value);
            Scribe_Collections.Look(
                ref choiceReplies,
                "choiceReplies",
                LookMode.Value);
            Scribe_Collections.Look(
                ref choiceTones,
                "choiceTones",
                LookMode.Value);
            Scribe_Collections.Look(
                ref choiceSignals,
                "choiceSignals",
                LookMode.Value);
            Scribe_Values.Look(ref completed, "completed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                choiceLabels ??= new List<string>();
                choiceReplies ??= new List<string>();
                choiceTones ??= new List<MaidnoidDialogueTone>();
                choiceSignals ??= new List<string>();
                dialogueQueued = false;
            }
        }
    }

    public sealed class QuestNode_MaidnoidCharacterDialogue : QuestNode
    {
        public SlateRef<string> inSignalEnable;
        public SlateRef<string> outSignalComplete;
        public string sceneId;
        public string speakerDefName;
        public string titleKey;
        public string introKey;
        public string presentSpeakerIntroKey;
        public bool presentSpeakerMustBeOriginal;
        public string portraitPath;
        public string replyPortraitPath;
        public MaidnoidPortraitPresentation portraitPresentation;
        public MaidnoidPortraitPresentation replyPortraitPresentation;
        public string continueKey;
        public string presentSpeakerContinueKey;
        public bool introWithMorganScore;
        public List<string> choiceLabelKeys;
        public List<string> choiceReplyKeys;
        public List<MaidnoidDialogueTone> choiceTones;
        public List<string> choiceOutSignals;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && !outSignalComplete.GetValue(slate).NullOrEmpty()
                && !sceneId.NullOrEmpty()
                && !titleKey.NullOrEmpty()
                && !introKey.NullOrEmpty()
                && choiceLabelKeys?.Count > 0
                && choiceReplyKeys?.Count == choiceLabelKeys.Count;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            string translatedIntro = introWithMorganScore
                ? introKey.Translate(
                    MagnaFortressArrivalAdapter.ReadStoredMorganScore())
                : introKey.Translate();
            var labels = new List<string>();
            var replies = new List<string>();
            for (int index = 0; index < choiceLabelKeys.Count; index++)
            {
                labels.Add(choiceLabelKeys[index].Translate());
                replies.Add(choiceReplyKeys[index].Translate());
            }

            var part = new QuestPart_MaidnoidCharacterDialogue
            {
                inSignalEnable = inSignalEnable.GetValue(slate).NullOrEmpty()
                    ? QuestGen.quest.InitiateSignal
                    : QuestGenUtility.HardcodedSignalWithQuestID(
                        inSignalEnable.GetValue(slate)),
                sceneId = sceneId,
                speakerDefName = speakerDefName,
                title = titleKey.Translate(),
                intro = translatedIntro,
                presentSpeakerIntro = presentSpeakerIntroKey.NullOrEmpty()
                    ? null
                    : presentSpeakerIntroKey.Translate(),
                presentSpeakerMustBeOriginal =
                    this.presentSpeakerMustBeOriginal,
                portraitPath = portraitPath,
                replyPortraitPath = replyPortraitPath,
                portraitPresentation = portraitPresentation,
                replyPortraitPresentation = replyPortraitPresentation,
                continueLabel = continueKey.NullOrEmpty()
                    ? "MaidnoidAdventures_Dialogue_Continue".Translate()
                    : continueKey.Translate(),
                presentSpeakerContinueLabel =
                    presentSpeakerContinueKey.NullOrEmpty()
                        ? null
                        : presentSpeakerContinueKey.Translate(),
                choiceLabels = labels,
                choiceReplies = replies,
                choiceTones = choiceTones != null
                    ? new List<MaidnoidDialogueTone>(choiceTones)
                    : new List<MaidnoidDialogueTone>()
            };
            if (choiceOutSignals != null)
            {
                foreach (string signal in choiceOutSignals)
                {
                    part.choiceSignals.Add(signal.NullOrEmpty()
                        ? null
                        : QuestGenUtility.HardcodedSignalWithQuestID(signal));
                }
            }
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidOwnedPawnGate
        : QuestPartActivable
    {
        public string thingDefName;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        private bool completed;

        public override string DescriptionPart
        {
            get
            {
                string key = completed
                    ? completedDescriptionKey
                    : activeDescriptionKey;
                return key.NullOrEmpty() ? null : key.Translate();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled
                || completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 250 != quest.id % 250)
            {
                return;
            }

            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive)
            {
                // A finished mech waits inside its gestator, already in the player faction,
                // until a mechanitor ejects it; it only counts once it is out of the building.
                if (pawn?.Faction == Faction.OfPlayer
                    && pawn.def?.defName == thingDefName
                    && !(pawn.ParentHolder is Building))
                {
                    completed = true;
                    Complete();
                    return;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref thingDefName, "thingDefName");
            Scribe_Values.Look(
                ref activeDescriptionKey,
                "activeDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_Values.Look(ref completed, "completed", false);
        }
    }

    public sealed class QuestNode_MaidnoidOwnedPawnGate : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public string thingDefName;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && !thingDefName.NullOrEmpty()
                && DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName)
                    != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_MaidnoidOwnedPawnGate
            {
                inSignalEnable = QuestGen.quest.InitiateSignal,
                thingDefName = thingDefName,
                activeDescriptionKey = activeDescriptionKey,
                completedDescriptionKey = completedDescriptionKey
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }

    public sealed class QuestPart_MaidnoidChapterReport
        : QuestPartActivable
    {
        public string optionLabelKey;
        public string awaitingDescriptionKey;
        public string completedDescriptionKey;
        public string requiredResearchDefName;
        public List<string> endpointThingDefNames = new List<string>();
        public MaidnoidMilestone completionMilestone;

        private bool completed;

        public override string DescriptionPart =>
            (completed ? completedDescriptionKey : awaitingDescriptionKey)
                .NullOrEmpty()
                ? null
                : (completed
                    ? completedDescriptionKey
                    : awaitingDescriptionKey).Translate();

        public bool AcceptsEndpoint(Pawn pawn)
        {
            return State == QuestPartState.Enabled
                && pawn?.Faction == Faction.OfPlayer
                && (MaidnoidSortieChapterQuestUtility.HasMechlink(pawn)
                    || endpointThingDefNames.Contains(
                        pawn.def?.defName));
        }

        public bool TryMarkReady(Map map, out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (completed || map?.IsPlayerHome != true)
            {
                return false;
            }

            if (!requiredResearchDefName.NullOrEmpty())
            {
                ResearchProjectDef research =
                    DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                        requiredResearchDefName);
                if (research?.IsFinished != true)
                {
                    rejection = "MaidnoidAdventures_ChapterReport_ResearchLocked"
                        .Translate(research?.LabelCap ?? requiredResearchDefName);
                    return false;
                }
            }

            completed = true;
            MaidnoidCampaignUtility.Progress?.TryCompleteMilestone(
                completionMilestone);
            Complete();
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref optionLabelKey, "optionLabelKey");
            Scribe_Values.Look(
                ref awaitingDescriptionKey,
                "awaitingDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_Values.Look(
                ref requiredResearchDefName,
                "requiredResearchDefName");
            Scribe_Collections.Look(
                ref endpointThingDefNames,
                "endpointThingDefNames",
                LookMode.Value);
            Scribe_Values.Look(
                ref completionMilestone,
                "completionMilestone",
                MaidnoidMilestone.None);
            Scribe_Values.Look(ref completed, "completed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                endpointThingDefNames ??= new List<string>();
            }
        }
    }

    public sealed class QuestNode_MaidnoidChapterReport : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public string optionLabelKey;
        public string awaitingDescriptionKey;
        public string completedDescriptionKey;
        public string requiredResearchDefName;
        public List<string> endpointThingDefNames;
        public MaidnoidMilestone completionMilestone;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && completionMilestone != MaidnoidMilestone.None
                && !outSignalComplete.GetValue(slate).NullOrEmpty();
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_MaidnoidChapterReport
            {
                inSignalEnable = QuestGen.quest.InitiateSignal,
                optionLabelKey = optionLabelKey,
                awaitingDescriptionKey = awaitingDescriptionKey,
                completedDescriptionKey = completedDescriptionKey,
                requiredResearchDefName = requiredResearchDefName,
                endpointThingDefNames = endpointThingDefNames != null
                    ? new List<string>(endpointThingDefNames)
                    : new List<string>(),
                completionMilestone = completionMilestone
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }

    public sealed class FloatMenuOptionProvider_MaidnoidChapterReport
        : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(
            Pawn clickedPawn,
            FloatMenuContext context)
        {
            Pawn worker = context.FirstSelectedPawn;
            if (worker?.Faction != Faction.OfPlayer
                || worker.RaceProps?.Humanlike != true
                || worker.RaceProps.IsMechanoid
                || clickedPawn?.Map?.IsPlayerHome != true)
            {
                yield break;
            }

            QuestPart_MaidnoidChapterReport part =
                FindActivePart(clickedPawn);
            if (part == null)
            {
                yield break;
            }

            FloatMenuOption option =
                MaidnoidOperationApprovalUtility.CreateOption(
                    worker,
                    clickedPawn);
            if (option != null)
            {
                yield return option;
            }
        }

        internal static QuestPart_MaidnoidChapterReport FindActivePart(
            Pawn clickedPawn)
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return null;
            }

            for (int questIndex = 0; questIndex < quests.Count; questIndex++)
            {
                Quest quest = quests[questIndex];
                if (quest?.State != QuestState.Ongoing)
                {
                    continue;
                }

                IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    if (parts[partIndex]
                            is QuestPart_MaidnoidChapterReport report
                        && report.AcceptsEndpoint(clickedPawn))
                    {
                        return report;
                    }
                }
            }

            return null;
        }
    }

    internal static class MaidnoidChapterReportExtensions
    {
        public static bool TryMarkReadyPreview(
            this QuestPart_MaidnoidChapterReport part,
            out TaggedString rejection)
        {
            rejection = TaggedString.Empty;
            if (part == null)
            {
                return false;
            }

            if (!part.requiredResearchDefName.NullOrEmpty())
            {
                ResearchProjectDef research =
                    DefDatabase<ResearchProjectDef>.GetNamedSilentFail(
                        part.requiredResearchDefName);
                if (research?.IsFinished != true)
                {
                    rejection = "MaidnoidAdventures_ChapterReport_ResearchLocked"
                        .Translate(research?.LabelCap
                            ?? part.requiredResearchDefName);
                    return false;
                }
            }

            return true;
        }
    }

    internal enum MaidnoidJointRaidStage
    {
        Warning,
        Launching,
        Active,
        Completed
    }

    public sealed class QuestPart_MaidnoidJointRaid
        : QuestPartActivable
    {
        private const string UnicaFactionDefName =
            "MaidnoidAdventures_UnicaReclamation";
        private const string ShenlongFactionDefName =
            "MaidnoidAdventures_NeoShenlong";
        private const int RetryTicks = 2500;
        private const int BetweenWavesTicks = 600;

        public int warningTicks = 60000;
        public float firstWaveFactor = 0.65f;
        public float secondWaveFactor = 0.65f;
        public float minimumPointsPerWave = 350f;

        // 4장 8편 수송대 결과가 4장 9편의 신 셴롱 후속대(두 번째 파도)에만 닿는다.
        // 같은 공동 습격 파트를 5장 8편도 쓰므로 퀘스트 정의로 4장 9편만 고른다.
        // 첫 파도는 유니카 지상 타격대라 수송대와 무관하다.
        //  - 부관 편제 서약을 지키고 끊음: 중화기 ×0.70
        //  - 서약 이전 저장에서 장급 없이 끊음: ×0.85 (예전 규칙 유지)
        //  - 정보 지시(배차표 복사): 강하 대신 가장자리 진입
        private const string ConvoyTargetQuestDefName =
            "MaidnoidAdventures_ChapterFourSecurity";
        private const float ConvoyPledgeReduction = 0.70f;
        private const float ConvoyHeavyWeaponReduction = 0.85f;

        private bool IsConvoyFollowUpWave(int waveIndex)
        {
            return waveIndex > 0
                && quest?.root?.defName == ConvoyTargetQuestDefName;
        }

        private float ConvoyInterceptionFactor(int waveIndex)
        {
            if (!IsConvoyFollowUpWave(waveIndex))
            {
                return 1f;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.HasMilestone(
                    MaidnoidMilestone.ReturnRosterConvoyPledgeKept) == true)
            {
                return ConvoyPledgeReduction;
            }

            return progress?.HasMilestone(
                MaidnoidMilestone.ReturnRosterConvoyCommanderFree) == true
                    ? ConvoyHeavyWeaponReduction
                    : 1f;
        }

        private MaidnoidRaidArrivalPolicy WaveArrivalPolicy(int waveIndex)
        {
            if (waveIndex == 0)
            {
                return MaidnoidRaidArrivalPolicy.EdgeWalkIn;
            }

            return IsConvoyFollowUpWave(waveIndex)
                && MaidnoidCampaignUtility.Progress?.HasMilestone(
                    MaidnoidMilestone.ReturnRosterConvoyIntel) == true
                    ? MaidnoidRaidArrivalPolicy.EdgeWalkIn
                    : MaidnoidRaidArrivalPolicy.EdgeDropGroups;
        }
        public string warningLabelKey;
        public string warningTextKey;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        private MaidnoidJointRaidStage stage;
        private Map targetMap;
        private int nextActionTick = -1;
        private int nextWaveIndex;
        private bool warningSent;
        private List<Pawn> trackedRaiders = new List<Pawn>();

        public override string DescriptionPart =>
            (stage == MaidnoidJointRaidStage.Completed
                ? completedDescriptionKey
                : activeDescriptionKey).NullOrEmpty()
                ? null
                : (stage == MaidnoidJointRaidStage.Completed
                    ? completedDescriptionKey
                    : activeDescriptionKey).Translate();

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled
                || stage == MaidnoidJointRaidStage.Completed
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 60 != quest.id % 60)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (!MaidnoidMapValidity.IsUsableHome(targetMap))
            {
                targetMap = MaidnoidAzurChapterTwoUtility
                    .FindSurfaceHomeMap();
            }

            if (targetMap == null)
            {
                nextActionTick = now + RetryTicks;
                return;
            }

            MaidnoidCampaignThreatUtility.Reserve(targetMap, quest.id);
            if (!warningSent)
            {
                warningSent = true;
                stage = MaidnoidJointRaidStage.Warning;
                nextActionTick = now + warningTicks;
                Find.LetterStack?.ReceiveLetter(
                    warningLabelKey.Translate(),
                    warningTextKey.Translate(),
                    LetterDefOf.ThreatSmall,
                    new TargetInfo(targetMap.Center, targetMap));
                return;
            }

            if (now < nextActionTick
                || (nextWaveIndex == 0
                    && !MaidnoidCampaignThreatUtility.CanLaunch(
                        targetMap,
                        quest.id)))
            {
                return;
            }

            if (nextWaveIndex < 2)
            {
                // 2026-08-16 이전 저장은 강하 포드 사건이 성공했어도
                // 포드가 열리기 전 AllPawnsSpawned가 비어 있다는 이유로
                // 실패 처리했다. 그 상태(stage=Launching, 같은 wave index)에서
                // 이미 해당 세력의 적이 내려와 있다면 새 부대를 더 부르지 말고
                // 성공한 파동으로 복구한다.
                if (HasActiveWavePresence(nextWaveIndex))
                {
                    TrackSpawnedRaiders();
                    AdvanceWave(now);
                    return;
                }

                stage = MaidnoidJointRaidStage.Launching;
                if (!TryLaunchWave(nextWaveIndex))
                {
                    nextActionTick = now + RetryTicks;
                    return;
                }

                AdvanceWave(now);
                return;
            }

            TrackSpawnedRaiders();
            if (WaveDefeated())
            {
                stage = MaidnoidJointRaidStage.Completed;
                trackedRaiders.Clear();
                MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
                Complete();
            }
        }

        private bool TryLaunchWave(int waveIndex)
        {
            string factionDefName = waveIndex == 0
                ? UnicaFactionDefName
                : ShenlongFactionDefName;
            Faction faction = MaidnoidChapterOneUtility.FindLivingFaction(
                factionDefName);
            if (faction == null)
            {
                return true;
            }

            var before = new HashSet<int>();
            var pawns = new List<Pawn>();
            MaidnoidRaidArrivalUtility.CollectMapPawns(targetMap, pawns);
            for (int index = 0; index < pawns.Count; index++)
            {
                before.Add(pawns[index].thingIDNumber);
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(
                IncidentCategoryDefOf.ThreatBig,
                targetMap);
            parms.faction = faction;
            parms.forced = true;
            parms.raidArrivalMode = MaidnoidRaidArrivalUtility.ResolveDef(
                WaveArrivalPolicy(waveIndex));
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.points = MaidnoidCampaignThreatUtility.ApplyHomeRaidBudget(
                parms.points,
                waveIndex == 0 ? firstWaveFactor : secondWaveFactor,
                minimumPointsPerWave);
            parms.points *= ConvoyInterceptionFactor(waveIndex);

            if (!IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                return false;
            }

            MaidnoidRaidArrivalUtility.CollectMapPawns(targetMap, pawns);
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (!before.Contains(pawn.thingIDNumber)
                    && pawn.Faction == faction
                    && !trackedRaiders.Contains(pawn))
                {
                    trackedRaiders.Add(pawn);
                }
            }

            // IncidentWorker.TryExecute가 성공했다면 파동은 이미 발생했다.
            // 강하 포드의 탑승자는 이 시점에 아직 MapPawns에 없을 수 있으므로
            // 즉시 발견한 폰 수를 성공 판정으로 사용하면 안 된다. 포드가 열린
            // 뒤 QuestPartTick에서 다시 수집한다.
            return true;
        }

        private void AdvanceWave(int now)
        {
            nextWaveIndex++;
            nextActionTick = now + BetweenWavesTicks;
            if (nextWaveIndex >= 2)
            {
                stage = MaidnoidJointRaidStage.Active;
            }
        }

        private bool HasActiveWavePresence(int waveIndex)
        {
            if (stage != MaidnoidJointRaidStage.Launching
                || targetMap == null)
            {
                return false;
            }

            string factionDefName = waveIndex == 0
                ? UnicaFactionDefName
                : ShenlongFactionDefName;
            Faction faction = MaidnoidChapterOneUtility.FindLivingFaction(
                factionDefName);
            if (faction == null)
            {
                return false;
            }

            var pawns = new List<Pawn>();
            MaidnoidRaidArrivalUtility.CollectMapPawns(targetMap, pawns);
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn?.Faction == faction
                    && !pawn.Dead
                    && !pawn.Downed
                    && pawn.HostileTo(Faction.OfPlayer))
                {
                    return true;
                }
            }

            return false;
        }

        private void TrackSpawnedRaiders()
        {
            if (targetMap == null)
            {
                return;
            }

            Faction unica = MaidnoidChapterOneUtility.FindLivingFaction(
                UnicaFactionDefName);
            Faction shenlong = MaidnoidChapterOneUtility.FindLivingFaction(
                ShenlongFactionDefName);
            var pawns = new List<Pawn>();
            MaidnoidRaidArrivalUtility.CollectMapPawns(targetMap, pawns);
            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                if (pawn == null
                    || pawn.Dead
                    || pawn.Downed
                    || !pawn.HostileTo(Faction.OfPlayer)
                    || (pawn.Faction != unica && pawn.Faction != shenlong)
                    || trackedRaiders.Contains(pawn))
                {
                    continue;
                }

                trackedRaiders.Add(pawn);
            }
        }

        private bool WaveDefeated()
        {
            for (int index = trackedRaiders.Count - 1;
                index >= 0;
                index--)
            {
                Pawn pawn = trackedRaiders[index];
                if (pawn == null
                    || pawn.Destroyed
                    || pawn.Dead
                    || pawn.Downed
                    || pawn.MapHeld != targetMap
                    || pawn.Faction == Faction.OfPlayer)
                {
                    trackedRaiders.RemoveAt(index);
                }
            }

            return trackedRaiders.Count == 0;
        }

        public override void Cleanup()
        {
            MaidnoidCampaignThreatUtility.Release(targetMap, quest.id);
            base.Cleanup();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref warningTicks, "warningTicks", 60000);
            Scribe_Values.Look(
                ref firstWaveFactor,
                "firstWaveFactor",
                0.65f);
            Scribe_Values.Look(
                ref secondWaveFactor,
                "secondWaveFactor",
                0.65f);
            Scribe_Values.Look(
                ref minimumPointsPerWave,
                "minimumPointsPerWave",
                350f);
            Scribe_Values.Look(ref warningLabelKey, "warningLabelKey");
            Scribe_Values.Look(ref warningTextKey, "warningTextKey");
            Scribe_Values.Look(
                ref activeDescriptionKey,
                "activeDescriptionKey");
            Scribe_Values.Look(
                ref completedDescriptionKey,
                "completedDescriptionKey");
            Scribe_Values.Look(
                ref stage,
                "stage",
                MaidnoidJointRaidStage.Warning);
            Scribe_References.Look(ref targetMap, "targetMap");
            Scribe_Values.Look(ref nextActionTick, "nextActionTick", -1);
            Scribe_Values.Look(ref nextWaveIndex, "nextWaveIndex", 0);
            Scribe_Values.Look(ref warningSent, "warningSent", false);
            Scribe_Collections.Look(
                ref trackedRaiders,
                "trackedRaiders",
                LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trackedRaiders ??= new List<Pawn>();
            }
        }

        public override void AssignDebugData()
        {
            base.AssignDebugData();
            warningSent = true;
            nextActionTick = (Find.TickManager?.TicksGame ?? 0) + 60;
        }
    }

    public sealed class QuestNode_MaidnoidJointRaid : QuestNode
    {
        public SlateRef<string> outSignalComplete;
        public int warningTicks = 60000;
        public float firstWaveFactor = 0.65f;
        public float secondWaveFactor = 0.65f;
        public float minimumPointsPerWave = 350f;
        public string warningLabelKey;
        public string warningTextKey;
        public string activeDescriptionKey;
        public string completedDescriptionKey;

        protected override bool TestRunInt(Slate slate)
        {
            return MaidnoidCampaignUtility.Progress?.IsScenario == true
                && Find.AnyPlayerHomeMap != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_MaidnoidJointRaid
            {
                inSignalEnable = QuestGen.quest.InitiateSignal,
                warningTicks = warningTicks,
                firstWaveFactor = firstWaveFactor,
                secondWaveFactor = secondWaveFactor,
                minimumPointsPerWave = minimumPointsPerWave,
                warningLabelKey = warningLabelKey,
                warningTextKey = warningTextKey,
                activeDescriptionKey = activeDescriptionKey,
                completedDescriptionKey = completedDescriptionKey
            };
            part.outSignalsCompleted.Add(
                QuestGenUtility.HardcodedSignalWithQuestID(
                    outSignalComplete.GetValue(slate)));
            QuestGen.quest.AddPart(part);
        }
    }
}
