using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using VEF.Storyteller;
using Verse;

namespace MaidnoidAdventures
{
    public enum MaidnoidCampaignMode
    {
        Unset = 0,
        General = 1,
        Scenario = 2
    }

    public sealed class MaidnoidAdventuresSettings : ModSettings
    {
        public MaidnoidCampaignMode newGameMode = MaidnoidCampaignMode.General;
        public bool showCodexMainButton;

        // 개인 도감 태그는 세이브 진행도가 아니라 플레이어의 분류 취향이다.
        // 새 게임에서도 유지되도록 월드 컴포넌트가 아닌 모드 설정에 저장한다.
        internal Dictionary<string, List<string>> personalCodexTags =
            new Dictionary<string, List<string>>();

        private Dictionary<string, string> personalCodexTagsSerialized;

        internal const string CodexTagSeparator = "|";

        internal const char CodexTagSeparatorChar = '|';

        public override void ExposeData()
        {
            Scribe_Values.Look(
                ref newGameMode,
                "newGameMode",
                MaidnoidCampaignMode.General);
            Scribe_Values.Look(
                ref showCodexMainButton,
                "showCodexMainButton",
                false);

            // 중첩 컬렉션은 Scribe가 직접 저장할 수 없으므로 기체별 태그를
            // 충돌하지 않는 구분자로 합쳐 값 사전 하나로 기록한다.
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                personalCodexTagsSerialized =
                    new Dictionary<string, string>();
                foreach (KeyValuePair<string, List<string>> pair
                         in personalCodexTags)
                {
                    if (pair.Value == null || pair.Value.Count == 0)
                    {
                        continue;
                    }

                    personalCodexTagsSerialized[pair.Key] =
                        string.Join(CodexTagSeparator, pair.Value.ToArray());
                }
            }

            Scribe_Collections.Look(
                ref personalCodexTagsSerialized,
                "personalCodexTags",
                LookMode.Value,
                LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                personalCodexTags =
                    new Dictionary<string, List<string>>();
                if (personalCodexTagsSerialized != null)
                {
                    foreach (KeyValuePair<string, string> pair
                             in personalCodexTagsSerialized)
                    {
                        if (pair.Key.NullOrEmpty()
                            || pair.Value.NullOrEmpty())
                        {
                            continue;
                        }

                        personalCodexTags[pair.Key] = pair.Value
                            .Split(CodexTagSeparatorChar)
                            .Select(tag => tag.Trim())
                            .Where(tag => tag.Length > 0)
                            .ToList();
                    }
                }
            }

