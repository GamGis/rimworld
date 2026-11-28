using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using VEF.Storyteller;
using Verse;

namespace MaidnoidAdventures
{
    // Trial UI only: no Scribe fields, quest mutations, or world components.
    // Remove this file and the single Codex launcher to remove the feature.
    internal static class MaidnoidOperationsNetwork
    {
        internal const bool Enabled = true;

        internal static void Open()
        {
            if (!Enabled
                || MaidnoidCampaignUtility.Progress?.IsScenario != true
                || Find.WindowStack == null)
            {
                return;
            }

            Find.WindowStack.Add(new Dialog_MaidnoidOperationsNetwork());
        }
    }

    internal sealed class Dialog_MaidnoidOperationsNetwork : Window
    {
        private enum Page
        {
            Overview,
            Operations,
            Records
        }

        private sealed class PendingOperation
        {
            internal string Number;
            internal int TickToFire;
        }

        private static readonly Color Background =
            new Color(0.065f, 0.075f, 0.09f);
        private static readonly Color Sidebar =
            new Color(0.105f, 0.12f, 0.14f);
        private static readonly Color Card =
            new Color(0.15f, 0.17f, 0.19f);

        private Page page;
        private Vector2 scrollPosition;
        private readonly List<string> activeOperations = new List<string>();
        private readonly List<PendingOperation> pendingOperations =
            new List<PendingOperation>();
        private MaidnoidOrbitalReturnReport report;
        private int submittedDossiers = -1;

        public override Vector2 InitialSize => new Vector2(1100f, 720f);

        public Dialog_MaidnoidOperationsNetwork()
        {
            doCloseX = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override void PreOpen()
        {
            base.PreOpen();
            RefreshSnapshot();
        }

        private void RefreshSnapshot()
        {
            activeOperations.Clear();
            pendingOperations.Clear();
            report = null;
            submittedDossiers = -1;

            MaidnoidCampaignWorldComponent progress =
                MaidnoidCampaignUtility.Progress;
            if (progress?.IsScenario != true)
            {
                return;
            }

            report = progress.EvaluateOrbitalReturn();
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests != null)
            {
                foreach (Quest quest in quests)
                {
                    if (quest?.State != QuestState.Ongoing
                        || quest.root?.GetModExtension<
                            MaidnoidScenarioQuestExtension>() == null)
                    {
                        continue;
                    }

                    activeOperations.Add(
                        quest.name.NullOrEmpty()
                            ? "MaidnoidAdventures_Network_UnnamedOperation"
                                .Translate()
                            : quest.name);
                }
            }

            GameComponent_QuestChains chains = Current.Game
                ?.GetComponent<GameComponent_QuestChains>();
            if (chains?.futureQuests != null)
            {
                foreach (FutureQuestInfo future in chains.futureQuests)
                {
                    QuestScriptDef questDef = future?.questDef;
                    QuestChainExtension chain = questDef
                        ?.GetModExtension<QuestChainExtension>();
                    if (questDef?.GetModExtension<
                            MaidnoidScenarioQuestExtension>() == null
                        || chain?.questChainDef?.defName
                            != "MaidnoidAdventures_MainCampaign")
                    {
                        continue;
                    }

                    pendingOperations.Add(new PendingOperation
                    {
                        Number = questDef.GetModExtension<
                                MaidnoidQuestDisplayNameExtension>()
                            ?.number,
                        TickToFire = future.tickToFire
                    });
                }
            }

            pendingOperations.Sort((left, right) =>
                left.TickToFire.CompareTo(right.TickToFire));

            MaidnoidOriginalRecord vivian = progress.OriginalRecords
                .FirstOrDefault(record => record?.Lineage?.defName
                    == "MaidnoidOriginal_Steelvivian"
                    && record.State == MaidnoidOriginalState.Active);
            Comp_VivianResearchProgress research =
                VivianResearchUtility.GetProgress(vivian?.Pawn);
            if (research != null)
            {
                submittedDossiers = research.SubmittedDossiers;
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (MaidnoidCampaignUtility.Progress?.IsScenario != true)
            {
                Widgets.Label(
                    inRect,
                    "MaidnoidAdventures_Network_ScenarioOnly".Translate());
                return;
            }

            Widgets.DrawBoxSolid(inRect, Background);
            Rect header = new Rect(
                inRect.x + 18f,
                inRect.y + 12f,
                inRect.width - 36f,
                64f);
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(header.x, header.y, header.width - 150f, 34f),
                "MaidnoidAdventures_Network_Title".Translate());
            Text.Font = GameFont.Tiny;
            Widgets.Label(
                new Rect(header.x, header.y + 35f, header.width, 22f),
                "MaidnoidAdventures_Network_ReadOnly".Translate());
            Text.Font = GameFont.Small;
            if (Widgets.ButtonText(
                    new Rect(header.xMax - 138f, header.y + 6f, 138f, 32f),
                    "MaidnoidAdventures_Network_Refresh".Translate()))
            {
                RefreshSnapshot();
            }

            Rect sidebar = new Rect(
                inRect.x + 12f,
                inRect.y + 86f,
                184f,
                inRect.height - 98f);
            Widgets.DrawBoxSolid(sidebar, Sidebar);
            DrawNavigation(sidebar);

            Rect content = new Rect(
                sidebar.xMax + 12f,
                sidebar.y,
                inRect.xMax - sidebar.xMax - 24f,
                sidebar.height);
            Widgets.DrawBoxSolid(content, Card);
            switch (page)
            {
                case Page.Operations:
                    DrawOperations(content.ContractedBy(18f));
                    break;
                case Page.Records:
                    DrawRecords(content.ContractedBy(18f));
                    break;
                default:
                    DrawOverview(content.ContractedBy(18f));
                    break;
            }
        }

