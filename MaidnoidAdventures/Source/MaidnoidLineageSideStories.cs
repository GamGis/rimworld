using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MaidnoidAdventures
{
    public abstract class SoloMaidnoidSideStoryWorker
        : MaidnoidSideStoryWorker
    {
        private static readonly MaidnoidDialogueTone[] Tones =
        {
            MaidnoidDialogueTone.Warm,
            MaidnoidDialogueTone.Direct,
            MaidnoidDialogueTone.Playful
        };

        protected abstract string PawnDefName { get; }
        protected abstract string PortraitPath { get; }
        protected abstract string DialogueKeyPrefix { get; }
        protected abstract string DialogueIdPrefix { get; }
        protected virtual string FixedDisplayNameKey => null;

        public override void Start(
            MaidnoidSideStoryDef story,
            Pawn primary,
            IReadOnlyList<Pawn> participants)
        {
            if (story == null
                || primary?.def?.defName != PawnDefName
                || Find.WindowStack == null)
            {
                return;
            }

            int scene = MaidnoidCampaignUtility.Progress
                ?.NextSideStoryScene(story) ?? 1;
            ShowScene(
                story,
                ResolveDisplayName(primary),
                participants,
                scene,
                replay: false);
        }

        public override bool SupportsReplay => true;

        public override void Replay(MaidnoidSideStoryDef story)
        {
            if (story == null || Find.WindowStack == null)
            {
                return;
            }

            string label = ResolveDisplayName(null);
            var options = new List<FloatMenuOption>();
            for (int scene = 1; scene <= 3; scene++)
            {
                int capturedScene = scene;
                string prefix = DialogueKeyPrefix + capturedScene;
                options.Add(
                    new FloatMenuOption(
                        (prefix + "_Title").Translate(label),
                        delegate
                        {
                            ShowScene(
                                story,
                                label,
                                null,
                                capturedScene,
                                replay: true);
                        }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private string ResolveDisplayName(Pawn pawn)
        {
            if (!FixedDisplayNameKey.NullOrEmpty())
            {
                return FixedDisplayNameKey.Translate();
            }

            return pawn?.LabelShortCap ?? ResolveLabel(PawnDefName);
        }

        private void ShowScene(
            MaidnoidSideStoryDef story,
            string label,
            IReadOnlyList<Pawn> participants,
            int scene,
            bool replay)
        {
            string prefix = DialogueKeyPrefix + scene;
            Find.WindowStack.Add(
                new Dialog_MaidnoidSideStoryDialogue(
                    DialogueIdPrefix + scene,
                    PawnDefName,
                    (prefix + "_Title").Translate(label),
                    (prefix + "_Intro").Translate(label),
                    label,
                    PortraitPath,
                    BuildChoices(prefix, label),
                    delegate
                    {
                        if (replay)
                        {
                            return;
                        }

                        if (scene < 3)
                        {
                            MaidnoidCampaignUtility.Progress
                                ?.TryAdvanceSideStoryScene(
                                    story,
                                    scene,
                                    participants);
                        }
                        else
                        {
                            MaidnoidSideStoryUtility.TryComplete(
                                story,
                                participants);
                        }
                    }));
        }

        private static IReadOnlyList<MaidnoidDialogueChoice> BuildChoices(
            string prefix,
            string label)
        {
            var choices = new List<MaidnoidDialogueChoice>();
            for (int index = 0; index < Tones.Length; index++)
            {
                int number = index + 1;
                choices.Add(
                    new MaidnoidDialogueChoice(
                        (prefix + "_Choice" + number).Translate(label),
                        (prefix + "_Reply" + number).Translate(label),
                        Tones[index]));
            }

            return choices;
        }
    }

    public sealed class MayumiHarvesterSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Mayumi";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Mayumi/Mayumi_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_MayumiHarvester_S";
        protected override string DialogueIdPrefix =>
            "side.mayumi_harvester.";
    }

    public sealed class SweepyStrixSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Sweepy";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Sweepy/Sweepy_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_SweepyStrix_S";
        protected override string DialogueIdPrefix =>
            "side.sweepy_strix.";
    }

    public sealed class ConstiSistiSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Consti";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Consti/Consti_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_ConstiSisti_S";
        protected override string DialogueIdPrefix =>
            "side.consti_sisti.";
    }

    public sealed class SistiMistiSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Sisti";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Sisti/Sisti_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_SistiMisti_S";
        protected override string DialogueIdPrefix =>
            "side.sisti_misti.";
    }

    public sealed class StrixPorterlineSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Strix";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Strix/Strix_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_StrixPorterline_S";
        protected override string DialogueIdPrefix =>
            "side.strix_porterline.";
    }

    public sealed class NilokesisSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Nilokesis";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Nilokesis/Nilokesis_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_Nilokesis_S";
        protected override string DialogueIdPrefix =>
            "side.nilokesis.";
    }

    public sealed class TechReginaPastSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_TechRegina";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/TechRegina/TechRegina_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_TechReginaPast_S";
        protected override string DialogueIdPrefix =>
            "side.techregina_past.";
        protected override string FixedDisplayNameKey =>
            "MaidnoidAdventures_SideStory_TechReginaPast_DisplayName";
    }

    public sealed class MorganPastSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Morgan";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Morgan/Morgan_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_MorganPast_S";
        protected override string DialogueIdPrefix =>
            "side.morgan_past.";
    }

    public sealed class GracePastSideStoryWorker
        : SoloMaidnoidSideStoryWorker
    {
        protected override string PawnDefName => "Mech_Grace";
        protected override string PortraitPath =>
            "Things/Pawn/Mechanoid/Grace/Grace_south";
        protected override string DialogueKeyPrefix =>
            "MaidnoidAdventures_SideStory_GracePast_S";
        protected override string DialogueIdPrefix =>
            "side.grace_past.";
    }

    internal sealed class Dialog_MaidnoidSideStoryDialogue : Window
    {
        private const float PortraitWidth = 220f;
        private const float PanelGap = 16f;
        private const float ChoiceHeight = 46f;
        private const float ChoiceGap = 8f;

        private readonly string sceneId;
        private readonly string speakerDefName;
        private readonly string title;
        private readonly string intro;
        private readonly string leftName;
        private readonly string leftPortraitPath;
        private readonly string rightName;
        private readonly string rightPortraitPath;
        private readonly bool showControllerChoiceOnRight;
        private readonly IReadOnlyList<MaidnoidDialogueChoice> choices;
        private readonly Action<int> onAccepted;

        private int selectedResponse = -1;
        private Vector2 scrollPosition;
        private Texture2D leftPortrait;
        private Texture2D rightPortrait;

        public override Vector2 InitialSize => new Vector2(1180f, 700f);

        internal Dialog_MaidnoidSideStoryDialogue(
            string sceneId,
            string speakerDefName,
            string title,
            string intro,
            string leftName,
            string leftPortraitPath,
            IReadOnlyList<MaidnoidDialogueChoice> choices,
            Action<int> onAccepted,
            string rightName = null,
            string rightPortraitPath = null)
        {
            this.sceneId = sceneId;
            this.speakerDefName = speakerDefName;
            this.title = title ?? string.Empty;
            this.intro = intro ?? string.Empty;
            this.leftName = leftName ?? string.Empty;
            this.leftPortraitPath = leftPortraitPath;
            this.rightName = rightName ?? string.Empty;
            this.rightPortraitPath = rightPortraitPath;
            showControllerChoiceOnRight = this.rightName.NullOrEmpty()
                && this.rightPortraitPath.NullOrEmpty();
            this.choices = choices ?? Array.Empty<MaidnoidDialogueChoice>();
            this.onAccepted = onAccepted;

            forcePause = true;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;
            closeOnAccept = false;
            closeOnCancel = false;
            closeOnClickedOutside = false;
            doCloseX = false;
        }

        public override void PreOpen()
        {
            base.PreOpen();
            MaidnoidCodexUtility.Discover(speakerDefName);
            leftPortrait = leftPortraitPath.NullOrEmpty()
                ? null
                : ContentFinder<Texture2D>.Get(leftPortraitPath, false);
            rightPortrait = rightPortraitPath.NullOrEmpty()
                ? null
                : ContentFinder<Texture2D>.Get(rightPortraitPath, false);
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 36f),
                title);

            Rect stageRect = new Rect(
                inRect.x,
                inRect.y + 50f,
                inRect.width,
                inRect.height - 54f);
            bool hasRight = rightPortrait != null;
            Rect leftRect = new Rect(
                stageRect.x,
                stageRect.y,
                PortraitWidth,
                stageRect.height);
            Rect rightRect = hasRight
                ? new Rect(
                    stageRect.xMax - PortraitWidth,
                    stageRect.y,
                    PortraitWidth,
                    stageRect.height)
                : Rect.zero;
            float contentRight = hasRight
                ? rightRect.x - PanelGap
                : stageRect.xMax;
            Rect contentRect = new Rect(
                leftRect.xMax + PanelGap,
                stageRect.y,
                contentRight - leftRect.xMax - PanelGap,
                stageRect.height);

            DrawPortraitPanel(leftRect, leftName, leftPortrait);
            if (hasRight)
            {
                DrawPortraitPanel(rightRect, rightName, rightPortrait);
            }

            Widgets.DrawMenuSection(contentRect);
            Rect inner = contentRect.ContractedBy(18f);
            float footerHeight = selectedResponse < 0
                ? choices.Count * (ChoiceHeight + ChoiceGap) - ChoiceGap
                : 46f;
            footerHeight = Mathf.Max(46f, footerHeight);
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
                DrawChoices(footerRect);
            }
            else
            {
                DrawContinue(footerRect);
            }
        }

        private static void DrawPortraitPanel(
            Rect rect,
            string pawnName,
            Texture2D portrait)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(14f);
            Rect nameRect = new Rect(
                inner.x,
                inner.y,
                inner.width,
                30f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(nameRect, pawnName);
            Text.Anchor = TextAnchor.UpperLeft;
            if (portrait != null)
            {
                Dialog_MaidnoidChoiceDialogue.DrawPortrait(
                    new Rect(
                        inner.x,
                        nameRect.yMax + 8f,
                        inner.width,
                        inner.yMax - nameRect.yMax - 8f),
                    portrait,
                    MaidnoidPortraitPresentation.Normal);
            }
        }

        private void DrawScrollableBody(Rect rect)
        {
            Text.Font = GameFont.Small;
            string body = selectedResponse < 0
                ? intro
                : BuildResponseBody(choices[selectedResponse]);
            float viewWidth = Mathf.Max(1f, rect.width - 18f);
            float viewHeight = Mathf.Max(
                rect.height,
                MeasureMarkedBody(body, viewWidth) + 8f);
            Rect viewRect = new Rect(0f, 0f, viewWidth, viewHeight);
            Widgets.BeginScrollView(rect, ref scrollPosition, viewRect);
            DrawMarkedBody(body, viewWidth);
            Widgets.EndScrollView();
        }

        private string BuildResponseBody(MaidnoidDialogueChoice choice)
        {
            if (!showControllerChoiceOnRight)
            {
                return choice.Reply;
            }

            // 1인 외전에는 두 번째 초상화나 이름표가 없다. 선택 직후 통제관의
            // 실제 대사를 오른쪽에 다시 보여 주어, 이어지는 기체 대사와 화자를
            // 색이나 별도 이름표 없이도 구분할 수 있게 한다.
            return "[[R]]" + choice.Label + "\n\n" + choice.Reply;
        }

        private static float MeasureMarkedBody(string body, float width)
        {
            float total = 0f;
            string[] paragraphs = SplitParagraphs(body);
            for (int index = 0; index < paragraphs.Length; index++)
            {
                string text = StripAlignmentMarker(
                    paragraphs[index],
                    out bool alignedDialogue,
                    out _);
                float paragraphWidth = alignedDialogue
                    ? width * 0.86f
                    : width;
                total += Text.CalcHeight(text, paragraphWidth);
                if (index < paragraphs.Length - 1)
                {
                    total += 10f;
                }
            }

            return total;
        }

        private static void DrawMarkedBody(string body, float width)
        {
            float y = 0f;
            string[] paragraphs = SplitParagraphs(body);
            for (int index = 0; index < paragraphs.Length; index++)
            {
                string text = StripAlignmentMarker(
                    paragraphs[index],
                    out bool alignedDialogue,
                    out bool alignRight);
                float paragraphWidth = alignedDialogue
                    ? width * 0.86f
                    : width;
                float x = alignRight ? width - paragraphWidth : 0f;
                float height = Text.CalcHeight(text, paragraphWidth);
                Text.Anchor = alignRight
                    ? TextAnchor.UpperRight
                    : TextAnchor.UpperLeft;
                Widgets.Label(
                    new Rect(x, y, paragraphWidth, height),
                    text);
                Text.Anchor = TextAnchor.UpperLeft;
                y += height + 10f;
            }
        }

        private static string[] SplitParagraphs(string body)
        {
            return (body ?? string.Empty).Split(
                new[] { "\n\n" },
                StringSplitOptions.None);
        }

        private static string StripAlignmentMarker(
            string paragraph,
            out bool alignedDialogue,
            out bool alignRight)
        {
            const string leftMarker = "[[L]]";
            const string rightMarker = "[[R]]";
            alignedDialogue = paragraph.StartsWith(
                leftMarker,
                StringComparison.Ordinal);
            alignRight = paragraph.StartsWith(
                rightMarker,
                StringComparison.Ordinal);
            if (alignedDialogue)
            {
                return paragraph.Substring(leftMarker.Length).TrimStart();
            }

            if (alignRight)
            {
                alignedDialogue = true;
                return paragraph.Substring(rightMarker.Length).TrimStart();
            }

            return paragraph;
        }

        private void DrawChoices(Rect rect)
        {
            for (int index = 0; index < choices.Count; index++)
            {
                MaidnoidDialogueChoice choice = choices[index];
                Rect buttonRect = new Rect(
                    rect.x,
                    rect.y + index * (ChoiceHeight + ChoiceGap),
                    rect.width,
                    ChoiceHeight);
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

        private void DrawContinue(Rect rect)
        {
            Rect buttonRect = new Rect(
                rect.xMax - 220f,
                rect.yMax - 44f,
                220f,
                42f);
            if (!Widgets.ButtonText(
                    buttonRect,
                    "MaidnoidAdventures_Dialogue_Continue".Translate()))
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

    internal static class MaidnoidLineageUpgradeUtility
    {
        private sealed class MaterialTake
        {
            public Thing thing;
            public int count;
        }

        internal static Gizmo BuildCommand(
            MaidnoidSideStoryDef story,
            Pawn pawn)
        {
            if (story?.upgradeTo == null || pawn == null)
            {
                return null;
            }

            var command = new Command_Action
            {
                defaultLabel =
                    "MaidnoidAdventures_LineageUpgrade_Command".Translate(
                        story.upgradeTo.LabelCap),
                defaultDesc =
                    "MaidnoidAdventures_LineageUpgrade_Desc".Translate(
                        story.LabelCap,
                        story.upgradeTo.LabelCap),
                icon = story.upgradeTo.uiIcon ?? BaseContent.BadTex,
                iconAngle = story.upgradeTo.uiIconAngle,
                iconOffset = story.upgradeTo.uiIconOffset,
                action = delegate { ConfirmUpgrade(story, pawn); }
            };

            AcceptanceReport report = CanUpgrade(
                story,
                pawn,
                out Dictionary<ThingDef, int> requirements);
            if (requirements.Count > 0)
            {
                // 보유 재료가 하나라도 부족해 명령이 비활성화되더라도
                // 개조에 드는 전체 차액은 계속 보여 준다. 부족 사유만
                // 표시하면 이미 보유한 재료가 비용에서 빠진 것처럼 보인다.
                command.defaultDesc += "\n\n"
                    + "MaidnoidAdventures_LineageUpgrade_Materials".Translate(
                        FormatRequirements(requirements));
            }

            if (!report.Accepted)
            {
                command.Disable(
                    report.Reason.NullOrEmpty()
                        ? "MaidnoidAdventures_LineageUpgrade_Unavailable"
                            .Translate()
                        : report.Reason);
            }

            return command;
        }

        internal static AcceptanceReport CanUpgrade(
            MaidnoidSideStoryDef story,
            Pawn pawn,
            out Dictionary<ThingDef, int> requirements)
        {
            requirements = new Dictionary<ThingDef, int>();
            if (story == null
                || pawn == null
                || pawn.def != story.upgradeFrom
                || !pawn.Spawned
                || pawn.Map?.IsPlayerHome != true
                || pawn.Faction != Faction.OfPlayer
                || pawn.Dead
                || pawn.Downed
                || pawn.Drafted)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_PawnUnavailable"
                        .Translate());
            }

            if (!ResearchFinished(story.upgradeToRecipe, out string research))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_Research".Translate(
                        research));
            }

            Pawn overseer = pawn.GetOverseer();
            Pawn_MechanitorTracker tracker = overseer?.mechanitor;
            if (tracker == null)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoOverseer".Translate());
            }

            if (!overseer.Spawned
                || overseer.Map != pawn.Map
                || overseer.Dead
                || overseer.Downed
                || overseer.Drafted
                || overseer.InMentalState
                || overseer.health?.capacities?.CapableOf(
                    PawnCapacityDefOf.Manipulation) != true
                || !overseer.CanReserveAndReach(
                    pawn,
                    PathEndMode.Touch,
                    Danger.Some))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_ControllerUnavailable"
                        .Translate());
            }

            int current = Mathf.RoundToInt(
                pawn.GetStatValue(StatDefOf.BandwidthCost));
            int wanted = Mathf.RoundToInt(
                story.upgradeTo.GetStatValueAbstract(StatDefOf.BandwidthCost));
            int delta = wanted - current;
            int free = tracker.TotalBandwidth - tracker.UsedBandwidth;
            if (delta > free)
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_FormSwitch_NoBandwidth".Translate(
                        delta,
                        free));
            }

            if (!TryBuildRequirements(story, out requirements))
            {
                return new AcceptanceReport(
                    "MaidnoidAdventures_LineageUpgrade_RecipeInvalid"
                        .Translate());
            }

            foreach (KeyValuePair<ThingDef, int> requirement in requirements)
            {
                int available = CountAvailable(pawn.Map, requirement.Key);
                if (available < requirement.Value)
                {
                    return new AcceptanceReport(
                        "MaidnoidAdventures_LineageUpgrade_MissingMaterial"
                            .Translate(
                                requirement.Key.LabelCap,
                                requirement.Value,
                                available));
                }
            }

            return true;
        }

        internal static bool ResearchFinished(
            RecipeDef recipe,
            out string missing)
        {
            missing = null;
            if (recipe == null)
            {
                return false;
            }

            if (recipe.researchPrerequisite != null
                && !recipe.researchPrerequisite.IsFinished)
            {
                missing = recipe.researchPrerequisite.LabelCap;
                return false;
            }

            if (recipe.researchPrerequisites != null)
            {
                for (int index = 0;
                    index < recipe.researchPrerequisites.Count;
                    index++)
                {
                    ResearchProjectDef project =
                        recipe.researchPrerequisites[index];
                    if (project != null && !project.IsFinished)
                    {
                        missing = project.LabelCap;
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool TryBuildRequirements(
            MaidnoidSideStoryDef story,
            out Dictionary<ThingDef, int> requirements)
        {
            return TryBuildRecipeDiff(
                story.upgradeToRecipe,
                story.upgradeFromRecipe,
                out requirements);
        }

        /// <summary>
        /// Materials the upgrade adds on top of what the base unit already cost.
        /// </summary>
        ///
        /// 이미 몸이 되어 있는 재료는 다시 받지 않는다. 배양 레시피 두 개의 차액만 받는다.
        /// 줄어드는 항목(음수)은 돌려주지 않고 그냥 뺀다.
        /// 예: 아주르 -> 레이븐은 강철이 150에서 75로 줄지만 75를 반환하지는 않는다.
        internal static bool TryBuildRecipeDiff(
            RecipeDef toRecipe,
            RecipeDef fromRecipe,
            out Dictionary<ThingDef, int> requirements)
        {
            requirements = new Dictionary<ThingDef, int>();
            if (!TryReadRecipe(toRecipe, requirements, 1)
                || !TryReadRecipe(fromRecipe, requirements, -1))
            {
                requirements.Clear();
                return false;
            }

            List<ThingDef> keys = requirements.Keys.ToList();
            for (int index = 0; index < keys.Count; index++)
            {
                ThingDef def = keys[index];
                if (requirements[def] <= 0)
                {
                    requirements.Remove(def);
                }
            }

            return requirements.Count > 0;
        }

        private static bool TryReadRecipe(
            RecipeDef recipe,
            Dictionary<ThingDef, int> totals,
            int sign)
        {
            if (recipe?.ingredients.NullOrEmpty() != false)
            {
                return false;
            }

            for (int index = 0; index < recipe.ingredients.Count; index++)
            {
                IngredientCount ingredient = recipe.ingredients[index];
                List<ThingDef> allowed = ingredient?.filter?.AllowedThingDefs
                    ?.ToList();
                if (allowed == null || allowed.Count != 1)
                {
                    return false;
                }

                ThingDef def = allowed[0];
                int count = Mathf.CeilToInt(ingredient.GetBaseCount());
                totals.TryGetValue(def, out int current);
                totals[def] = current + count * sign;
            }

            return true;
        }

        internal static int CountAvailable(Map map, ThingDef def)
        {
            if (map == null || def == null)
            {
                return 0;
            }

            int total = 0;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int index = 0; index < things.Count; index++)
            {
                Thing thing = things[index];
                if (thing?.Spawned == true
                    && !thing.Destroyed
                    && !thing.IsForbidden(Faction.OfPlayer))
                {
                    total += thing.stackCount;
                }
            }

            return total;
        }

        internal static string FormatRequirements(
            Dictionary<ThingDef, int> requirements)
        {
            return requirements
                .OrderBy(pair => pair.Key.label)
                .Select(pair => pair.Key.LabelCap + " x" + pair.Value)
                .ToCommaList();
        }

        private static void ConfirmUpgrade(
            MaidnoidSideStoryDef story,
            Pawn pawn)
        {
            AcceptanceReport report = CanUpgrade(
                story,
                pawn,
                out Dictionary<ThingDef, int> requirements);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason,
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Find.WindowStack.Add(
                Dialog_MessageBox.CreateConfirmation(
                    "MaidnoidAdventures_LineageUpgrade_Confirm".Translate(
                        pawn.LabelShortCap,
                        story.upgradeTo.LabelCap,
                        FormatRequirements(requirements)),
                    delegate { StartUpgradeJob(story, pawn); },
                    destructive: false));
        }

        private static void StartUpgradeJob(
            MaidnoidSideStoryDef story,
            Pawn pawn)
        {
            AcceptanceReport report = CanUpgrade(
                story,
                pawn,
                out _);
            Pawn overseer = pawn?.GetOverseer();
            JobDef jobDef = MaidnoidAdventuresDefOf
                .MaidnoidAdventures_RefitMaidnoidLineage;
            if (!report.Accepted || overseer?.jobs == null || jobDef == null)
            {
                Messages.Message(
                    report.Accepted
                        ? "MaidnoidAdventures_LineageUpgrade_Failed"
                            .Translate()
                        : report.Reason,
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job job = JobMaker.MakeJob(jobDef, pawn);
            job.count = story.shortHash;
            job.playerForced = true;
            overseer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        internal static void ExecuteUpgrade(
            MaidnoidSideStoryDef story,
            Pawn pawn)
        {
            AcceptanceReport report = CanUpgrade(
                story,
                pawn,
                out Dictionary<ThingDef, int> requirements);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason,
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Pawn replacement = MaidnoidPawnReplacementService.Replace(
                pawn,
                story.upgradeTo,
                () => TryConsume(pawn.Map, requirements));
            if (replacement == null)
            {
                Messages.Message(
                    "MaidnoidAdventures_LineageUpgrade_Failed".Translate(),
                    pawn,
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            MaidnoidCampaignUtility.Progress?.RecordLineageUpgrade(story);
            Messages.Message(
                "MaidnoidAdventures_LineageUpgrade_Done".Translate(
                    replacement.LabelShortCap,
                    story.upgradeTo.LabelCap),
                replacement,
                MessageTypeDefOf.PositiveEvent,
                false);
        }

        internal static MaidnoidSideStoryDef StoryFromJob(Job job)
        {
            if (job == null)
            {
                return null;
            }

            List<MaidnoidSideStoryDef> stories =
                DefDatabase<MaidnoidSideStoryDef>.AllDefsListForReading;
            for (int index = 0; index < stories.Count; index++)
            {
                MaidnoidSideStoryDef story = stories[index];
                if (story?.upgradeTo != null
                    && story.shortHash == (ushort)job.count)
                {
                    return story;
                }
            }

            return null;
        }

        internal static bool TryConsume(
            Map map,
            Dictionary<ThingDef, int> requirements)
        {
            var takes = new List<MaterialTake>();
            foreach (KeyValuePair<ThingDef, int> requirement in requirements)
            {
                int remaining = requirement.Value;
                List<Thing> things = map.listerThings.ThingsOfDef(
                    requirement.Key);
                for (int index = 0;
                    index < things.Count && remaining > 0;
                    index++)
                {
                    Thing thing = things[index];
                    if (thing?.Spawned != true
                        || thing.Destroyed
                        || thing.IsForbidden(Faction.OfPlayer))
                    {
                        continue;
                    }

                    int take = Mathf.Min(remaining, thing.stackCount);
                    takes.Add(new MaterialTake { thing = thing, count = take });
                    remaining -= take;
                }

                if (remaining > 0)
                {
                    return false;
                }
            }

            for (int index = 0; index < takes.Count; index++)
            {
                MaterialTake take = takes[index];
                Thing consumed = take.thing.SplitOff(take.count);
                consumed.Destroy(DestroyMode.Vanish);
            }

            return true;
        }
    }

    public abstract class JobDriver_RefitMaidnoidBase : JobDriver
    {
        private const int RefitTicks = 1200;
        private const int RefitHoldExpiryTicks = RefitTicks + 15000;

        protected Pawn TargetMaidnoid =>
            job.GetTarget(TargetIndex.A).Pawn;

        protected abstract bool TryFinishRefit();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(
                TargetMaidnoid,
                job,
                1,
                -1,
                null,
                errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(
                () => TargetMaidnoid?.GetOverseer() != pawn
                    || TargetMaidnoid.Dead
                    || TargetMaidnoid.Downed
                    || TargetMaidnoid.Drafted);

            AddFinishAction(delegate(JobCondition _)
            {
                MaidnoidDeliveryUtility.ReleaseRecipient(
                    TargetMaidnoid,
                    pawn);
            });

            yield return MaidnoidDeliveryUtility.HoldRecipientToil(
                pawn,
                () => TargetMaidnoid,
                RefitHoldExpiryTicks,
                playerForced: true);
            yield return Toils_Goto.GotoThing(
                TargetIndex.A,
                PathEndMode.Touch);

            Toil refit = Toils_General.Wait(
                RefitTicks,
                TargetIndex.A);
            refit.WithProgressBarToilDelay(TargetIndex.A);
            refit.handlingFacing = true;
            yield return refit;

            Toil finish = ToilMaker.MakeToil("RefitMaidnoid");
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            finish.initAction = delegate
            {
                if (TargetMaidnoid == null || !TryFinishRefit())
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            yield return finish;
        }
    }

    public sealed class JobDriver_RefitMaidnoidLineage
        : JobDriver_RefitMaidnoidBase
    {
        protected override bool TryFinishRefit()
        {
            MaidnoidSideStoryDef story =
                MaidnoidLineageUpgradeUtility.StoryFromJob(job);
            if (story == null)
            {
                return false;
            }

            MaidnoidLineageUpgradeUtility.ExecuteUpgrade(
                story,
                TargetMaidnoid);
            return true;
        }
    }

    public sealed class JobDriver_RefitMaidnoidDecisive
        : JobDriver_RefitMaidnoidBase
    {
        protected override bool TryFinishRefit()
        {
            return MaidnoidFormSwitchUtility.ExecuteUpgrade(TargetMaidnoid);
        }
    }

    internal static class MaidnoidPawnReplacementService
    {
        internal static Pawn ReplaceIntegrated(
            Pawn source,
            ThingDef targetDef,
            MaidnoidOriginalLineageDef sourceLineage)
        {
            if (source?.Spawned != true
                || targetDef?.race?.IsMechanoid != true
                || source.Faction != Faction.OfPlayer
                || sourceLineage == null)
            {
                return null;
            }

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.HasActiveOriginal(source, sourceLineage) != true
                || !sourceLineage.AcceptsForm(targetDef))
            {
                return null;
            }

            PawnKindDef targetKind =
                MaidnoidFormSwitchUtility.FindKindForName(targetDef.defName);
            if (targetKind == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] No PawnKindDef produces "
                    + targetDef.defName
                    + "; integrated replacement aborted.");
                return null;
            }

            Pawn replacement = PawnGenerator.GeneratePawn(
                new PawnGenerationRequest(
                    targetKind,
                    source.Faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    colonistRelationChanceFactor: 0f));
            if (replacement == null)
            {
                return null;
            }

            Pawn overseer = source.GetOverseer();
            MechanitorControlGroup group = source.GetMechControlGroup();
            IntVec3 position = source.Position;
            Map map = source.Map;
            Rot4 rotation = source.Rotation;

            MaidnoidFormIdentity.Transfer(
                source,
                replacement,
                transferOriginal: false);
            if (!progress.TransferOriginalForIntegration(
                    source,
                    replacement,
                    sourceLineage))
            {
                replacement.Destroy(DestroyMode.Vanish);
                return null;
            }

            if (overseer != null
                && overseer.relations?.TryRemoveDirectRelation(
                    PawnRelationDefOf.Overseer,
                    source) == true)
            {
                source.OverseerSubject?.Notify_DisconnectedFromOverseer();
            }

            source.Destroy();
            GenSpawn.Spawn(replacement, position, map, rotation);
            MaidnoidRimTalkPersonaCarry.NotifyReplacementSpawned(replacement);
            if (overseer?.relations != null)
            {
                overseer.relations.AddDirectRelation(
                    PawnRelationDefOf.Overseer,
                    replacement);
            }

            group?.Assign(replacement);
            progress.NotifyOriginalResurrected(replacement);
            PlayUpgradeEffects(replacement);
            return replacement;
        }

        internal static Pawn Replace(
            Pawn pawn,
            ThingDef targetDef,
            Func<bool> beforeCommit = null,
            Action<Pawn> prepareReplacement = null)
        {
            if (pawn?.Spawned != true
                || targetDef?.race?.IsMechanoid != true)
            {
                return null;
            }

            PawnKindDef targetKind =
                MaidnoidFormSwitchUtility.FindKindForName(targetDef.defName);
            if (targetKind == null)
            {
                Log.Warning(
                    "[MaidnoidAdventures] No PawnKindDef produces "
                    + targetDef.defName
                    + "; pawn replacement aborted.");
                return null;
            }

            Pawn replacement = PawnGenerator.GeneratePawn(
                new PawnGenerationRequest(
                    targetKind,
                    pawn.Faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false,
                    colonistRelationChanceFactor: 0f));
            if (replacement == null)
            {
                return null;
            }

            prepareReplacement?.Invoke(replacement);
            if (beforeCommit != null && !beforeCommit())
            {
                replacement.Destroy(DestroyMode.Vanish);
                return null;
            }

            Pawn overseer = pawn.GetOverseer();
            MechanitorControlGroup group = pawn.GetMechControlGroup();
            IntVec3 position = pawn.Position;
            Map map = pawn.Map;
            Rot4 rotation = pawn.Rotation;

            MaidnoidFormIdentity.Transfer(pawn, replacement);
            // 폰 교체 과정의 내부 연결 해제를 플레이어의 수동 해제로
            // 알리지 않는다. 상태 정리는 바닐라와 동일하게 수행하되
            // 연결 해제음과 "연결이 해제되었습니다" 메시지만 생략한다.
            if (overseer != null
                && overseer.relations?.TryRemoveDirectRelation(
                    PawnRelationDefOf.Overseer,
                    pawn) == true)
            {
                pawn.OverseerSubject?.Notify_DisconnectedFromOverseer();
            }
            pawn.Destroy();
            GenSpawn.Spawn(replacement, position, map, rotation);
            MaidnoidRimTalkPersonaCarry.NotifyReplacementSpawned(replacement);

            if (overseer?.relations != null)
            {
                overseer.relations.AddDirectRelation(
                    PawnRelationDefOf.Overseer,
                    replacement);
            }

            group?.Assign(replacement);
            PlayUpgradeEffects(replacement);
            return replacement;
        }

        private static void PlayUpgradeEffects(Pawn pawn)
        {
            EffecterDef effect = DefDatabase<EffecterDef>.GetNamedSilentFail(
                "Skip_ExitNoDelay");
            if (effect == null || pawn?.Map == null)
            {
                return;
            }

            Effecter spawned = effect.Spawn();
            var target = new TargetInfo(pawn.Position, pawn.Map);
            spawned.Trigger(target, target);
            spawned.Cleanup();

            FleckDef pulse = DefDatabase<FleckDef>.GetNamedSilentFail(
                "PsycastAreaEffect");
            if (pulse != null)
            {
                FleckMaker.Static(pawn.Position, pawn.Map, pulse, 2.2f);
            }
        }
    }
}
