using System;
using UnityEngine;
using Verse;

namespace MaidnoidAdventures
{
    internal sealed class Dialog_MaidnoidScenarioBriefing : Window
    {
        private const float HeaderHeight = 96f;
        private const float TabHeight = 42f;
        private const float FooterHeight = 66f;
        private const float Gap = 12f;
        private const float Padding = 16f;

        private BriefingPage selectedPage = BriefingPage.Overview;
        private Vector2 scrollPosition;
        private readonly Action onAcknowledged;
        private bool acknowledgmentSent;

        private enum BriefingPage
        {
            Overview,
            Rules,
            FirstObjective
        }

        public override Vector2 InitialSize => new Vector2(720f, 620f);

        public Dialog_MaidnoidScenarioBriefing(Action onAcknowledged)
        {
            this.onAcknowledged = onAcknowledged;
            forcePause = true;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;
            closeOnAccept = false;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            doCloseX = true;
        }

        public override void PostClose()
        {
            base.PostClose();

            if (acknowledgmentSent)
            {
                return;
            }

            acknowledgmentSent = true;
            onAcknowledged?.Invoke();
        }

        public override void DoWindowContents(Rect inRect)
        {
            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            Color previousColor = GUI.color;

            try
            {
                Rect headerRect = new Rect(
                    inRect.x,
                    inRect.y,
                    inRect.width,
                    HeaderHeight);
                DrawHeader(headerRect);

                Rect tabsRect = new Rect(
                    inRect.x,
                    headerRect.yMax + Gap,
                    inRect.width,
                    TabHeight);
                DrawTabs(tabsRect);

                Rect footerRect = new Rect(
                    inRect.x,
                    inRect.yMax - FooterHeight,
                    inRect.width,
                    FooterHeight);
                Rect bodyRect = new Rect(
                    inRect.x,
                    tabsRect.yMax + Gap,
                    inRect.width,
                    footerRect.y - tabsRect.yMax - Gap * 2f);
                DrawBody(bodyRect);
                DrawFooter(footerRect);
            }
            finally
            {
                Text.Font = previousFont;
                Text.Anchor = previousAnchor;
                GUI.color = previousColor;
            }
        }

        private static void DrawHeader(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect innerRect = rect.ContractedBy(2f);
            Widgets.DrawBoxSolid(
                innerRect,
                new Color(0.29f, 0.29f, 0.22f, 1f));

            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(
                    innerRect.x + Padding,
                    innerRect.y + 12f,
                    innerRect.width - Padding * 2f,
                    32f),
                "MaidnoidAdventures_Briefing_Title".Translate());

            Text.Font = GameFont.Small;
            GUI.color = new Color(0.9f, 0.9f, 0.82f);
            Widgets.Label(
                new Rect(
                    innerRect.x + Padding,
                    innerRect.y + 48f,
                    innerRect.width - Padding * 2f,
                    30f),
                "MaidnoidAdventures_Briefing_Subtitle".Translate());
        }

        private void DrawTabs(Rect rect)
        {
            Widgets.DrawMenuSection(rect);

            float tabWidth = rect.width / 3f;
            DrawTab(
                new Rect(rect.x, rect.y, tabWidth, rect.height),
                BriefingPage.Overview,
                "MaidnoidAdventures_Briefing_OverviewTab".Translate());
            DrawTab(
                new Rect(rect.x + tabWidth, rect.y, tabWidth, rect.height),
                BriefingPage.Rules,
                "MaidnoidAdventures_Briefing_RulesTab".Translate());
            DrawTab(
                new Rect(
                    rect.x + tabWidth * 2f,
                    rect.y,
                    rect.width - tabWidth * 2f,
                    rect.height),
                BriefingPage.FirstObjective,
                "MaidnoidAdventures_Briefing_FirstObjectiveTab".Translate());
        }

        private void DrawTab(Rect rect, BriefingPage page, string label)
        {
            if (selectedPage == page)
            {
                Widgets.DrawHighlightSelected(rect);
            }
            else
            {
                Widgets.DrawHighlightIfMouseover(rect);
            }

            if (Widgets.ButtonInvisible(rect))
            {
                selectedPage = page;
                scrollPosition = Vector2.zero;
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Small;
            Widgets.Label(rect.ContractedBy(6f), label);
        }

        private void DrawBody(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect outerRect = rect.ContractedBy(Padding);

            string title = GetPageTitle();
            string body = GetPageBody();

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(outerRect.x, outerRect.y, outerRect.width, 32f),
                title);

            Rect scrollOutRect = new Rect(
                outerRect.x,
                outerRect.y + 40f,
                outerRect.width,
                outerRect.height - 40f);
            Text.Font = GameFont.Small;
            float viewWidth = scrollOutRect.width - 18f;
            float bodyHeight = Text.CalcHeight(body, viewWidth);
            Rect viewRect = new Rect(
                0f,
                0f,
                viewWidth,
                Mathf.Max(scrollOutRect.height, bodyHeight));

            Widgets.BeginScrollView(scrollOutRect, ref scrollPosition, viewRect);
            Widgets.Label(
                new Rect(0f, 0f, viewWidth, bodyHeight),
                body);
            Widgets.EndScrollView();
        }

        private void DrawFooter(Rect rect)
        {
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Widgets.Label(
                new Rect(rect.x, rect.y, rect.width - 220f, rect.height),
                "MaidnoidAdventures_Briefing_Once".Translate());

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            Rect closeRect = new Rect(
                rect.xMax - 200f,
                rect.y + 12f,
                200f,
                42f);
            if (Widgets.ButtonText(
                closeRect,
                "MaidnoidAdventures_Briefing_Start".Translate()))
            {
                Close();
            }
        }

        private string GetPageTitle()
        {
            switch (selectedPage)
            {
                case BriefingPage.Rules:
                    return "MaidnoidAdventures_Briefing_RulesTitle".Translate();
                case BriefingPage.FirstObjective:
                    return "MaidnoidAdventures_Briefing_FirstObjectiveTitle"
                        .Translate();
                default:
                    return "MaidnoidAdventures_Briefing_OverviewTitle"
                        .Translate();
            }
        }

        private string GetPageBody()
        {
            switch (selectedPage)
            {
                case BriefingPage.Rules:
                    return "MaidnoidAdventures_Briefing_RulesBody".Translate();
                case BriefingPage.FirstObjective:
                    return "MaidnoidAdventures_Briefing_FirstObjectiveBody"
                        .Translate();
                default:
                    return "MaidnoidAdventures_Briefing_OverviewBody"
                        .Translate();
            }
        }
    }

    // 게임 시작 완료 시점만 전달하며, 저장 상태의 소유권은 월드 컴포넌트에 둔다.
    public sealed class MaidnoidCampaignGameComponent : GameComponent
    {
        public MaidnoidCampaignGameComponent(Game game)
        {
        }

        public override void StartedNewGame()
        {
            MaidnoidEnemyXenotypeUtility.ReconcileShenlongGuildmaster();
            MaidnoidCampaignUtility.Progress?.TryShowScenarioBriefing();
            MaidnoidChapterZeroUtility.TryScheduleIfReady();
            MaidnoidCampaignUtility.Progress
                ?.TryResumeChapterZeroNegotiation();
        }

        public override void LoadedGame()
        {
            MaidnoidEnemyXenotypeUtility.ReconcileShenlongGuildmaster();
            MaidnoidCampaignUtility.Progress?.TryShowScenarioBriefing();
            MaidnoidChapterZeroUtility.TryScheduleIfReady();
            MaidnoidCampaignUtility.Progress
                ?.TryResumeChapterZeroNegotiation();
        }
    }
}