        private void DrawNavigation(Rect rect)
        {
            string[] labels =
            {
                "MaidnoidAdventures_Network_Overview".Translate(),
                "MaidnoidAdventures_Network_Operations".Translate(),
                "MaidnoidAdventures_Network_Records".Translate()
            };
            for (int index = 0; index < labels.Length; index++)
            {
                Page target = (Page)index;
                Rect button = new Rect(
                    rect.x + 10f,
                    rect.y + 14f + index * 52f,
                    rect.width - 20f,
                    42f);
                if (target == page)
                {
                    Widgets.DrawBoxSolid(
                        button,
                        new Color(0.24f, 0.31f, 0.35f));
                }

                if (Widgets.ButtonText(button, labels[index]))
                {
                    page = target;
                    scrollPosition = Vector2.zero;
                }
            }
        }

        private void DrawOverview(Rect rect)
        {
            DrawHeading(
                rect,
                "MaidnoidAdventures_Network_Overview".Translate());
            float gap = 10f;
            float width = (rect.width - gap * 2f) / 3f;
            DrawMetric(
                new Rect(rect.x, rect.y + 54f, width, 110f),
                "MaidnoidAdventures_Network_Active".Translate(),
                activeOperations.Count.ToString());
            DrawMetric(
                new Rect(rect.x + width + gap, rect.y + 54f, width, 110f),
                "MaidnoidAdventures_Network_Pending".Translate(),
                pendingOperations.Count.ToString());
            DrawMetric(
                new Rect(rect.x + (width + gap) * 2f,
                    rect.y + 54f, width, 110f),
                "MaidnoidAdventures_Network_Originals".Translate(),
                report == null
                    ? "—"
                    : report.OriginalComplete + "/" + report.OriginalTotal);

            Rect status = new Rect(
                rect.x,
                rect.y + 188f,
                rect.width,
                115f);
            Widgets.DrawBoxSolid(status, Background);
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(status.x + 14f, status.y + 12f,
                    status.width - 28f, 32f),
                "MaidnoidAdventures_Network_Next".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(status.x + 14f, status.y + 54f,
                    status.width - 28f, 48f),
                pendingOperations.Count == 0
                    ? "MaidnoidAdventures_Network_NoPending"
                        .Translate().ToString()
                    : PendingText(pendingOperations[0]));