            if (newGameMode == MaidnoidCampaignMode.Unset)
            {
                newGameMode = MaidnoidCampaignMode.General;
            }
        }
    }

    public sealed class MaidnoidAdventuresMod : Mod
    {
        internal static MaidnoidAdventuresSettings Settings { get; private set; }

        public MaidnoidAdventuresMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<MaidnoidAdventuresSettings>();
        }

        // 태그 편집은 설정 창 밖의 도감에서 일어나므로 즉시 저장한다.
        internal static void SaveSettings()
        {
            LoadedModManager.GetMod<MaidnoidAdventuresMod>()?.WriteSettings();
        }

        public override string SettingsCategory()
        {
            return "MaidnoidAdventures_Settings_Category".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            MaidnoidCampaignSettingsDrawer.Draw(inRect, Settings);
            base.DoSettingsWindowContents(inRect);
        }
    }

    internal static class MaidnoidCampaignSettingsDrawer
    {
        private const float SelectorHeight = 52f;
        private const float SectionGap = 12f;
        private const float PanelPadding = 14f;
        private const float RadioButtonSize = 24f;
        private const float MinimumDescriptionHeight = 132f;
        private const float CodexSectionGap = 26f;
        // 도감 패널은 설명문 길이에 맞춰 높이를 계산한다. 아래 값은 그 계산에 쓰는 조각들이다.
        private const float CodexHeaderHeight = 28f;
        private const float CodexHeaderGap = 6f;
        private const float CodexCheckboxHeight = 26f;
        private const float CodexDescriptionGap = 4f;

        public static void Draw(
            Rect inRect,
            MaidnoidAdventuresSettings settings)
        {
            bool scenarioAvailable =
                MaidnoidScenarioAvailability.TryGetMissingDisplayNames(
                    out string missingDisplayNames);

            Rect selectorRect = new Rect(
                inRect.x,
                inRect.y,
                inRect.width,
                SelectorHeight);
            DrawModeSelector(
                selectorRect,
                settings,
                scenarioAvailable,
                missingDisplayNames);

            float descriptionTop = selectorRect.yMax + SectionGap;
            float descriptionHeight = DrawSelectedModeDescription(
                new Rect(
                    inRect.x,
                    descriptionTop,
                    inRect.width,
                    inRect.yMax - descriptionTop),
                settings.newGameMode,
                scenarioAvailable,
                missingDisplayNames);

            float currentSaveTop =
                descriptionTop + descriptionHeight + SectionGap;
            float currentSaveHeight = DrawCurrentSaveMode(
                new Rect(
                    inRect.x,
                    currentSaveTop,
                    inRect.width,
                    inRect.yMax - currentSaveTop));

            float codexTop = currentSaveTop
                + currentSaveHeight
                + CodexSectionGap;
            DrawCodexDisplaySettings(
                new Rect(
                    inRect.x,
                    codexTop,
                    inRect.width,
                    Mathf.Max(0f, inRect.yMax - codexTop)),
                settings);
        }

        private static void DrawModeSelector(
            Rect rect,
            MaidnoidAdventuresSettings settings,
            bool scenarioAvailable,
            string missingDisplayNames)
        {
            Widgets.DrawMenuSection(rect);

            Rect innerRect = rect.ContractedBy(1f);
            float halfWidth = innerRect.width / 2f;
            Rect scenarioRect = new Rect(
                innerRect.x,
                innerRect.y,
                halfWidth,
                innerRect.height);
            Rect generalRect = new Rect(
                scenarioRect.xMax,
                innerRect.y,
                innerRect.xMax - scenarioRect.xMax,
                innerRect.height);

            string scenarioTooltip = scenarioAvailable
                ? "MaidnoidAdventures_Settings_ScenarioDesc".Translate()
                : "MaidnoidAdventures_Settings_ScenarioUnavailable".Translate(
                    missingDisplayNames);

            if (DrawModeOption(
                scenarioRect,
                "MaidnoidAdventures_Settings_ScenarioLabel".Translate(),
                settings.newGameMode == MaidnoidCampaignMode.Scenario,
                !scenarioAvailable,
                scenarioTooltip))
            {
                settings.newGameMode = MaidnoidCampaignMode.Scenario;
            }

            if (DrawModeOption(
                generalRect,
                "MaidnoidAdventures_Settings_GeneralLabel".Translate(),
                settings.newGameMode == MaidnoidCampaignMode.General,
                false,
                "MaidnoidAdventures_Settings_GeneralDesc".Translate()))
            {
                settings.newGameMode = MaidnoidCampaignMode.General;
            }

            Widgets.DrawLineVertical(
                innerRect.center.x,
                innerRect.y,
                innerRect.height);
        }

        private static bool DrawModeOption(
            Rect rect,
            string label,
            bool selected,
            bool disabled,
            string tooltip)
        {
            if (selected)
            {
                Widgets.DrawHighlightSelected(rect);
            }
            else if (!disabled)
            {
                Widgets.DrawHighlightIfMouseover(rect);
            }

            bool clicked = !disabled && Widgets.ButtonInvisible(rect);

            Color previousColor = GUI.color;
            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;

            if (disabled)
            {
                GUI.color = Color.gray;
            }

            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect.ContractedBy(8f), label);

            Text.Font = previousFont;
            Text.Anchor = previousAnchor;
            GUI.color = previousColor;

            Widgets.RadioButton(
                new Vector2(
                    rect.xMax - RadioButtonSize - 10f,
                    rect.center.y - RadioButtonSize / 2f),
                selected,
                disabled);
            TooltipHandler.TipRegion(rect, tooltip);
            return clicked;
        }

        private static float DrawSelectedModeDescription(
            Rect availableRect,
            MaidnoidCampaignMode selectedMode,
            bool scenarioAvailable,
            string missingDisplayNames)
        {
            bool scenarioSelected =
                selectedMode == MaidnoidCampaignMode.Scenario;
            string title = scenarioSelected
                ? "MaidnoidAdventures_Settings_ScenarioLabel".Translate()
                : "MaidnoidAdventures_Settings_GeneralLabel".Translate();
            string description = scenarioSelected
                ? "MaidnoidAdventures_Settings_ScenarioDesc".Translate()
                : "MaidnoidAdventures_Settings_GeneralDesc".Translate();
            string newGameOnly =
                "MaidnoidAdventures_Settings_NewGameOnly".Translate();
            string unavailable = !scenarioAvailable
                ? "MaidnoidAdventures_Settings_ScenarioUnavailable".Translate(
                    missingDisplayNames)
                : string.Empty;

            float textWidth = availableRect.width - PanelPadding * 2f;
            Text.Font = GameFont.Small;
            float descriptionTextHeight = Text.CalcHeight(
                description,
                textWidth);
            float newGameTextHeight = Text.CalcHeight(
                newGameOnly,
                textWidth);
            float unavailableTextHeight = unavailable.NullOrEmpty()
                ? 0f
                : Text.CalcHeight(unavailable, textWidth) + 8f;
            float panelHeight = Mathf.Max(
                MinimumDescriptionHeight,
                PanelPadding
                    + 28f
                    + 8f
                    + descriptionTextHeight
                    + 12f
                    + newGameTextHeight
                    + unavailableTextHeight
                    + PanelPadding);
            panelHeight = Mathf.Min(panelHeight, availableRect.height);

            Rect panelRect = new Rect(
                availableRect.x,
                availableRect.y,
                availableRect.width,
                panelHeight);
            Widgets.DrawMenuSection(panelRect);

            Rect contentRect = panelRect.ContractedBy(PanelPadding);
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(contentRect.x, contentRect.y, contentRect.width, 28f),
                title);

            float currentY = contentRect.y + 36f;
            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(
                    contentRect.x,
                    currentY,
                    contentRect.width,
                    descriptionTextHeight),
                description);
            currentY += descriptionTextHeight + 12f;

            Color previousColor = GUI.color;
            GUI.color = Color.gray;
            Widgets.Label(
                new Rect(
                    contentRect.x,
                    currentY,
                    contentRect.width,
                    newGameTextHeight),
                newGameOnly);
            currentY += newGameTextHeight;

            if (!unavailable.NullOrEmpty())
            {
                GUI.color = new Color(1f, 0.72f, 0.3f);
                Widgets.Label(
                    new Rect(
                        contentRect.x,
                        currentY + 8f,
                        contentRect.width,
                        unavailableTextHeight - 8f),
                    unavailable);
            }

            GUI.color = previousColor;
            Text.Font = GameFont.Small;
            return panelHeight;
        }

        private static float DrawCurrentSaveMode(Rect availableRect)
        {
            MaidnoidCampaignWorldComponent campaign =
                Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
            if (campaign == null
                || campaign.Mode == MaidnoidCampaignMode.Unset
                || availableRect.height <= 0f)
            {
                return 0f;
            }

            string currentSaveMode =
                "MaidnoidAdventures_Settings_CurrentSaveMode".Translate(
                    campaign.ModeLabel);
            Text.Font = GameFont.Small;
            float labelHeight = Text.CalcHeight(
                currentSaveMode,
                availableRect.width - PanelPadding * 2f);
            Rect panelRect = new Rect(
                availableRect.x,
                availableRect.y,
                availableRect.width,
                labelHeight + PanelPadding * 2f);
            Widgets.DrawMenuSection(panelRect);
            Widgets.Label(panelRect.ContractedBy(PanelPadding), currentSaveMode);
            return panelRect.height;
        }

        private static void DrawCodexDisplaySettings(
            Rect availableRect,
            MaidnoidAdventuresSettings settings)
        {
            if (availableRect.height <= 0f)
            {
                return;
            }

            // 패널 높이를 상수로 고정해 두면 설명문이 길어질 때 아래가 잘린다.
            // 바로 위 현재 모드 패널과 같은 방식으로 실제 문구 높이를 재서 잡는다.
            string description =
                "MaidnoidAdventures_Settings_CodexMainButtonDesc".Translate();
            float contentWidth = availableRect.width - PanelPadding * 2f;
            Text.Font = GameFont.Small;
            float descriptionHeight = Text.CalcHeight(
                description,
                contentWidth);

            float neededHeight = PanelPadding * 2f
                + CodexHeaderHeight
                + CodexHeaderGap
                + CodexCheckboxHeight
                + CodexDescriptionGap
                + descriptionHeight;

            Rect panelRect = new Rect(
                availableRect.x,
                availableRect.y,
                availableRect.width,
                Mathf.Min(neededHeight, availableRect.height));
            Widgets.DrawMenuSection(panelRect);
            Rect contentRect = panelRect.ContractedBy(PanelPadding);

            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(
                    contentRect.x,
                    contentRect.y,
                    contentRect.width,
                    CodexHeaderHeight),
                "MaidnoidAdventures_Settings_CodexHeader".Translate());

            Text.Font = GameFont.Small;
            Rect checkboxRect = new Rect(
                contentRect.x,
                contentRect.y + CodexHeaderHeight + CodexHeaderGap,
                contentRect.width,
                CodexCheckboxHeight);
            Widgets.CheckboxLabeled(
                checkboxRect,
                "MaidnoidAdventures_Settings_CodexMainButton".Translate(),
                ref settings.showCodexMainButton);

            Color previousColor = GUI.color;
            GUI.color = Color.gray;
            Widgets.Label(
                new Rect(
                    contentRect.x,
                    checkboxRect.yMax + CodexDescriptionGap,
                    contentRect.width,
                    descriptionHeight),
                description);
            GUI.color = previousColor;
        }
    }

    internal static class MaidnoidScenarioAvailability
    {
        private static readonly KeyValuePair<string, string>[] RequiredMods =
        {
            new KeyValuePair<string, string>(
                "silversol.steelvivian",
                "Silversol's Steelvivian"),
            new KeyValuePair<string, string>(
                "silversol.marina",
                "Silversol's Stormmarina"),
            new KeyValuePair<string, string>(
                "silversol.sortie",
                "Silversol's SortieLion"),
            new KeyValuePair<string, string>(
                "silversol.azur",
                "Silversol's Azurtrail"),
            new KeyValuePair<string, string>(
                "silversol.magna",
                "Silversol's Magna Fortress")
        };

        public static bool TryGetMissingDisplayNames(out string missingDisplayNames)
        {
            var missing = new List<string>();

            for (int i = 0; i < RequiredMods.Length; i++)
            {
                KeyValuePair<string, string> required = RequiredMods[i];
                if (!ModsConfig.IsActive(required.Key))
                {
                    missing.Add(required.Value);
                }
            }

            missingDisplayNames = string.Join(", ", missing);
            return missing.Count == 0;
        }
    }

    public sealed partial class MaidnoidCampaignWorldComponent : WorldComponent
    {
        private MaidnoidCampaignMode mode = MaidnoidCampaignMode.Unset;
        private bool scenarioBriefingAcknowledged;
        private bool scenarioBriefingQueued;

        public MaidnoidCampaignMode Mode => mode;

        public bool IsScenario => mode == MaidnoidCampaignMode.Scenario;

        public string ModeLabel => mode == MaidnoidCampaignMode.Scenario
            ? "MaidnoidAdventures_Settings_ScenarioLabel".Translate()
            : "MaidnoidAdventures_Settings_GeneralLabel".Translate();

        public MaidnoidCampaignWorldComponent(World world) : base(world)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(
                ref mode,
                "maidnoidCampaignMode",
                MaidnoidCampaignMode.Unset);
            Scribe_Values.Look(
                ref scenarioBriefingAcknowledged,
                "maidnoidScenarioBriefingAcknowledged",
                false);
            ExposeMilestones();
            ExposeChapterZero();
            ExposeVivianDirectLinkReview();
            ExposeVivianFieldAnalysis();
            ExposeCampaignThreatCoordinator();
            ExposeSortieSpecialDispatch();
            ExposeSortieHound();
            ExposeMaidnoidCodex();
            ExposeOriginalRegistry();
            ExposeSideStories();
            ExposeOrbitalReturnEnding();
            ExposeRemnantSettlementRewards();
            ExposeLoreDocumentRewards();
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            FinalizeMaidnoidCodex();
            FinalizeOriginalRegistry();
            FinalizeSortieSpecialDispatch(fromLoad);
            FinalizeLoreDocumentRewards();

            if (mode != MaidnoidCampaignMode.Unset)
            {
                if (mode == MaidnoidCampaignMode.Scenario)
                {
                    ScheduleScenarioQuestReconciliation();
                }

                return;
            }

            // RimWorld can finalize the newly generated world through a load-shaped
            // path. Game.InitData remains available until StartedNewGame, so it is
            // the reliable boundary between a new colony and a real legacy save.
            bool isStartingNewGame = Current.Game?.InitData != null;
            if (fromLoad && !isStartingNewGame)
            {
                // 이 필드가 없는 저장은 모두 기존 저장이다. 사용자 설정과 무관하게
                // 일반 모드로 고정하여 원본 합류·생산 흐름을 건드리지 않는다.
                mode = MaidnoidCampaignMode.General;
                return;
            }

            MaidnoidCampaignMode requestedMode =
                MaidnoidAdventuresMod.Settings?.newGameMode
                ?? MaidnoidCampaignMode.General;

            if (requestedMode != MaidnoidCampaignMode.Scenario)
            {
                mode = MaidnoidCampaignMode.General;
                return;
            }

            if (!MaidnoidScenarioAvailability.TryGetMissingDisplayNames(
                out string missingDisplayNames))
            {
                mode = MaidnoidCampaignMode.General;
                WarnScenarioFallback(missingDisplayNames);
                return;
            }

            mode = MaidnoidCampaignMode.Scenario;
            ScheduleScenarioQuestReconciliation();
        }

        internal static void ScheduleScenarioQuestReconciliation()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                Current.Game
                    ?.GetComponent<GameComponent_QuestChains>()
                    ?.TryScheduleQuests();
            });
        }

        internal void TryShowScenarioBriefing()
        {
            if (scenarioBriefingAcknowledged
                || scenarioBriefingQueued
                || !IsScenario)
            {
                return;
            }

            scenarioBriefingQueued = true;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                scenarioBriefingQueued = false;

                if (scenarioBriefingAcknowledged
                    || !IsScenario
                    || !ReferenceEquals(
                        MaidnoidCampaignUtility.Progress,
                        this)
                    || Find.WindowStack == null)
                {
                    return;
                }

                MaidnoidCampaignMusicUtility.PlayDiscovery();
                Find.WindowStack.Add(
                    new Dialog_MaidnoidScenarioBriefing(
                        AcknowledgeScenarioBriefing));
            });
        }

        private void AcknowledgeScenarioBriefing()
        {
            scenarioBriefingAcknowledged = true;
            scenarioBriefingQueued = false;
        }

        private static void WarnScenarioFallback(string missingDisplayNames)
        {
            string warning =
                "MaidnoidAdventures_Settings_ScenarioFallback".Translate(
                    missingDisplayNames);
            Log.Warning("[MaidnoidAdventures] " + warning);

            LongEventHandler.ExecuteWhenFinished(delegate
            {
                Messages.Message(warning, MessageTypeDefOf.CautionInput, false);
            });
        }
    }

    // MA 전용 QuestScriptDef에만 붙이는 표식이다.
    // 일반 모드에서 다른 VQE 퀘스트 체인을 막지 않도록 별도 상태를 갖지 않는다.
    public sealed class MaidnoidScenarioQuestExtension : DefModExtension
    {
        public bool requiresMechlink;
        public MaidnoidMilestone requiredMilestone;
        public List<MaidnoidMilestone> requiredMilestones;
        public MaidnoidMilestone blockedByMilestone;

        // 연결축 편은 이미 지나간 장면을 뒤늦게 띄우지 않으려고 자기 완료
        // 마일스톤 외에 `시점이 지났다`고 볼 마일스톤도 함께 막는다. 하나로는
        // 부족해 목록으로 둔다.
        public List<MaidnoidMilestone> blockedByMilestones;

        // 같은 값을 가진 편들은 함께 대기 중일 때 가장 이른 도착 시각으로
        // 맞춰 동시에 도착한다(예: 5장 1편과 2편). 도착 지연은 편마다 따로
        // 뽑히기 때문에, 묶지 않으면 몇 시간씩 벌어진다.
        public string arrivalGroup;
    }

    internal static class MaidnoidScenarioQuestGate
    {
        public static void TryInstall(Harmony harmony)
        {
            var schedulerTarget = AccessTools.Method(
                typeof(GameComponent_QuestChains),
                nameof(GameComponent_QuestChains.TryScheduleQuest));
            var creationTarget = AccessTools.Method(
                typeof(QuestUtils),
                nameof(QuestUtils.CreateQuest));
            var futureQuestTarget = AccessTools.Method(
                typeof(FutureQuestInfo),
                nameof(FutureQuestInfo.TryFire));

            if (schedulerTarget == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] VEF quest-chain scheduler was not found. "
                    + "The direct quest-creation safety gate will remain active.");
            }
            else
            {
                harmony.Patch(
                    schedulerTarget,
                    prefix: new HarmonyMethod(
                        typeof(MaidnoidScenarioQuestGate),
                        nameof(TryScheduleQuestPrefix)));
            }

            if (creationTarget == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] VEF quest creation entry point was not found. "
                    + "Scenario quest generation is unavailable.");
            }
            else
            {
                harmony.Patch(
                    creationTarget,
                    prefix: new HarmonyMethod(
                        typeof(MaidnoidScenarioQuestGate),
                        nameof(CreateQuestPrefix)));
            }

            if (futureQuestTarget == null)
            {
                Log.Error(
                    "[MaidnoidAdventures] VEF future quest entry point was not found. "
                    + "Temporarily blocked campaign retries may be lost.");
            }
            else
            {
                harmony.Patch(
                    futureQuestTarget,
                    prefix: new HarmonyMethod(
                        typeof(MaidnoidScenarioQuestGate),
                        nameof(FutureQuestTryFirePrefix)));
            }
        }

        private static bool TryScheduleQuestPrefix(
            QuestScriptDef quest,
            ref bool __result)
        {
            if (quest?.GetModExtension<MaidnoidScenarioQuestExtension>() == null)
            {
                return true;
            }

            if (CanIssue(quest))
            {
                return true;
            }

            __result = false;
            return false;
        }

        private static bool CreateQuestPrefix(QuestScriptDef questDef)
        {
            return questDef?.GetModExtension<MaidnoidScenarioQuestExtension>() == null
                || CanIssue(questDef);
        }

        private static bool FutureQuestTryFirePrefix(
            FutureQuestInfo __instance,
            ref bool __result)
        {
            QuestScriptDef quest = __instance?.questDef;
            MaidnoidScenarioQuestExtension extension =
                quest?.GetModExtension<MaidnoidScenarioQuestExtension>();
            if (extension == null
                || __instance.tickToFire <= 0
                || Find.TickManager == null
                || Find.TickManager.TicksGame < __instance.tickToFire)
            {
                return true;
            }

            MaidnoidCampaignWorldComponent campaign =
                Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
            if (campaign != null
                && IsBlockedByMilestone(extension, campaign))
            {
                // The quest was completed through another valid path while a
                // retry was pending. Let VEF consume the now-obsolete entry.
                return true;
            }

            if (CanIssue(quest))
            {
                return true;
            }

            // VEF removes FutureQuestInfo even when our CreateQuest gate blocks
            // generation. Keep the save-backed entry until transient gates such
            // as a missing mechlink become valid again.
            __result = false;
            return false;
        }

        internal static bool CanIssue(QuestScriptDef quest)
        {
            if (quest?.GetModExtension<MaidnoidScenarioQuestExtension>() == null)
            {
                return true;
            }

            MaidnoidCampaignWorldComponent campaign =
                Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
            if (campaign == null
                || !campaign.IsScenario
                || !MaidnoidScenarioAvailability.TryGetMissingDisplayNames(
                    out _))
            {
                return false;
            }

            MaidnoidScenarioQuestExtension extension =
                quest.GetModExtension<MaidnoidScenarioQuestExtension>();
            if (extension.requiresMechlink
                && !MaidnoidChapterZeroUtility.HasPlayerCommandEndpoint())
            {
                return false;
            }

            if (extension.requiredMilestone != MaidnoidMilestone.None
                && !campaign.HasMilestone(extension.requiredMilestone))
            {
                return false;
            }

            if (extension.requiredMilestones != null)
            {
                for (int index = 0;
                    index < extension.requiredMilestones.Count;
                    index++)
                {
                    MaidnoidMilestone required =
                        extension.requiredMilestones[index];
                    if (required != MaidnoidMilestone.None
                        && !campaign.HasMilestone(required))
                    {
                        return false;
                    }
                }
            }

            return !IsBlockedByMilestone(extension, campaign);
        }

        private static bool IsBlockedByMilestone(
            MaidnoidScenarioQuestExtension extension,
            MaidnoidCampaignWorldComponent campaign)
        {
            if (extension.blockedByMilestone != MaidnoidMilestone.None
                && campaign.HasMilestone(extension.blockedByMilestone))
            {
                return true;
            }

            if (extension.blockedByMilestones == null)
            {
                return false;
            }

            for (int index = 0;
                index < extension.blockedByMilestones.Count;
                index++)
            {
                MaidnoidMilestone blocked = extension.blockedByMilestones[index];
                if (blocked != MaidnoidMilestone.None
                    && campaign.HasMilestone(blocked))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
