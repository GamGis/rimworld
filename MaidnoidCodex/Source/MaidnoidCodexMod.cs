using System;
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
