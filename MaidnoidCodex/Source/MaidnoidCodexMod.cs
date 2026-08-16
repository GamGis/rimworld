using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace MaidnoidCodex
{
    public sealed class MaidnoidCodexSettings : ModSettings
    {
        public bool showMainButton = true;
        public bool showPawnGizmo = true;
        internal MaidnoidCodexSortMode sortMode = DefaultSortMode();
        internal bool sortDescending;
        internal MaidnoidCodexResearchTier researchTierFilter =
            MaidnoidCodexResearchTier.All;

        // 개인 태그. defName -> 태그 목록.
        //
        // 세이브가 아니라 설정에 둔다. "이 기체는 나에게 누나다" 는 세이브에 속한 사실이 아니라
        // 취향이고, 새 게임을 시작해도 유지되는 편이 맞다. 상세는 MaidnoidCodexTags.cs 머리말.
        internal Dictionary<string, List<string>> personalTags =
            new Dictionary<string, List<string>>();

        // 저장용 중간 표현. 위 사전을 구분자로 이어 붙인 것이다.
        private Dictionary<string, string> personalTagsSerialized;

        internal const string TagSeparator = "|";

        internal const char TagSeparatorChar = '|';

        public override void ExposeData()
        {
            Scribe_Values.Look(
                ref showMainButton,
                "showMainButton",
                true);
            Scribe_Values.Look(
                ref showPawnGizmo,
                "showPawnGizmo",
                true);
            MaidnoidCodexSortMode defaultSortMode = DefaultSortMode();
            Scribe_Values.Look(
                ref sortMode,
                "sortMode",
                defaultSortMode);
            bool migrateResearchSort =
                sortMode == MaidnoidCodexSortMode.Research;
            if (!Enum.IsDefined(typeof(MaidnoidCodexSortMode), sortMode)
                || migrateResearchSort)
            {
                // 연구순은 단계 필터로 교체됐다. 구버전 설정은 이름순으로
                // 옮겨 저장 호환을 유지한다.
                sortMode = defaultSortMode;
            }
            Scribe_Values.Look(
                ref sortDescending,
                "sortDescending",
                false);
            if (migrateResearchSort)
            {
                sortDescending = false;
            }
            Scribe_Values.Look(
                ref researchTierFilter,
                "researchTierFilter",
                MaidnoidCodexResearchTier.All);
            if (!Enum.IsDefined(
                typeof(MaidnoidCodexResearchTier),
                researchTierFilter))
            {
                researchTierFilter = MaidnoidCodexResearchTier.All;
            }

            // 태그는 문자열 하나로 합쳐 저장한다.
            //
            // `Dictionary<string, List<string>>` 을 그대로 Scribe 에 넘기면 안 된다.
            // 사전 값 목록은 결국 `Scribe_Collections.Look(ref values, "values", mode)` 로 가고,
            // `LookMode.Deep` 은 항목이 `IExposable` 이기를 요구한다. `List<string>` 은 아니다.
            // 중첩 컬렉션을 직접 저장할 방법이 없으므로 구분자로 이어 붙인다.
            // 구분자는 `MaidnoidCodexTags.Normalize` 가 태그에서 제거하므로 충돌하지 않는다.
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                personalTagsSerialized = new Dictionary<string, string>();
                foreach (KeyValuePair<string, List<string>> pair in personalTags)
                {
                    if (pair.Value == null || pair.Value.Count == 0)
                    {
                        continue;
                    }

                    personalTagsSerialized[pair.Key] =
                        string.Join(TagSeparator, pair.Value.ToArray());
                }
            }

            Scribe_Collections.Look(
                ref personalTagsSerialized,
                "personalTags",
                LookMode.Value,
                LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                personalTags = new Dictionary<string, List<string>>();
                if (personalTagsSerialized != null)
                {
                    foreach (KeyValuePair<string, string> pair
                             in personalTagsSerialized)
                    {
                        if (pair.Key.NullOrEmpty() || pair.Value.NullOrEmpty())
                        {
                            continue;
                        }

                        personalTags[pair.Key] = pair.Value
                            .Split(TagSeparatorChar)
                            .Select(tag => tag.Trim())
                            .Where(tag => tag.Length > 0)
                            .ToList();
                    }
                }
            }
        }

        internal static MaidnoidCodexSortMode DefaultSortMode()
        {
            return MaidnoidCodexSortMode.Name;
        }
    }

    public sealed class MaidnoidCodexMod : Mod
    {
        internal static MaidnoidCodexSettings Settings { get; private set; }

        public MaidnoidCodexMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<MaidnoidCodexSettings>();
        }

        // 태그 편집은 설정 창 밖(도감)에서 일어나므로 저장을 직접 불러야 한다.
        internal static void SaveSettings()
        {
            LoadedModManager.GetMod<MaidnoidCodexMod>()?.WriteSettings();
        }

        public override string SettingsCategory()
        {
            return "MaidnoidCodex_SettingsCategory".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled(
                "MaidnoidCodex_SettingsMainButton".Translate(),
                ref Settings.showMainButton);
            listing.CheckboxLabeled(
                "MaidnoidCodex_SettingsPawnGizmo".Translate(),
                ref Settings.showPawnGizmo);

            if (MaidnoidCodexRuntime.MaidnoidAdventuresActive
                && !MaidnoidCodexRuntime.EnabledForCurrentGame)
            {
                listing.GapLine();
                Color previous = GUI.color;
                GUI.color = Color.gray;
                listing.Label("MaidnoidCodex_SettingsDormant".Translate());
                GUI.color = previous;
            }

            listing.End();
            base.DoSettingsWindowContents(inRect);
        }
    }
}