            Widgets.Label(
                new Rect(rect.x, rect.y + 324f,
                    rect.width, 76f),
                "MaidnoidAdventures_Network_PreviewNote".Translate());
        }

        private void DrawOperations(Rect rect)
        {
            DrawHeading(
                rect,
                "MaidnoidAdventures_Network_Operations".Translate());
            var rows = new List<string>
            {
                "MaidnoidAdventures_Network_Active".Translate()
            };
            rows.AddRange(activeOperations.Count == 0
                ? new[] {
                    "MaidnoidAdventures_Network_NoActive"
                        .Translate().ToString()
                }
                : activeOperations);
            rows.Add(string.Empty);
            rows.Add("MaidnoidAdventures_Network_Pending".Translate());
            rows.AddRange(pendingOperations.Count == 0
                ? new[] {
                    "MaidnoidAdventures_Network_NoPending"
                        .Translate().ToString()
                }
                : pendingOperations.Select(PendingText));
            DrawRows(
                new Rect(rect.x, rect.y + 54f,
                    rect.width, rect.height - 54f),
                rows);
        }

        private void DrawRecords(Rect rect)
        {
            DrawHeading(
                rect,
                "MaidnoidAdventures_Network_Records".Translate());
            var rows = new List<string>
            {
                "MaidnoidAdventures_Network_OriginalCount".Translate(
                    report?.OriginalComplete ?? 0,
                    report?.OriginalTotal ?? 0),
                "MaidnoidAdventures_Network_StoryCount".Translate(
                    report?.SideStoryComplete ?? 0,
                    report?.SideStoryTotal ?? 0),
                submittedDossiers < 0
                    ? "MaidnoidAdventures_Network_NoVivian".Translate()
                    : "MaidnoidAdventures_Network_ResearchCount".Translate(
                        submittedDossiers,
                        Comp_VivianResearchProgress.MaxSubmittedDossiers),
                string.Empty,
                "MaidnoidAdventures_Network_RecordHint".Translate()
            };
            DrawRows(
                new Rect(rect.x, rect.y + 54f,
                    rect.width, rect.height - 54f),
                rows);
        }

        private static void DrawHeading(Rect rect, string label)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(rect.x, rect.y, rect.width, 38f),
                label);
            Text.Font = GameFont.Small;
        }

        private static void DrawMetric(
            Rect rect,
            string label,
            string value)
        {
            Widgets.DrawBoxSolid(rect, Background);
            Text.Font = GameFont.Tiny;
            Widgets.Label(
                new Rect(rect.x + 12f, rect.y + 12f,
                    rect.width - 24f, 24f),
                label);
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(rect.x + 12f, rect.y + 50f,
                    rect.width - 24f, 45f),
                value);
            Text.Font = GameFont.Small;
        }

        private void DrawRows(Rect rect, List<string> rows)
        {
            float viewHeight = Math.Max(
                rect.height,
                rows.Count * 44f + 12f);
            Rect view = new Rect(
                0f,
                0f,
                rect.width - 20f,
                viewHeight);
            Widgets.BeginScrollView(rect, ref scrollPosition, view);
            try
            {
                for (int index = 0; index < rows.Count; index++)
                {
                    Rect row = new Rect(
                        view.x,
                        4f + index * 44f,
                        view.width,
                        40f);
                    if (index % 2 == 0)
                    {
                        Widgets.DrawBoxSolid(row, Background);
                    }

                    Widgets.Label(row.ContractedBy(8f), rows[index]);
                }
            }
            finally
            {
                Widgets.EndScrollView();
            }
        }

        private static string PendingText(PendingOperation operation)
        {
            string number = operation.Number.NullOrEmpty()
                ? "MaidnoidAdventures_Network_Unnumbered".Translate()
                : "[" + operation.Number + "]";
            int now = Find.TickManager?.TicksGame ?? 0;
            return operation.TickToFire > now
                ? "MaidnoidAdventures_Network_PendingIn".Translate(
                    number,
                    (operation.TickToFire - now).ToStringTicksToPeriod())
                : "MaidnoidAdventures_Network_AwaitingConditions"
                    .Translate(number);
        }
    }
}
