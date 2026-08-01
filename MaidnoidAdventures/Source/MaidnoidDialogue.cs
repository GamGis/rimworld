using System;
using System.Collections.Generic;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    public enum MaidnoidDialogueTone
    {
        Neutral = 0,
        Warm = 1,
        Direct = 2,
        Playful = 3
    }

    public enum MaidnoidPortraitPresentation
    {
        Normal = 0,
        Encountered = 1,
        Silhouette = 2
    }

    public sealed class MaidnoidDialogueMemory : IExposable
    {
        public string SceneId;
        public string SpeakerDefName;
        public int ChoiceIndex;
        public MaidnoidDialogueTone Tone;
        public int Tick;

        public MaidnoidDialogueMemory()
        {
        }

        public MaidnoidDialogueMemory(
            string sceneId,
            string speakerDefName,
            int choiceIndex,
            MaidnoidDialogueTone tone,
            int tick)
        {
            SceneId = sceneId;
            SpeakerDefName = speakerDefName;
            ChoiceIndex = choiceIndex;
            Tone = tone;
            Tick = tick;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref SceneId, "sceneId");
            Scribe_Values.Look(ref SpeakerDefName, "speakerDefName");
            Scribe_Values.Look(ref ChoiceIndex, "choiceIndex", -1);
            Scribe_Values.Look(
                ref Tone,
                "tone",
                MaidnoidDialogueTone.Neutral);
            Scribe_Values.Look(ref Tick, "tick", 0);
        }
    }

    public sealed class MaidnoidDialogueMemoryWorldComponent : WorldComponent
    {
        private List<MaidnoidDialogueMemory> memories =
            new List<MaidnoidDialogueMemory>();

        public IReadOnlyList<MaidnoidDialogueMemory> Memories => memories;

        public MaidnoidDialogueMemoryWorldComponent(World world) : base(world)
        {
        }

        public void Record(
            string sceneId,
            string speakerDefName,
            int choiceIndex,
            MaidnoidDialogueTone tone)
        {
            if (sceneId.NullOrEmpty() || choiceIndex < 0)
            {
                return;
            }

            int tick = Find.TickManager?.TicksGame ?? 0;
            MaidnoidDialogueMemory existing = memories.Find(
                memory => memory?.SceneId == sceneId);
            if (existing == null)
            {
                memories.Add(
                    new MaidnoidDialogueMemory(
                        sceneId,
                        speakerDefName,
                        choiceIndex,
                        tone,
                        tick));
                return;
            }

            existing.SpeakerDefName = speakerDefName;
            existing.ChoiceIndex = choiceIndex;
            existing.Tone = tone;
            existing.Tick = tick;
        }

        public bool TryGet(
            string sceneId,
            out MaidnoidDialogueMemory memory)
        {
            memory = memories.Find(item => item?.SceneId == sceneId);
            return memory != null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(
                ref memories,
                "maidnoidDialogueMemories",
                LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                memories ??= new List<MaidnoidDialogueMemory>();
                memories.RemoveAll(
                    memory => memory == null
                        || memory.SceneId.NullOrEmpty()
                        || memory.ChoiceIndex < 0);
            }
        }
    }

    internal static class MaidnoidDialogueMemoryUtility
    {
        public static MaidnoidDialogueMemoryWorldComponent Progress =>
            Find.World?.GetComponent<
                MaidnoidDialogueMemoryWorldComponent>();

        public static void Record(
            string sceneId,
            string speakerDefName,
            int choiceIndex,
            MaidnoidDialogueTone tone)
        {
            Progress?.Record(
                sceneId,
                speakerDefName,
                choiceIndex,
                tone);
        }
    }

    internal sealed class MaidnoidDialogueChoice
    {
        public readonly string Label;
        public readonly string Reply;
        public readonly MaidnoidDialogueTone Tone;
        public readonly bool Enabled;
        public readonly string DisabledReason;
        public readonly string ReplyPortraitPath;
        public readonly string ReplySecondaryPortraitPath;
        public readonly MaidnoidPortraitPresentation
            ReplyPortraitPresentation;
        public readonly MaidnoidPortraitPresentation
            ReplySecondaryPortraitPresentation;

        public MaidnoidDialogueChoice(
            string label,
            string reply,
            MaidnoidDialogueTone tone,
            bool enabled = true,
            string disabledReason = null,
            string replyPortraitPath = null,
            string replySecondaryPortraitPath = null,
            MaidnoidPortraitPresentation replyPortraitPresentation =
                MaidnoidPortraitPresentation.Normal,
            MaidnoidPortraitPresentation replySecondaryPortraitPresentation =
                MaidnoidPortraitPresentation.Normal)
        {
            Label = label ?? string.Empty;
            Reply = reply ?? string.Empty;
            Tone = tone;
            Enabled = enabled;
            DisabledReason = disabledReason ?? string.Empty;
            ReplyPortraitPath = replyPortraitPath;
            ReplySecondaryPortraitPath = replySecondaryPortraitPath;
            ReplyPortraitPresentation = replyPortraitPresentation;
            ReplySecondaryPortraitPresentation =
                replySecondaryPortraitPresentation;
        }
    }

    internal class Dialog_MaidnoidChoiceDialogue : Window
    {
        private const float PortraitWidth = 250f;
        private const float ChoiceHeight = 46f;
        private const float ChoiceGap = 8f;

        private readonly string sceneId;
        private readonly string speakerDefName;
        private readonly string title;
        private readonly string intro;
        private readonly string portraitPath;
        private readonly string secondaryPortraitPath;
        private readonly string replyPortraitPath;
        private readonly string replySecondaryPortraitPath;
        private readonly MaidnoidPortraitPresentation portraitPresentation;
        private readonly MaidnoidPortraitPresentation
            secondaryPortraitPresentation;
        private readonly MaidnoidPortraitPresentation
            replyPortraitPresentation;
        private readonly MaidnoidPortraitPresentation
            replySecondaryPortraitPresentation;
        private readonly IReadOnlyList<MaidnoidDialogueChoice> choices;
        private readonly Action<int> onAccepted;
        private readonly string continueLabel;

        private int selectedResponse = -1;
        private Vector2 scrollPosition;
        private Texture2D portrait;
        private Texture2D secondaryPortrait;
        private string loadedPortraitPath;
        private string loadedSecondaryPortraitPath;

        public override Vector2 InitialSize => new Vector2(900f, 680f);

        public override void PreOpen()
        {
            base.PreOpen();
            MaidnoidCodexUtility.Discover(speakerDefName);
        }

        public Dialog_MaidnoidChoiceDialogue(
            string sceneId,
            string speakerDefName,
            string title,
            string intro,
            string portraitPath,
            IReadOnlyList<MaidnoidDialogueChoice> choices,
            Action<int> onAccepted,
            string continueLabel = null,
            string replyPortraitPath = null,
            string secondaryPortraitPath = null,
            string replySecondaryPortraitPath = null,
            MaidnoidPortraitPresentation portraitPresentation =
                MaidnoidPortraitPresentation.Normal,
            MaidnoidPortraitPresentation secondaryPortraitPresentation =
                MaidnoidPortraitPresentation.Normal,
            MaidnoidPortraitPresentation replyPortraitPresentation =
                MaidnoidPortraitPresentation.Normal,
            MaidnoidPortraitPresentation replySecondaryPortraitPresentation =
                MaidnoidPortraitPresentation.Normal)
        {
            this.sceneId = sceneId;
            this.speakerDefName = speakerDefName;
            this.title = title ?? string.Empty;
            this.intro = intro ?? string.Empty;
            this.portraitPath = portraitPath;
            this.secondaryPortraitPath = secondaryPortraitPath;
            this.replyPortraitPath = replyPortraitPath;
            this.replySecondaryPortraitPath = replySecondaryPortraitPath;
            this.portraitPresentation = portraitPresentation;
            this.secondaryPortraitPresentation =
                secondaryPortraitPresentation;
            this.replyPortraitPresentation = replyPortraitPresentation;
            this.replySecondaryPortraitPresentation =
                replySecondaryPortraitPresentation;
            this.choices = choices
                ?? Array.Empty<MaidnoidDialogueChoice>();
            this.onAccepted = onAccepted;
            this.continueLabel = continueLabel
                ?? "MaidnoidAdventures_Dialogue_Continue".Translate();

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
                new Rect(inRect.x, inRect.y, inRect.width, 36f),
                title);

            Rect portraitRect = new Rect(
                inRect.x,
                inRect.y + 50f,
                PortraitWidth,
                inRect.height - 54f);
            Widgets.DrawMenuSection(portraitRect);
            string choicePortraitPath = selectedResponse >= 0
                ? choices[selectedResponse].ReplyPortraitPath
                : null;
            string choiceSecondaryPortraitPath = selectedResponse >= 0
                ? choices[selectedResponse].ReplySecondaryPortraitPath
                : null;
            bool choiceOverridesPortrait = selectedResponse >= 0
                && (!choicePortraitPath.NullOrEmpty()
                    || !choiceSecondaryPortraitPath.NullOrEmpty());
            string activePortraitPath = selectedResponse < 0
                ? portraitPath
                : !choicePortraitPath.NullOrEmpty()
                    ? choicePortraitPath
                    : !replyPortraitPath.NullOrEmpty()
                        ? replyPortraitPath
                        : portraitPath;
            string activeSecondaryPortraitPath = selectedResponse < 0
                ? secondaryPortraitPath
                : choiceOverridesPortrait
                    ? choiceSecondaryPortraitPath
                    : !replySecondaryPortraitPath.NullOrEmpty()
                        ? replySecondaryPortraitPath
                        : !replyPortraitPath.NullOrEmpty()
                            ? null
                            : secondaryPortraitPath;
            MaidnoidPortraitPresentation activePortraitPresentation =
                selectedResponse < 0
                    ? portraitPresentation
                    : !choicePortraitPath.NullOrEmpty()
                        ? choices[selectedResponse]
                            .ReplyPortraitPresentation
                        : !replyPortraitPath.NullOrEmpty()
                            ? replyPortraitPresentation
                            : portraitPresentation;
            MaidnoidPortraitPresentation
                activeSecondaryPortraitPresentation = selectedResponse < 0
                    ? secondaryPortraitPresentation
                    : choiceOverridesPortrait
                        ? choices[selectedResponse]
                            .ReplySecondaryPortraitPresentation
                        : !replySecondaryPortraitPath.NullOrEmpty()
                            ? replySecondaryPortraitPresentation
                            : !replyPortraitPath.NullOrEmpty()
                                ? MaidnoidPortraitPresentation.Normal
                                : secondaryPortraitPresentation;
            if (loadedPortraitPath != activePortraitPath)
            {
                loadedPortraitPath = activePortraitPath;
                portrait = activePortraitPath.NullOrEmpty()
                    ? null
                    : ContentFinder<Texture2D>.Get(
                        activePortraitPath,
                        false);
            }

            if (loadedSecondaryPortraitPath
                != activeSecondaryPortraitPath)
            {
                loadedSecondaryPortraitPath =
                    activeSecondaryPortraitPath;
                secondaryPortrait = activeSecondaryPortraitPath.NullOrEmpty()
                    ? null
                    : ContentFinder<Texture2D>.Get(
                        activeSecondaryPortraitPath,
                        false);
            }

            Rect portraitArea = portraitRect.ContractedBy(18f);
            if (portrait != null && secondaryPortrait != null)
            {
                const float portraitGap = 4f;
                float width = (portraitArea.width - portraitGap) * 0.5f;
                DrawPortrait(
                    new Rect(
                        portraitArea.x,
                        portraitArea.y,
                        width,
                        portraitArea.height),
                    portrait,
                    activePortraitPresentation);
                DrawPortrait(
                    new Rect(
                        portraitArea.x + width + portraitGap,
                        portraitArea.y,
                        width,
                        portraitArea.height),
                    secondaryPortrait,
                    activeSecondaryPortraitPresentation);
            }
            else if (portrait != null)
            {
                DrawPortrait(
                    portraitArea,
                    portrait,
                    activePortraitPresentation);
            }
            else if (secondaryPortrait != null)
            {
                DrawPortrait(
                    portraitArea,
                    secondaryPortrait,
                    activeSecondaryPortraitPresentation);
            }

            Rect contentRect = new Rect(
                portraitRect.xMax + 18f,
                portraitRect.y,
                inRect.xMax - portraitRect.xMax - 18f,
                portraitRect.height);
            Widgets.DrawMenuSection(contentRect);
            Rect inner = contentRect.ContractedBy(18f);

            float footerHeight = selectedResponse < 0
                ? choices.Count * (ChoiceHeight + ChoiceGap) - ChoiceGap
                : 46f;
            footerHeight = Mathf.Max(footerHeight, 46f);
            Rect bodyRect = new Rect(
                inner.x,
                inner.y,
                inner.width,
                Mathf.Max(80f, inner.height - footerHeight - 18f));
            DrawScrollableBody(bodyRect);

            Rect footerRect = new Rect(
                inner.x,
                bodyRect.yMax + 14f,
                inner.width,
                inner.yMax - bodyRect.yMax - 14f);
            if (selectedResponse < 0)
            {
                DrawResponseButtons(footerRect);
            }
            else
            {
                DrawContinueButton(footerRect);
            }
        }

        internal static void DrawPortrait(
            Rect rect,
            Texture texture,
            MaidnoidPortraitPresentation presentation)
        {
            Color previous = GUI.color;
            switch (presentation)
            {
                case MaidnoidPortraitPresentation.Silhouette:
                    GUI.color = new Color(0.04f, 0.04f, 0.04f, 1f);
                    break;
                case MaidnoidPortraitPresentation.Encountered:
                    GUI.color = new Color(0.36f, 0.36f, 0.36f, 1f);
                    break;
                default:
                    GUI.color = Color.white;
                    break;
            }

            GUI.DrawTexture(
                rect,
                texture,
                ScaleMode.ScaleToFit,
                true);
            GUI.color = previous;
        }

        private void DrawScrollableBody(Rect rect)
        {
            Text.Font = GameFont.Small;
            string body = selectedResponse < 0
                ? intro
                : choices[selectedResponse].Reply;
            float viewWidth = Mathf.Max(1f, rect.width - 18f);
            float viewHeight = Mathf.Max(
                rect.height,
                Text.CalcHeight(body, viewWidth) + 8f);
            Rect viewRect = new Rect(0f, 0f, viewWidth, viewHeight);

            Widgets.BeginScrollView(rect, ref scrollPosition, viewRect);
            Widgets.Label(
                new Rect(0f, 0f, viewWidth, viewHeight),
                body);
            Widgets.EndScrollView();
        }

        private void DrawResponseButtons(Rect rect)
        {
            for (int index = 0; index < choices.Count; index++)
            {
                Rect buttonRect = new Rect(
                    rect.x,
                    rect.y + index * (ChoiceHeight + ChoiceGap),
                    rect.width,
                    ChoiceHeight);
                MaidnoidDialogueChoice choice = choices[index];
                if (!choice.Enabled
                    && !choice.DisabledReason.NullOrEmpty())
                {
                    TooltipHandler.TipRegion(
                        buttonRect,
                        choice.DisabledReason);
                }

                if (Widgets.ButtonText(
                    buttonRect,
                    choice.Label,
                    active: choice.Enabled))
                {
                    selectedResponse = index;
                    scrollPosition = Vector2.zero;
                }
            }
        }

        private void DrawContinueButton(Rect rect)
        {
            Rect acceptRect = new Rect(
                rect.xMax - 220f,
                rect.yMax - 44f,
                220f,
                42f);
            if (!Widgets.ButtonText(acceptRect, continueLabel))
            {
                return;
            }

            int response = selectedResponse;
            MaidnoidDialogueChoice choice = choices[response];
            MaidnoidDialogueMemoryUtility.Record(
                sceneId,
                speakerDefName,
                response,
                choice.Tone);
            Close(false);
            onAccepted?.Invoke(response);
        }
    }
}
