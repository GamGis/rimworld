using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    internal enum MaidnoidOrbitalReturnPhase
    {
        None = 0,
        Preparing = 1,
        ReadyForRollCall = 2,
        ReadyForFinal = 3,
        Completed = 4
    }

    internal sealed class MaidnoidOrbitalReturnReport
    {
        public bool MainStoryComplete;
        public int OriginalTotal;
        public int OriginalComplete;
        public int SideStoryTotal;
        public int SideStoryComplete;
        public int AffinityTotal;
        public int AffinityComplete;
        public readonly List<string> MissingMain = new List<string>();
        public readonly List<string> MissingOriginals = new List<string>();
        public readonly List<string> MissingSideStories = new List<string>();
        public readonly List<string> MissingAffinity = new List<string>();

        public bool Ready =>
            MainStoryComplete
            && MissingOriginals.Count == 0
            && MissingSideStories.Count == 0
            && MissingAffinity.Count == 0;

        public string ToDisplayString()
        {
            var builder = new StringBuilder();
            AppendSection(
                builder,
                "MaidnoidAdventures_Return_Status_Main".Translate(),
                MainStoryComplete ? 1 : 0,
                1,
                MissingMain);
            AppendSection(
                builder,
                "MaidnoidAdventures_Return_Status_Originals".Translate(),
                OriginalComplete,
                OriginalTotal,
                MissingOriginals);
            AppendSection(
                builder,
                "MaidnoidAdventures_Return_Status_Stories".Translate(),
                SideStoryComplete,
                SideStoryTotal,
                MissingSideStories);
            AppendSection(
                builder,
                "MaidnoidAdventures_Return_Status_Affinity".Translate(),
                AffinityComplete,
                AffinityTotal,
                MissingAffinity);
            return builder.ToString().TrimEnd();
        }

        private static void AppendSection(
            StringBuilder builder,
            string label,
            int complete,
            int total,
            List<string> missing)
        {
            builder.Append(complete == total ? "✓ " : "□ ");
            builder.Append(label);
            builder.Append("  ");
            builder.Append(complete);
            builder.Append('/');
            builder.Append(total);
            builder.AppendLine();
            if (missing.Count > 0)
            {
                builder.Append("   ");
                builder.AppendLine(string.Join(", ", missing));
            }

            builder.AppendLine();
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        private const int OrbitalReturnPreparationTicks =
            GenDate.TicksPerDay;

        private static readonly string[] EndingAffinityLineages =
        {
            "MaidnoidOriginal_Steelvivian",
            "MaidnoidOriginal_Grace",
            "MaidnoidOriginal_CinderChariot",
            "MaidnoidOriginal_TechRegina",
            "MaidnoidOriginal_Magna",
            "MaidnoidOriginal_SortieLion",
            "MaidnoidOriginal_Azurtrail",
            "MaidnoidOriginal_Shepherdi",
            "MaidnoidOriginal_Magellan",
            "MaidnoidOriginal_Stormmarina",
            "MaidnoidOriginal_Phantomsail",
            "MaidnoidOriginal_Seiren"
        };

        private MaidnoidOrbitalReturnPhase orbitalReturnPhase;
        private int orbitalReturnDepartureTick = -1;
        private int orbitalReturnFirstChoice = -1;
        private int orbitalReturnRollCallChoice = -1;
        private int orbitalReturnFinalChoice = -1;
        private bool orbitalReturnDialogueQueued;

        internal MaidnoidOrbitalReturnPhase OrbitalReturnPhase =>
            orbitalReturnPhase;

        internal int OrbitalReturnTicksRemaining =>
            orbitalReturnPhase == MaidnoidOrbitalReturnPhase.Preparing
                && Find.TickManager != null
                ? Math.Max(
                    0,
                    orbitalReturnDepartureTick
                        - Find.TickManager.TicksGame)
                : 0;

        private void ExposeOrbitalReturnEnding()
        {
            Scribe_Values.Look(
                ref orbitalReturnPhase,
                "maidnoidOrbitalReturnPhase",
                MaidnoidOrbitalReturnPhase.None);
            Scribe_Values.Look(
                ref orbitalReturnDepartureTick,
                "maidnoidOrbitalReturnDepartureTick",
                -1);
            Scribe_Values.Look(
                ref orbitalReturnFirstChoice,
                "maidnoidOrbitalReturnFirstChoice",
                -1);
            Scribe_Values.Look(
                ref orbitalReturnRollCallChoice,
                "maidnoidOrbitalReturnRollCallChoice",
                -1);
            Scribe_Values.Look(
                ref orbitalReturnFinalChoice,
                "maidnoidOrbitalReturnFinalChoice",
                -1);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                orbitalReturnDialogueQueued = false;
                if (orbitalReturnPhase
                        == MaidnoidOrbitalReturnPhase.Preparing
                    && orbitalReturnDepartureTick < 0)
                {
                    ResetOrbitalReturn();
                }
            }
        }

        internal MaidnoidOrbitalReturnReport EvaluateOrbitalReturn()
        {
            var report = new MaidnoidOrbitalReturnReport();
            bool campaignComplete = HasMilestone(
                MaidnoidMilestone.CampaignCompleted);
            bool shepherdiRestored = HasMilestone(
                MaidnoidMilestone.ShepherdiOriginalRestored);
            report.MainStoryComplete =
                IsScenario && campaignComplete && shepherdiRestored;
            if (!campaignComplete)
            {
                report.MissingMain.Add(
                    "MaidnoidAdventures_Return_Missing_Campaign".Translate());
            }
            if (!shepherdiRestored)
            {
                report.MissingMain.Add(
                    "MaidnoidAdventures_Return_Missing_Shepherdi".Translate());
            }

            IReadOnlyList<string> roster = EndingOriginalLineageDefNames;
            report.OriginalTotal = roster.Count;
            for (int index = 0; index < roster.Count; index++)
            {
                string lineageDefName = roster[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName
                        == lineageDefName);
                if (IsActiveEndingOriginal(record))
                {
                    report.OriginalComplete++;
                    continue;
                }

                MaidnoidOriginalLineageDef lineage = DefDatabase<
                        MaidnoidOriginalLineageDef>
                    .GetNamedSilentFail(lineageDefName);
                report.MissingOriginals.Add(
                    lineage?.LabelCap.ToString()
                    ?? record?.LastKnownLabel
                    ?? lineageDefName);
            }

            List<MaidnoidSideStoryDef> stories = DefDatabase<
                    MaidnoidSideStoryDef>
                .AllDefsListForReading
                .Where(story => story.requiredForEnding)
                .OrderBy(story => story.index)
                .ThenBy(story => story.defName, StringComparer.Ordinal)
                .ToList();
            report.SideStoryTotal = stories.Count;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (HasCompletedSideStory(story))
                {
                    report.SideStoryComplete++;
                }
                else
                {
                    report.MissingSideStories.Add(story.LabelCap.ToString());
                }
            }

            report.AffinityTotal = EndingAffinityLineages.Length;
            for (int index = 0;
                index < EndingAffinityLineages.Length;
                index++)
            {
                string lineageDefName = EndingAffinityLineages[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName
                        == lineageDefName);
                if (!IsActiveEndingOriginal(record)
                    || !MaidnoidAffinityProfiles.TryGet(
                        record.Pawn,
                        out MaidnoidAffinityProfile profile))
                {
                    MaidnoidOriginalLineageDef lineage = DefDatabase<
                            MaidnoidOriginalLineageDef>
                        .GetNamedSilentFail(lineageDefName);
                    report.MissingAffinity.Add(
                        "MaidnoidAdventures_Return_Missing_AffinityOriginal"
                            .Translate(
                                lineage?.LabelCap.ToString()
                                ?? lineageDefName));
                    continue;
                }

                Pawn controller = MechanitorUtility.GetOverseer(record.Pawn);
                int affinity = controller == null
                    ? 0
                    : MaidnoidAffinityUtility.Progress?.GetAffinity(
                        profile,
                        controller) ?? 0;
                if (controller != null && affinity >= 100)
                {
                    report.AffinityComplete++;
                }
                else
                {
                    report.MissingAffinity.Add(
                        controller == null
                            ? "MaidnoidAdventures_Return_Missing_Controller"
                                .Translate(profile.DisplayName)
                            : "MaidnoidAdventures_Return_Missing_Affinity"
                                .Translate(
                                    profile.DisplayName,
                                    affinity));
                }
            }

            return report;
        }

        internal bool CanShowOrbitalReturnCommand =>
            IsScenario
            && HasMilestone(MaidnoidMilestone.CampaignCompleted)
            && HasMilestone(MaidnoidMilestone.ShepherdiOriginalRestored)
            && orbitalReturnPhase != MaidnoidOrbitalReturnPhase.Completed;

        internal void OpenOrbitalReturnStatus()
        {
            if (!IsScenario || Find.WindowStack == null)
            {
                return;
            }

            Find.WindowStack.Add(new Dialog_MaidnoidOrbitalReturnStatus(this));
        }

        internal void BeginOrbitalReturn()
        {
            if (orbitalReturnPhase != MaidnoidOrbitalReturnPhase.None
                || !EvaluateOrbitalReturn().Ready)
            {
                return;
            }

            ShowOrbitalReturnActOne();
        }

        internal void CancelOrbitalReturn()
        {
            if (orbitalReturnPhase
                == MaidnoidOrbitalReturnPhase.Completed)
            {
                return;
            }

            ResetOrbitalReturn();
            Messages.Message(
                "MaidnoidAdventures_Return_Cancelled".Translate(),
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        private void StartOrbitalReturnPreparation(int choice)
        {
            if (!EvaluateOrbitalReturn().Ready)
            {
                ResetOrbitalReturn();
                return;
            }

            orbitalReturnFirstChoice = choice;
            orbitalReturnDepartureTick =
                (Find.TickManager?.TicksGame ?? 0)
                + OrbitalReturnPreparationTicks;
            orbitalReturnPhase = MaidnoidOrbitalReturnPhase.Preparing;
            Messages.Message(
                "MaidnoidAdventures_Return_PreparationStarted".Translate(),
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        private void TickOrbitalReturnEnding()
        {
            if (!IsScenario
                || Find.TickManager == null
                || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            if (orbitalReturnPhase
                    == MaidnoidOrbitalReturnPhase.Preparing
                && Find.TickManager.TicksGame
                    >= orbitalReturnDepartureTick)
            {
                if (!EvaluateOrbitalReturn().Ready)
                {
                    ResetOrbitalReturn();
                    Find.LetterStack.ReceiveLetter(
                        "MaidnoidAdventures_Return_InterruptedTitle"
                            .Translate(),
                        "MaidnoidAdventures_Return_InterruptedText"
                            .Translate(),
                        LetterDefOf.NegativeEvent);
                    return;
                }

                orbitalReturnPhase =
                    MaidnoidOrbitalReturnPhase.ReadyForRollCall;
            }

            if (orbitalReturnPhase
                == MaidnoidOrbitalReturnPhase.ReadyForRollCall)
            {
                QueueOrbitalReturnDialogue(ShowOrbitalReturnActTwo);
            }
            else if (orbitalReturnPhase
                == MaidnoidOrbitalReturnPhase.ReadyForFinal)
            {
                QueueOrbitalReturnDialogue(ShowOrbitalReturnActThree);
            }
        }

        private void QueueOrbitalReturnDialogue(Action show)
        {
            if (orbitalReturnDialogueQueued
                || Find.WindowStack == null
                || Find.WindowStack.IsOpen<Dialog_MaidnoidChoiceDialogue>())
            {
                return;
            }

            orbitalReturnDialogueQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                orbitalReturnDialogueQueued = false;
                if (ReferenceEquals(MaidnoidCampaignUtility.Progress, this))
                {
                    show();
                }
            });
        }

        private void ShowOrbitalReturnActOne()
        {
            Pawn vivian = FindOriginalPawn("MaidnoidOriginal_Steelvivian");
            Pawn chariot = FindOriginalPawn(
                "MaidnoidOriginal_CinderChariot");
            var choices = BuildChoices("Act1", 3);

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "orbitalReturn.act1",
                    vivian?.def?.defName,
                    "MaidnoidAdventures_Return_Act1_Title".Translate(),
                    "MaidnoidAdventures_Return_Act1_Intro".Translate(),
                    PortraitPath(vivian),
                    choices,
                    StartOrbitalReturnPreparation,
                    secondaryPortraitPath: PortraitPath(chariot)));
        }

        private void ShowOrbitalReturnActTwo()
        {
            if (orbitalReturnPhase
                != MaidnoidOrbitalReturnPhase.ReadyForRollCall)
            {
                return;
            }

            Pawn marina = FindOriginalPawn(
                "MaidnoidOriginal_Stormmarina");
            Pawn phantom = FindOriginalPawn(
                "MaidnoidOriginal_Phantomsail");
            string props = BuildDeparturePropsText();
            string intro = "MaidnoidAdventures_Return_Act2_Intro".Translate();
            if (!props.NullOrEmpty())
            {
                intro += "\n\n" + props;
            }

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "orbitalReturn.act2",
                    marina?.def?.defName,
                    "MaidnoidAdventures_Return_Act2_Title".Translate(),
                    intro,
                    PortraitPath(marina),
                    BuildChoices("Act2", 3),
                    delegate(int choice)
                    {
                        orbitalReturnRollCallChoice = choice;
                        orbitalReturnPhase =
                            MaidnoidOrbitalReturnPhase.ReadyForFinal;
                        QueueOrbitalReturnDialogue(
                            ShowOrbitalReturnActThree);
                    },
                    secondaryPortraitPath: PortraitPath(phantom)));
        }

        private void ShowOrbitalReturnActThree()
        {
            if (orbitalReturnPhase
                != MaidnoidOrbitalReturnPhase.ReadyForFinal)
            {
                return;
            }

            Pawn sortie = FindOriginalPawn(
                "MaidnoidOriginal_SortieLion");
            Pawn azur = FindOriginalPawn(
                "MaidnoidOriginal_Azurtrail");
            Pawn chariot = FindOriginalPawn(
                "MaidnoidOriginal_CinderChariot");
            Pawn shepherdi = FindOriginalPawn(
                "MaidnoidOriginal_Shepherdi");
            Pawn marina = FindOriginalPawn(
                "MaidnoidOriginal_Stormmarina");

            List<MaidnoidDialogueChoice> choices =
                BuildChoices("Act3", 3).ToList();
            Pawn[] replyPawns = { chariot, shepherdi, marina };
            for (int index = 0; index < choices.Count; index++)
            {
                MaidnoidDialogueChoice source = choices[index];
                choices[index] = new MaidnoidDialogueChoice(
                    source.Label,
                    source.Reply,
                    source.Tone,
                    replyPortraitPath: PortraitPath(replyPawns[index]));
            }

            string intro =
                "MaidnoidAdventures_Return_Act3_Intro".Translate();
            if (BuildEndingExclusiveVowLines().Count > 0)
            {
                intro += "\n\n"
                    + "MaidnoidAdventures_Return_Act3_ExclusiveHome"
                        .Translate();
            }

            Find.WindowStack.Add(
                new Dialog_MaidnoidChoiceDialogue(
                    "orbitalReturn.act3",
                    sortie?.def?.defName,
                    "MaidnoidAdventures_Return_Act3_Title".Translate(),
                    intro,
                    PortraitPath(sortie),
                    choices,
                    CompleteOrbitalReturn,
                    secondaryPortraitPath: PortraitPath(azur)));
        }

        private void CompleteOrbitalReturn(int choice)
        {
            if (orbitalReturnPhase
                    != MaidnoidOrbitalReturnPhase.ReadyForFinal
                || !EvaluateOrbitalReturn().Ready)
            {
                ResetOrbitalReturn();
                Find.LetterStack.ReceiveLetter(
                    "MaidnoidAdventures_Return_InterruptedTitle".Translate(),
                    "MaidnoidAdventures_Return_InterruptedText".Translate(),
                    LetterDefOf.NegativeEvent);
                return;
            }

            orbitalReturnFinalChoice = choice;

            // 이 시점의 저장에는 ReadyForFinal이 남는다. 다시 불러오면
            // 마지막 장면부터 재개되므로 출항 뒤 지상에 남은 상태가 되지 않는다.
            Current.Game?.autosaver?.DoAutosave();

            orbitalReturnPhase = MaidnoidOrbitalReturnPhase.Completed;
            SongDef endingSong = DefDatabase<SongDef>.GetNamedSilentFail(
                "MaidnoidAdventures_Music_OriginalEnding");
            GameVictoryUtility.ShowCredits(
                BuildOrbitalReturnCredits(),
                endingSong,
                true,
                0f);
        }

        private string BuildOrbitalReturnCredits()
        {
            var builder = new StringBuilder();
            builder.AppendLine(
                "MaidnoidAdventures_Return_Credits_Intro".Translate());
            builder.AppendLine();
            builder.AppendLine(
                "MaidnoidAdventures_Return_Credits_Originals".Translate());
            for (int index = 0;
                index < endingOriginalLineageDefNames.Count;
                index++)
            {
                string defName = endingOriginalLineageDefNames[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName == defName);
                builder.AppendLine("   " + (
                    record?.Pawn?.LabelShortCap
                    ?? record?.LastKnownLabel
                    ?? defName));
            }

            List<Pawn> colonists = PawnsFinder
                .AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists
                .OrderBy(pawn => pawn.LabelShortCap)
                .ToList();
            builder.AppendLine();
            builder.AppendLine(
                "MaidnoidAdventures_Return_Credits_Colonists".Translate());
            for (int index = 0; index < colonists.Count; index++)
            {
                builder.AppendLine("   " + colonists[index].LabelShortCap);
            }

            List<MaidnoidSideStoryDef> stories = DefDatabase<
                    MaidnoidSideStoryDef>
                .AllDefsListForReading
                .Where(story => HasCompletedSideStory(story))
                .OrderBy(story => story.index)
                .ThenBy(story => story.defName, StringComparer.Ordinal)
                .ToList();
            builder.AppendLine();
            builder.AppendLine(
                "MaidnoidAdventures_Return_Credits_Stories".Translate());
            for (int index = 0; index < stories.Count; index++)
            {
                builder.AppendLine("   " + stories[index].LabelCap);
            }

            List<string> vowLines = BuildEndingExclusiveVowLines();
            if (vowLines.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine(
                    "MaidnoidAdventures_Return_Credits_Vows".Translate());
                for (int index = 0; index < vowLines.Count; index++)
                {
                    builder.AppendLine("   " + vowLines[index]);
                }
            }

            string inMemory = GameVictoryUtility.InMemoryOfSection();
            if (!inMemory.NullOrEmpty())
            {
                builder.AppendLine();
                builder.Append(inMemory);
            }

            return builder.ToString();
        }

        private List<string> BuildEndingExclusiveVowLines()
        {
            var lines = new List<string>();
            for (int index = 0;
                index < endingOriginalLineageDefNames.Count;
                index++)
            {
                string defName = endingOriginalLineageDefNames[index];
                MaidnoidOriginalRecord record = originalRecords.Find(
                    candidate => candidate?.Lineage?.defName == defName);
                if (!IsActiveEndingOriginal(record)
                    || !MaidnoidAffinityProfiles.TryGet(
                        record.Pawn,
                        out MaidnoidAffinityProfile profile))
                {
                    continue;
                }

                MaidnoidExclusiveBondRecord bond =
                    MaidnoidAffinityUtility.Progress
                        ?.GetExclusiveBond(profile);
                if (bond == null)
                {
                    continue;
                }

                lines.Add(
                    "MaidnoidAdventures_Return_Credits_VowLine"
                        .Translate(
                            record.Pawn.LabelShortCap,
                            bond.ColonistLabel.NullOrEmpty()
                                ? "MaidnoidAdventures_Exclusive_Unknown"
                                    .Translate()
                                : bond.ColonistLabel));
            }

            return lines;
        }

        private string BuildDeparturePropsText()
        {
            var props = new List<string>();
            AddStoryProp(
                props,
                "MaidnoidAdventures_SideStory_TeaParty",
                "MaidnoidAdventures_Return_Act2_Prop_TeaParty");
            AddStoryProp(
                props,
                "MaidnoidAdventures_SideStory_GracePast",
                "MaidnoidAdventures_Return_Act2_Prop_Ridge");
            AddStoryProp(
                props,
                "MaidnoidAdventures_SideStory_MarinaFleet",
                "MaidnoidAdventures_Return_Act2_Prop_Fleet");
            return string.Join("\n", props);
        }

        private void AddStoryProp(
            List<string> props,
            string storyDefName,
            string textKey)
        {
            MaidnoidSideStoryDef story = DefDatabase<MaidnoidSideStoryDef>
                .GetNamedSilentFail(storyDefName);
            if (story != null && HasCompletedSideStory(story))
            {
                props.Add(textKey.Translate());
            }
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices(
            string act,
            int count)
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 1; index <= count; index++)
            {
                choices.Add(new MaidnoidDialogueChoice(
                    ("MaidnoidAdventures_Return_"
                        + act
                        + "_Choice"
                        + index).Translate(),
                    ("MaidnoidAdventures_Return_"
                        + act
                        + "_Reply"
                        + index).Translate(),
                    index == 1
                        ? MaidnoidDialogueTone.Warm
                        : index == 2
                            ? MaidnoidDialogueTone.Direct
                            : MaidnoidDialogueTone.Playful));
            }

            return choices;
        }

        private Pawn FindOriginalPawn(string lineageDefName)
        {
            return originalRecords.Find(
                record => record?.Lineage?.defName == lineageDefName
                    && IsActiveEndingOriginal(record))?.Pawn;
        }

        private static string PortraitPath(Pawn pawn)
        {
            return MaidnoidAffinityProfiles.TryGet(
                    pawn,
                    out MaidnoidAffinityProfile profile)
                ? profile.PortraitPath
                : null;
        }

        private static bool IsActiveEndingOriginal(
            MaidnoidOriginalRecord record)
        {
            return record?.Pawn != null
                && record.State == MaidnoidOriginalState.Active
                && !record.Pawn.Dead
                && record.Pawn.Faction == Faction.OfPlayer;
        }

        private void ResetOrbitalReturn()
        {
            orbitalReturnPhase = MaidnoidOrbitalReturnPhase.None;
            orbitalReturnDepartureTick = -1;
            orbitalReturnFirstChoice = -1;
            orbitalReturnRollCallChoice = -1;
            orbitalReturnFinalChoice = -1;
            orbitalReturnDialogueQueued = false;
        }
    }

    internal sealed class Dialog_MaidnoidOrbitalReturnStatus : Window
    {
        private readonly MaidnoidCampaignWorldComponent progress;
        private Vector2 scrollPosition;

        public override Vector2 InitialSize => new Vector2(760f, 650f);

        public Dialog_MaidnoidOrbitalReturnStatus(
            MaidnoidCampaignWorldComponent progress)
        {
            this.progress = progress;
            doCloseX = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 36f),
                "MaidnoidAdventures_Return_Status_Title".Translate());

            MaidnoidOrbitalReturnReport report =
                progress.EvaluateOrbitalReturn();
            string body = report.ToDisplayString();
            if (progress.OrbitalReturnPhase
                == MaidnoidOrbitalReturnPhase.Preparing)
            {
                body += "\n"
                    + "MaidnoidAdventures_Return_Status_Preparing".Translate(
                        progress.OrbitalReturnTicksRemaining
                            .ToStringTicksToPeriod());
            }

            Rect bodyRect = new Rect(
                inRect.x,
                inRect.y + 46f,
                inRect.width,
                inRect.height - 116f);
            Widgets.DrawMenuSection(bodyRect);
            Rect inner = bodyRect.ContractedBy(14f);
            float viewWidth = Math.Max(1f, inner.width - 18f);
            float viewHeight = Math.Max(
                inner.height,
                Text.CalcHeight(body, viewWidth) + 8f);
            Rect viewRect = new Rect(0f, 0f, viewWidth, viewHeight);
            Widgets.BeginScrollView(inner, ref scrollPosition, viewRect);
            Text.Font = GameFont.Small;
            Widgets.Label(viewRect, body);
            Widgets.EndScrollView();

            Rect actionRect = new Rect(
                inRect.x,
                inRect.yMax - 54f,
                260f,
                46f);
            MaidnoidOrbitalReturnPhase phase =
                progress.OrbitalReturnPhase;
            if (phase == MaidnoidOrbitalReturnPhase.Preparing)
            {
                if (Widgets.ButtonText(
                    actionRect,
                    "MaidnoidAdventures_Return_Cancel".Translate()))
                {
                    progress.CancelOrbitalReturn();
                    Close(false);
                }
            }
            else
            {
                string actionKey = phase
                    == MaidnoidOrbitalReturnPhase.ReadyForRollCall
                    ? "MaidnoidAdventures_Return_ContinueRollCall"
                    : phase == MaidnoidOrbitalReturnPhase.ReadyForFinal
                        ? "MaidnoidAdventures_Return_ContinueFinal"
                        : "MaidnoidAdventures_Return_Begin";
                bool enabled = report.Ready
                    && phase != MaidnoidOrbitalReturnPhase.Completed;
                if (Widgets.ButtonText(
                    actionRect,
                    actionKey.Translate(),
                    active: enabled))
                {
                    Close(false);
                    if (phase == MaidnoidOrbitalReturnPhase.ReadyForRollCall)
                    {
                        progress.QueueOrbitalReturnDialogueForStatus(false);
                    }
                    else if (phase
                        == MaidnoidOrbitalReturnPhase.ReadyForFinal)
                    {
                        progress.QueueOrbitalReturnDialogueForStatus(true);
                    }
                    else
                    {
                        progress.BeginOrbitalReturn();
                    }
                }
            }

            Rect closeRect = new Rect(
                inRect.xMax - 220f,
                inRect.yMax - 54f,
                220f,
                46f);
            if (Widgets.ButtonText(closeRect, "CloseButton".Translate()))
            {
                Close(false);
            }
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent
    {
        internal void QueueOrbitalReturnDialogueForStatus(bool final)
        {
            QueueOrbitalReturnDialogue(
                final ? ShowOrbitalReturnActThree : ShowOrbitalReturnActTwo);
        }
    }

    internal static class MaidnoidOrbitalReturnGizmoPatch
    {
        private const int ReturnGizmoGroupKey = 9137041;

        public static void TryInstall(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(ThingWithComps),
                nameof(ThingWithComps.GetGizmos));
            MethodInfo postfix = AccessTools.Method(
                typeof(MaidnoidOrbitalReturnGizmoPatch),
                nameof(GetGizmosPostfix));
            if (target == null || postfix == null)
            {
                throw new MissingMethodException(
                    "Comms-console gizmo hook was not found.");
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
        }

        public static IEnumerable<Gizmo> GetGizmosPostfix(
            IEnumerable<Gizmo> values,
            ThingWithComps __instance)
        {
            if (values != null)
            {
                foreach (Gizmo value in values)
                {
                    yield return value;
                }
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (__instance?.def?.defName != "CommsConsole"
                || __instance.Faction != Faction.OfPlayer
                || progress?.CanShowOrbitalReturnCommand != true)
            {
                yield break;
            }

            CompPowerTrader power = __instance.TryGetComp<CompPowerTrader>();
            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_Return_Command".Translate(),
                defaultDesc =
                    "MaidnoidAdventures_Return_CommandDesc".Translate(),
                icon = TexButton.Info,
                groupKey = ReturnGizmoGroupKey,
                action = progress.OpenOrbitalReturnStatus
            };
            if (power != null && !power.PowerOn)
            {
                command.Disable("CannotUseNoPower".Translate());
            }

            yield return command;
        }
    }
}
