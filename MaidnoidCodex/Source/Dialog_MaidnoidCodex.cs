using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MaidnoidCodex
{
    public sealed class Dialog_MaidnoidCodex : Window
    {
        private const float CardWidth = 112f;
        private const float CardHeight = 136f;
        private const float CardGap = 10f;

        // 일반 도감은 모든 기체를 처음부터 공개한다. 연구 전 기체도 실루엣으로 숨기지 않고
        // 밝기만 낮춰 배양 가능·보유 상태와 구분한다.
        private static readonly Color UnresearchedColor =
            new Color(0.62f, 0.62f, 0.62f, 1f);
        private static readonly Color ProductionColor =
            new Color(0.82f, 0.82f, 0.82f, 1f);
        private static readonly Color OwnedColor = Color.white;
        private static readonly Color ProductionBorder =
            new Color(0.25f, 0.62f, 0.95f, 1f);
        private static readonly Color OwnedBorder =
            new Color(0.95f, 0.72f, 0.25f, 1f);

        private string selectedDivision;
        private MaidnoidCodexEntry selectedEntry;
        private Vector2 collectionScroll;
        private Vector2 detailScroll;
        private Dictionary<string, int> ownedCounts =
            new Dictionary<string, int>();

        public override Vector2 InitialSize => new Vector2(1380f, 820f);

        // 기즈모로 열었을 때 그 기체를 바로 펼쳐 주기 위한 진입 대상.
        private readonly string focusDefName;

        public Dialog_MaidnoidCodex()
            : this(null)
        {
        }

        public Dialog_MaidnoidCodex(string focusDefName)
        {
            this.focusDefName = focusDefName;
            doCloseX = true;
            closeOnCancel = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            draggable = true;
            onlyOneOfTypeAllowed = true;
        }

        public override void PreOpen()
        {
            base.PreOpen();
            IReadOnlyList<string> divisions =
                MaidnoidCodexCatalog.InstalledDivisions;

            if (FocusEntry(focusDefName))
            {
                return;
            }

            if (selectedDivision.NullOrEmpty()
                || !divisions.Contains(selectedDivision))
            {
                selectedDivision = divisions.FirstOrDefault();
            }

            RefreshSnapshot();
        }

        // 이미 열려 있는 창을 다른 기체로 갈아 끼울 때 쓴다.
        // 같은 기체를 다시 눌렀으면 false 를 돌려 호출부가 창을 닫게 한다.
        public bool TryFocusEntry(string defName)
        {
            if (selectedEntry != null && selectedEntry.DefName == defName)
            {
                return false;
            }

            return FocusEntry(defName);
        }

        // 대상 기체의 계열 탭을 열고 카드를 선택한다.
        private bool FocusEntry(string defName)
        {
            if (defName.NullOrEmpty())
            {
                return false;
            }

            MaidnoidCodexEntry focus = MaidnoidCodexCatalog.Entries
                .FirstOrDefault(entry => entry.DefName == defName);
            if (focus == null
                || !MaidnoidCodexCatalog.InstalledDivisions
                    .Contains(focus.DivisionId))
            {
                return false;
            }

            selectedDivision = focus.DivisionId;
            RefreshSnapshot();
            selectedEntry = focus;
            MaidnoidCodexResearchTier filter = CurrentResearchTierFilter;
            MaidnoidCodexResearchTier focusTier =
                MaidnoidCodexCatalog.ResearchTier(focus);
            if (filter != MaidnoidCodexResearchTier.All
                && filter != focusTier
                && MaidnoidCodexMod.Settings != null)
            {
                MaidnoidCodexMod.Settings.researchTierFilter = focusTier;
                MaidnoidCodexMod.Settings.Write();
            }
            collectionScroll = Vector2.zero;
            detailScroll = Vector2.zero;
            return true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inRect.x, inRect.y, inRect.width, 32f),
                "MaidnoidCodex_Title".Translate());

            DrawDivisionTabs(
                new Rect(inRect.x, inRect.y + 38f, inRect.width, 36f));

            Rect body = new Rect(
                inRect.x,
                inRect.y + 82f,
                inRect.width,
                inRect.height - 82f);
            float detailWidth = Mathf.Clamp(body.width * 0.29f, 330f, 390f);
            Rect collectionRect = new Rect(
                body.x,
                body.y,
                body.width - detailWidth - 12f,
                body.height);
            Rect detailRect = new Rect(
                collectionRect.xMax + 12f,
                body.y,
                detailWidth,
                body.height);

            DrawCollection(collectionRect);
            DrawDetails(detailRect);
        }

        private void DrawDivisionTabs(Rect rect)
        {
            IReadOnlyList<string> divisions =
                MaidnoidCodexCatalog.InstalledDivisions;
            if (divisions.Count == 0)
            {
                return;
            }

            float width = (rect.width - (divisions.Count - 1) * 6f)
                / divisions.Count;
            for (int index = 0; index < divisions.Count; index++)
            {
                string division = divisions[index];
                Rect tabRect = new Rect(
                    rect.x + index * (width + 6f),
                    rect.y,
                    width,
                    rect.height);
                bool selected = division == selectedDivision;
                Widgets.DrawBoxSolid(
                    tabRect,
                    selected
                        ? new Color(0.16f, 0.19f, 0.24f, 1f)
                        : new Color(0.27f, 0.22f, 0.15f, 1f));
                Widgets.DrawBox(tabRect);
                if (!selected && Mouse.IsOver(tabRect))
                {
                    Widgets.DrawHighlight(tabRect);
                }

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(
                    tabRect,
                    MaidnoidCodexCatalog
                        .DivisionLabelKey(division)
                        .Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                if (Widgets.ButtonInvisible(tabRect))
                {
                    selectedDivision = division;
                    selectedEntry = null;
                    collectionScroll = Vector2.zero;
                }
            }
        }

        private void DrawCollection(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(12f);
            List<MaidnoidCodexEntry> divisionEntries =
                MaidnoidCodexCatalog.Entries
                    .Where(entry => entry.DivisionId == selectedDivision)
                    .Where(entry => CurrentResearchTierFilter
                        == MaidnoidCodexResearchTier.All
                        || MaidnoidCodexCatalog.ResearchTier(entry)
                            == CurrentResearchTierFilter)
                    .ToList();
            MaidnoidCodexSortMode sortMode = CurrentSortMode;
            bool descending = CurrentSortDescending;
            divisionEntries.Sort((left, right) =>
                MaidnoidCodexCatalog.CompareWithinDivision(
                    descending ? right : left,
                    descending ? left : right,
                    sortMode));

            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(inner.x, inner.y, 64f, 24f),
                "MaidnoidCodex_Collection".Translate());
            Rect sortRect = new Rect(inner.x + 62f, inner.y, 116f, 24f);
            Text.Font = GameFont.Tiny;
            if (Widgets.ButtonText(
                sortRect,
                SortButtonLabel(sortMode, descending)))
            {
                OpenSortMenu();
            }
            int available = divisionEntries.Count(
                MaidnoidCodexUtility.IsProductionUnlocked);
            int owned = divisionEntries.Count(entry =>
                OwnedCount(entry.DefName) > 0);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(
                new Rect(inner.x, inner.y + 2f, inner.width, 22f),
                "MaidnoidCodex_Progress".Translate(
                    available,
                    divisionEntries.Count,
                    owned));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            DrawResearchTierFilters(
                new Rect(inner.x, inner.y + 28f, inner.width, 24f));
            Rect gridRect = new Rect(
                inner.x,
                inner.y + 56f,
                inner.width,
                inner.height - 56f);
            DrawGrid(gridRect, divisionEntries);
        }

        private static MaidnoidCodexSortMode CurrentSortMode =>
            MaidnoidCodexMod.Settings?.sortMode
            ?? MaidnoidCodexSettings.DefaultSortMode();

        private static bool CurrentSortDescending =>
            MaidnoidCodexMod.Settings?.sortDescending == true;

        private static MaidnoidCodexResearchTier
            CurrentResearchTierFilter =>
                MaidnoidCodexMod.Settings?.researchTierFilter
                ?? MaidnoidCodexResearchTier.All;

        private void OpenSortMenu()
        {
            var options = new List<FloatMenuOption>
            {
                SortOption(MaidnoidCodexSortMode.Bandwidth),
                SortOption(MaidnoidCodexSortMode.Name)
            };
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private FloatMenuOption SortOption(MaidnoidCodexSortMode mode)
        {
            bool selected = CurrentSortMode == mode;
            string label = SortModeLabel(mode);
            if (selected)
            {
                label += CurrentSortDescending ? " ▲" : " ▼";
            }

            return new FloatMenuOption(
                label,
                delegate
                {
                    if (MaidnoidCodexMod.Settings == null)
                    {
                        return;
                    }

                    if (MaidnoidCodexMod.Settings.sortMode == mode)
                    {
                        MaidnoidCodexMod.Settings.sortDescending =
                            !MaidnoidCodexMod.Settings.sortDescending;
                    }
                    else
                    {
                        MaidnoidCodexMod.Settings.sortMode = mode;
                        MaidnoidCodexMod.Settings.sortDescending = false;
                    }
                    MaidnoidCodexMod.Settings.Write();
                    collectionScroll = Vector2.zero;
                });
        }

        private static string SortButtonLabel(
            MaidnoidCodexSortMode mode,
            bool descending)
        {
            return SortModeLabel(mode) + (descending ? " ▲" : " ▼");
        }

        private static string SortModeLabel(MaidnoidCodexSortMode mode)
        {
            switch (mode)
            {
                case MaidnoidCodexSortMode.Bandwidth:
                    return "MaidnoidCodex_SortBandwidth".Translate();
                case MaidnoidCodexSortMode.Name:
                    return "MaidnoidCodex_SortName".Translate();
                default:
                    return "MaidnoidCodex_SortName".Translate();
            }
        }

        private void DrawResearchTierFilters(Rect rect)
        {
            MaidnoidCodexResearchTier[] tiers =
            {
                MaidnoidCodexResearchTier.All,
                MaidnoidCodexResearchTier.Basic,
                MaidnoidCodexResearchTier.Standard,
                MaidnoidCodexResearchTier.High,
                MaidnoidCodexResearchTier.Ultra
            };

            const float gap = 6f;
            float width = (rect.width - gap * (tiers.Length - 1))
                / tiers.Length;
            for (int index = 0; index < tiers.Length; index++)
            {
                MaidnoidCodexResearchTier tier = tiers[index];
                Rect buttonRect = new Rect(
                    rect.x + index * (width + gap),
                    rect.y,
                    width,
                    rect.height);
                bool selected = CurrentResearchTierFilter == tier;
                if (selected)
                {
                    Widgets.DrawHighlightSelected(buttonRect);
                }
                else
                {
                    Widgets.DrawHighlightIfMouseover(buttonRect);
                }

                Widgets.DrawBox(buttonRect);
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(
                    buttonRect,
                    MaidnoidCodexCatalog
                        .ResearchTierLabelKey(tier)
                        .Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;

                if (!Widgets.ButtonInvisible(buttonRect)
                    || selected
                    || MaidnoidCodexMod.Settings == null)
                {
                    continue;
                }

                MaidnoidCodexMod.Settings.researchTierFilter = tier;
                MaidnoidCodexMod.Settings.Write();
                if (selectedEntry != null
                    && tier != MaidnoidCodexResearchTier.All
                    && MaidnoidCodexCatalog.ResearchTier(selectedEntry)
                        != tier)
                {
                    selectedEntry = null;
                }
                collectionScroll = Vector2.zero;
                detailScroll = Vector2.zero;
            }
        }

        private void DrawGrid(
            Rect rect,
            List<MaidnoidCodexEntry> entries)
        {
            if (entries.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(
                    rect,
                    "MaidnoidCodex_ResearchTierEmpty".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            int columns = Mathf.Max(
                1,
                Mathf.FloorToInt((rect.width - 16f) / (CardWidth + CardGap)));
            int rows = Mathf.CeilToInt(entries.Count / (float)columns);
            float viewHeight = Mathf.Max(
                rect.height,
                rows * (CardHeight + CardGap));
            Rect view = new Rect(0f, 0f, rect.width - 16f, viewHeight);
            Widgets.BeginScrollView(rect, ref collectionScroll, view);
            for (int index = 0; index < entries.Count; index++)
            {
                int column = index % columns;
                int row = index / columns;
                DrawCard(
                    new Rect(
                        column * (CardWidth + CardGap),
                        row * (CardHeight + CardGap),
                        CardWidth,
                        CardHeight),
                    entries[index]);
            }
            Widgets.EndScrollView();
        }

        private void DrawCard(Rect rect, MaidnoidCodexEntry entry)
        {
            int owned = OwnedCount(entry.DefName);
            MaidnoidCodexState state =
                MaidnoidCodexUtility.GetState(entry, owned);
            Color previous = GUI.color;
            Widgets.DrawBoxSolid(rect, new Color(0.08f, 0.09f, 0.11f, 0.96f));

            Rect portraitRect = new Rect(
                rect.x + 5f,
                rect.y + 5f,
                rect.width - 10f,
                rect.height - 34f);
            Texture2D texture = entry.Portrait;
            if (texture != null)
            {
                GUI.color = PortraitColor(state);
                GUI.DrawTexture(
                    portraitRect,
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
            }

            GUI.color = Color.white;
            Rect labelRect = new Rect(
                rect.x + 3f,
                rect.yMax - 27f,
                rect.width - 6f,
                24f);
            Widgets.DrawBoxSolid(labelRect, new Color(0f, 0f, 0f, 0.72f));
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(
                labelRect,
                entry.Label.ToString()
                    + (owned > 1 ? " ×" + owned : string.Empty));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            if (!entry.SerialCode.NullOrEmpty())
            {
                GUI.color = Color.white;
                Text.Font = GameFont.Tiny;
                Widgets.Label(
                    new Rect(rect.x + 5f, rect.y + 4f, 58f, 20f),
                    entry.SerialCode);
                Text.Font = GameFont.Small;
            }

            DrawStateBadge(rect, state);

            if (ReferenceEquals(selectedEntry, entry))
            {
                GUI.color = SelectedBorderColor(state);
                Widgets.DrawBox(rect, 2);
            }

            GUI.color = previous;
            if (Widgets.ButtonInvisible(rect))
            {
                selectedEntry = entry;
                detailScroll = Vector2.zero;
            }

            TooltipHandler.TipRegion(
                rect,
                StateLabel(entry, state, owned));
        }

        private void DrawDetails(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(16f);
            if (selectedEntry == null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(
                    inner,
                    "MaidnoidCodex_SelectEntry".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            int owned = OwnedCount(selectedEntry.DefName);
            MaidnoidCodexState state =
                MaidnoidCodexUtility.GetState(selectedEntry, owned);
            float portraitHeight = 210f;
            Texture2D texture = selectedEntry.Portrait;
            if (texture != null)
            {
                Color previous = GUI.color;
                GUI.color = PortraitColor(state);
                GUI.DrawTexture(
                    new Rect(inner.x, inner.y, inner.width, portraitHeight),
                    texture,
                    ScaleMode.ScaleToFit,
                    true);
                GUI.color = previous;
            }

            float textY = inner.y + portraitHeight + 8f;
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(inner.x, textY, inner.width, 32f),
                selectedEntry.Label.ToString());
            Text.Font = GameFont.Small;
            textY += 34f;

            string status = StateLabel(selectedEntry, state, owned);
            string description = selectedEntry.Description;
            string summary = SummaryBlock(selectedEntry);
            string body = summary.NullOrEmpty()
                ? status + "\n\n" + description
                : status + "\n\n" + summary
                    + "\n\n" + description;
            const float infoButtonHeight = 34f;
            const float infoButtonGap = 8f;
            float scrollHeight = inner.yMax - textY;
            scrollHeight -= infoButtonHeight + infoButtonGap;

            float viewHeight = Mathf.Max(
                scrollHeight,
                Text.CalcHeight(body, inner.width - 18f) + 8f);
            Rect scrollRect = new Rect(
                inner.x,
                textY,
                inner.width,
                scrollHeight);
            Rect viewRect = new Rect(0f, 0f, inner.width - 18f, viewHeight);
            Widgets.BeginScrollView(scrollRect, ref detailScroll, viewRect);
            Widgets.Label(viewRect, body);
            Widgets.EndScrollView();

            if (Widgets.ButtonImageWithBG(
                    new Rect(
                        inner.x,
                        inner.yMax - infoButtonHeight,
                        infoButtonHeight,
                        infoButtonHeight),
                    TexButton.Info))
            {
                OpenInformation(selectedEntry);
            }
            Rect infoLabelRect = new Rect(
                inner.x + infoButtonHeight + 6f,
                inner.yMax - infoButtonHeight,
                inner.width - infoButtonHeight - 6f,
                infoButtonHeight);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(
                infoLabelRect,
                "MaidnoidCodex_Information".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(infoLabelRect))
            {
                OpenInformation(selectedEntry);
            }
        }

        private void RefreshSnapshot()
        {
            ownedCounts = MaidnoidCodexUtility.SnapshotOwnedCounts();
        }

        private int OwnedCount(string defName)
        {
            return ownedCounts.TryGetValue(defName, out int count)
                ? count
                : 0;
        }

        private static Color PortraitColor(MaidnoidCodexState state)
        {
            switch (state)
            {
                case MaidnoidCodexState.ProductionUnlocked:
                    return ProductionColor;
                case MaidnoidCodexState.Owned:
                    return OwnedColor;
                default:
                    return UnresearchedColor;
            }
        }

        private static Color SelectedBorderColor(MaidnoidCodexState state)
        {
            switch (state)
            {
                case MaidnoidCodexState.ProductionUnlocked:
                    return ProductionBorder;
                case MaidnoidCodexState.Owned:
                    return OwnedBorder;
                default:
                    return new Color(0.45f, 0.45f, 0.45f, 1f);
            }
        }

        private static void DrawStateBadge(
            Rect cardRect,
            MaidnoidCodexState state)
        {
            string symbol;
            Color color;
            if (state == MaidnoidCodexState.Owned)
            {
                symbol = "●";
                color = OwnedBorder;
            }
            else if (state == MaidnoidCodexState.ProductionUnlocked)
            {
                symbol = "◆";
                color = ProductionBorder;
            }
            else
            {
                return;
            }

            Color previous = GUI.color;
            GUI.color = color;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(
                new Rect(cardRect.xMax - 22f, cardRect.y + 2f, 20f, 20f),
                symbol);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            GUI.color = previous;
        }

        // 도감은 기체 종류를 설명하는 자료이므로 항상 ThingDef 정보를 연다.
        // 보유 중인 개체를 넘기면 그 개체의 현재 상태(부상·장비 등)가 떠서 도감의 맥락과 어긋난다.
        private static void OpenInformation(MaidnoidCodexEntry entry)
        {
            Find.WindowStack.Add(new Dialog_InfoCard(entry.ThingDef));
        }

        private static string StateLabel(
            MaidnoidCodexEntry entry,
            MaidnoidCodexState state,
            int owned)
        {
            switch (state)
            {
                case MaidnoidCodexState.Owned:
                    return "MaidnoidCodex_StateOwned"
                        .Translate(owned);
                case MaidnoidCodexState.ProductionUnlocked:
                    return "MaidnoidCodex_StateProduction"
                        .Translate();
                default:
                    if (entry.ProductionRecipe == null)
                    {
                        return "MaidnoidCodex_StateNoProduction".Translate();
                    }

                    return "MaidnoidCodex_StateUnresearched".Translate(
                        MaidnoidCodexUtility.RequiredResearchLabel(entry));
            }
        }

        // 한눈에 보는 요약 세 줄. 스탯 전체는 아래 `기체 정보 열기`가 담당하므로 여기서는
        // 도감에서 실제로 비교하게 되는 값만 남긴다. 값이 없는 줄은 아예 빼서 빈 항목을 만들지 않는다.
        private static string SummaryBlock(MaidnoidCodexEntry entry)
        {
            ThingDef def = entry?.ThingDef;
            if (def == null)
            {
                return null;
            }

            var lines = new List<string>();

            List<WorkTypeDef> works = def.race?.mechEnabledWorkTypes;
            if (!works.NullOrEmpty())
            {
                lines.Add("MaidnoidCodex_SummaryWork".Translate(
                    works
                        .Select(work => (work.labelShort.NullOrEmpty()
                            ? work.label
                            : work.labelShort).CapitalizeFirst())
                        .ToCommaList()));
            }

            float bandwidth = def.GetStatValueAbstract(StatDefOf.BandwidthCost);
            if (bandwidth > 0f)
            {
                lines.Add("MaidnoidCodex_SummaryBandwidth".Translate(
                    bandwidth.ToString("0.##")));
            }

            List<IngredientCount> ingredients =
                entry.ProductionRecipe?.ingredients;
            if (!ingredients.NullOrEmpty())
            {
                lines.Add("MaidnoidCodex_SummaryMaterials".Translate(
                    ingredients
                        .Select(ingredient => ingredient.SummaryFilterFirst)
                        .ToCommaList()));
            }

            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }
    }
}
