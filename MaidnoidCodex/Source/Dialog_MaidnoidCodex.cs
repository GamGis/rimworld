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
        private string searchQuery = string.Empty;
        private string tagInput = string.Empty;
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
            bool allDivisions =
                selectedDivision == MaidnoidCodexCatalog.AllDivisionId;
            List<MaidnoidCodexEntry> divisionEntries =
                MaidnoidCodexCatalog.Entries
                    .Where(entry => allDivisions
                        || entry.DivisionId == selectedDivision)
                    .Where(entry => CurrentResearchTierFilter
                        == MaidnoidCodexResearchTier.All
                        || MaidnoidCodexCatalog.ResearchTier(entry)
                            == CurrentResearchTierFilter)
                    .Where(entry =>
                        MaidnoidCodexTags.MatchesSearch(entry, searchQuery))
                    .ToList();
            MaidnoidCodexSortMode sortMode = CurrentSortMode;
            bool descending = CurrentSortDescending;
            divisionEntries.Sort((left, right) =>
            {
                int result = MaidnoidCodexCatalog.CompareWithinDivision(
                    descending ? right : left,
                    descending ? left : right,
                    sortMode);

                // 전체 탭은 선택한 정렬을 그대로 따르되, 값이 같으면 사단 순으로 묶는다.
                // 사단으로 먼저 묶어 버리면 "대역폭 높은 순"으로 봐도 사단별 토막이 나서
                // 정렬 자체가 무의미해진다.
                if (result == 0 && allDivisions)
                {
                    result = MaidnoidCodexCatalog.CompareDivisionOrder(
                        left, right);
                }

                return result;
            });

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

            // 배양 레시피가 아예 없는 목록에서는 "배양 가능 0/N" 이 뜻이 없다.
            // 특수 탭이 대표적이다. 그 기체들은 서사나 특수 경로로만 오므로
            // 0 은 진행이 덜 됐다는 뜻이 아니라 애초에 해당 없다는 뜻이다.
            // 탭 이름으로 판단하지 않고 목록의 내용으로 판단한다. 특수 목록에
            // 배양 가능한 기체가 섞여 있으면 그때는 그대로 보여 주는 편이 맞다.
            bool anyProducible = divisionEntries.Any(
                entry => entry?.ProductionRecipe != null);
            Text.Font = GameFont.Tiny;
            // 목록이 비었으면 진행도를 아예 그리지 않는다.
            // "보유 0/0" 은 아무 정보도 주지 않고, 가운데의 "해당하는 기체가 없습니다" 와 겹친다.
            if (divisionEntries.Count > 0)
            {
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(
                    new Rect(inner.x, inner.y + 2f, inner.width, 22f),
                    anyProducible
                        ? "MaidnoidCodex_Progress".Translate(
                            available,
                            divisionEntries.Count,
                            owned)
                        : "MaidnoidCodex_ProgressOwnedOnly".Translate(
                            owned,
                            divisionEntries.Count));
                Text.Anchor = TextAnchor.UpperLeft;
            }
            Text.Font = GameFont.Small;
            DrawResearchTierFilters(
                new Rect(inner.x, inner.y + 28f, inner.width, 24f));
            DrawSearchBar(
                new Rect(inner.x, inner.y + 56f, inner.width, 26f));
            Rect gridRect = new Rect(
                inner.x,
                inner.y + 88f,
                inner.width,
                inner.height - 88f);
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

        // 상세 창의 태그 구역. 자동 태그(회색)와 개인 태그(파랑), 그리고 입력줄.
        // 실제로 쓴 높이를 돌려주어 아래 본문이 그만큼 밀리게 한다.
        private float DrawTagSection(Rect rect, MaidnoidCodexEntry entry)
        {
            const float chipHeight = 22f;
            const float chipGap = 4f;
            const float rowGap = 3f;

            float x = rect.x;
            float y = rect.y;
            float lineHeight = 0f;

            void Chip(string text, bool personal)
            {
                float width = Text.CalcSize(text).x + 16f;
                if (x + width > rect.xMax && x > rect.x)
                {
                    x = rect.x;
                    y += chipHeight + rowGap;
                }

                Rect chip = new Rect(x, y, width, chipHeight);
                Color previous = GUI.color;
                GUI.color = personal
                    ? new Color(0.35f, 0.62f, 0.92f, 0.30f)
                    : new Color(1f, 1f, 1f, 0.10f);
                Widgets.DrawBoxSolid(chip, GUI.color);
                GUI.color = previous;

                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                Widgets.Label(chip, text);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;

                if (personal)
                {
                    // 개인 태그만 지울 수 있다. 자동 태그는 def 에서 오므로 손댈 것이 없다.
                    TooltipHandler.TipRegion(
                        chip, "MaidnoidCodex_TagRemoveTip".Translate());
                    if (Widgets.ButtonInvisible(chip))
                    {
                        MaidnoidCodexTags.RemovePersonalTag(
                            entry.DefName, text);
                    }
                }

                x += width + chipGap;
                lineHeight = chipHeight;
            }

            foreach (string tag in MaidnoidCodexTags.AutoTags(entry))
            {
                Chip(tag, false);
            }

            foreach (string tag in
                     MaidnoidCodexTags.PersonalTags(entry.DefName).ToList())
            {
                Chip(tag, true);
            }

            if (lineHeight > 0f)
            {
                y += chipHeight + rowGap;
            }

            // 입력줄. 엔터 또는 + 버튼으로 추가한다.
            Rect inputRect = new Rect(rect.x, y, rect.width - 56f, 24f);
            Rect addRect = new Rect(rect.xMax - 52f, y, 24f, 24f);
            Rect pickRect = new Rect(rect.xMax - 24f, y, 24f, 24f);

            GUI.SetNextControlName("MaidnoidCodexTagInput");
            tagInput = Widgets.TextField(inputRect, tagInput);
            if (tagInput.NullOrEmpty())
            {
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.Font = GameFont.Tiny;
                Widgets.Label(
                    new Rect(inputRect.x + 6f, inputRect.y, inputRect.width - 12f, 24f),
                    "MaidnoidCodex_TagHint".Translate());
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = previous;
            }

            bool submit =
                Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return
                    || Event.current.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == "MaidnoidCodexTagInput";

            if (Widgets.ButtonText(addRect, "+") || submit)
            {
                if (MaidnoidCodexTags.AddPersonalTag(entry.DefName, tagInput))
                {
                    tagInput = string.Empty;
                }

                if (submit)
                {
                    Event.current.Use();
                }
            }

            // 이미 쓴 태그를 고르는 목록. 같은 태그를 손으로 다시 치면 오타로 갈라진다.
            List<string> known = MaidnoidCodexTags.AllPersonalTags();
            if (Widgets.ButtonText(pickRect, "▾") && known.Count > 0)
            {
                var options = new List<FloatMenuOption>();
                foreach (string tag in known)
                {
                    string captured = tag;
                    options.Add(new FloatMenuOption(
                        captured,
                        () => MaidnoidCodexTags.AddPersonalTag(
                            entry.DefName, captured)));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            return y + 24f + 8f - rect.y;
        }

        // 이름, 일련번호, 자동 태그, 개인 태그를 한 번에 훑는 검색창.
        // 낱말을 띄어 쓰면 전부 만족하는 것만 남는다("중형 누나" 처럼 좁힐 수 있다).
        private void DrawSearchBar(Rect rect)
        {
            Rect clearRect = new Rect(rect.xMax - 24f, rect.y + 2f, 22f, 22f);
            Rect fieldRect = new Rect(
                rect.x,
                rect.y,
                rect.width - (searchQuery.NullOrEmpty() ? 0f : 28f),
                26f);

            string next = Widgets.TextField(fieldRect, searchQuery);
            if (next != searchQuery)
            {
                searchQuery = next;
            }

            if (searchQuery.NullOrEmpty())
            {
                // 빈 칸에 안내를 겹쳐 둔다. 검색창인지 알 수 있어야 한다.
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(
                    new Rect(fieldRect.x + 6f, fieldRect.y, fieldRect.width - 12f, 26f),
                    "MaidnoidCodex_SearchHint".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = previous;
            }
            else if (Widgets.ButtonText(clearRect, "x"))
            {
                searchQuery = string.Empty;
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
                MaidnoidCodexResearchTier.Ultra,
                MaidnoidCodexResearchTier.Special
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
                // 검색 때문에 비었는지, 그 분류에 원래 없는지를 구분해 준다.
                // 같은 문구를 쓰면 검색어를 지워야 한다는 것을 알아채기 어렵다.
                Widgets.Label(
                    rect,
                    searchQuery.NullOrEmpty()
                        ? "MaidnoidCodex_ResearchTierEmpty".Translate()
                        : "MaidnoidCodex_SearchEmpty".Translate());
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

            float tagHeight = DrawTagSection(
                new Rect(inner.x, textY, inner.width, 0f),
                selectedEntry);
            textY += tagHeight;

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

        // 한눈에 보는 요약. 스탯 전체는 아래 `기체 정보 열기`가 담당한다.
        //
        // 작업 종류와 대역폭은 여기서 뺐다. 태그 줄이 같은 값을 이미 보여 주기 때문이다.
        // 같은 정보를 두 곳에 두면 화면만 길어지고, 한쪽이 바뀌었을 때 어긋난다.
        // 배양 재료는 태그로 만들기에 너무 길어서 여기 남긴다.
        private static string SummaryBlock(MaidnoidCodexEntry entry)
        {
            ThingDef def = entry?.ThingDef;
            if (def == null)
            {
                return null;
            }

            var lines = new List<string>();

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
