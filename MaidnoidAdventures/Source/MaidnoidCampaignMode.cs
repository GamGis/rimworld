using System;
using System.Collections.Generic;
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

        public override void ExposeData()
        {
            Scribe_Values.Look(
                ref newGameMode,
                "newGameMode",
                MaidnoidCampaignMode.General);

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

        public override string SettingsCategory()
        {
            return "MaidnoidAdventures_Settings_Category".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("MaidnoidAdventures_Settings_ModeHeader".Translate());
            listing.Label("MaidnoidAdventures_Settings_NewGameOnly".Translate());
            listing.GapLine();

            if (listing.RadioButton(
                "MaidnoidAdventures_Settings_GeneralLabel".Translate(),
                Settings.newGameMode == MaidnoidCampaignMode.General,
                tooltip: "MaidnoidAdventures_Settings_GeneralDesc".Translate()))
            {
                Settings.newGameMode = MaidnoidCampaignMode.General;
            }

            listing.Label("MaidnoidAdventures_Settings_GeneralDesc".Translate());
            listing.Gap();

            bool scenarioAvailable =
                MaidnoidScenarioAvailability.TryGetMissingDisplayNames(out string missingDisplayNames);
            string scenarioTooltip = scenarioAvailable
                ? "MaidnoidAdventures_Settings_ScenarioDesc".Translate()
                : "MaidnoidAdventures_Settings_ScenarioUnavailable".Translate(missingDisplayNames);

            if (listing.RadioButton(
                "MaidnoidAdventures_Settings_ScenarioLabel".Translate(),
                Settings.newGameMode == MaidnoidCampaignMode.Scenario,
                0f,
                scenarioTooltip,
                null,
                disabled: !scenarioAvailable))
            {
                Settings.newGameMode = MaidnoidCampaignMode.Scenario;
            }

            listing.Label("MaidnoidAdventures_Settings_ScenarioDesc".Translate());

            if (!scenarioAvailable)
            {
                listing.Label(
                    "MaidnoidAdventures_Settings_ScenarioUnavailable".Translate(
                        missingDisplayNames));
            }

            MaidnoidCampaignWorldComponent campaign =
                Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
            if (campaign != null && campaign.Mode != MaidnoidCampaignMode.Unset)
            {
                listing.GapLine();
                listing.Label(
                    "MaidnoidAdventures_Settings_CurrentSaveMode".Translate(
                        campaign.ModeLabel));
            }

            listing.End();
            base.DoSettingsWindowContents(inRect);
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
                "Silversol's Azurtrail")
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
            ExposeMilestones();
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);

            if (mode != MaidnoidCampaignMode.Unset)
            {
                if (mode == MaidnoidCampaignMode.Scenario)
                {
                    ScheduleScenarioQuestReconciliation();
                }

                return;
            }

            if (fromLoad)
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

        private static void ScheduleScenarioQuestReconciliation()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                Current.Game
                    ?.GetComponent<GameComponent_QuestChains>()
                    ?.TryScheduleQuests();
            });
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

        private static bool CanIssue(QuestScriptDef quest)
        {
            if (quest?.GetModExtension<MaidnoidScenarioQuestExtension>() == null)
            {
                return true;
            }

            MaidnoidCampaignWorldComponent campaign =
                Find.World?.GetComponent<MaidnoidCampaignWorldComponent>();
            return campaign != null
                && campaign.IsScenario
                && MaidnoidScenarioAvailability.TryGetMissingDisplayNames(out _);
        }
    }
}
