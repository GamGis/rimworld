using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace CozyCompanions
{
    public class CozyCompanionsSettings : ModSettings
    {
        // ── 마스코트별 등장 ON/OFF ──
        public Dictionary<string, bool> mascotEnabled = new Dictionary<string, bool>();

        // ── 단계별 무드 수치 ──
        // index 0 = 단독(1마리), 1 = 2마리, 2 = 3마리, ... 6 = 7마리(전원)
        // 기본값: 1, 3, 5, 6, 8, 10, 12
        public List<float> moodByCount = new List<float>();

        // 기본 무드 테이블 (11마리 체제)
        // 1마리 +1 / 2 +2 / 3 +3 / 4 +4 / 5 +5 / 6 +6 / 7 +7 / 8 +8 / 9 +9 / 10 +10 / 11 +12
        public static readonly float[] DefaultMood = { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 12f };

        public CozyCompanionsSettings()
        {
            InitDefaults();
        }

        private void InitDefaults()
        {
            for (int i = 0; i < CozyMascotRegistry.Mascots.Count; i++)
            {
                string defName = CozyMascotRegistry.Mascots[i].defName;
                if (!mascotEnabled.ContainsKey(defName))
                    mascotEnabled[defName] = true;
            }

            while (moodByCount.Count < DefaultMood.Length)
            {
                moodByCount.Add(DefaultMood[moodByCount.Count]);
            }
        }

        public bool IsEnabled(string defName)
        {
            bool val;
            if (mascotEnabled.TryGetValue(defName, out val))
                return val;
            return true;
        }

        public float GetMoodForCount(int count)
        {
            if (count <= 0) return 0f;
            int idx = count - 1;
            if (idx >= moodByCount.Count) idx = moodByCount.Count - 1;
            return moodByCount[idx];
        }

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref mascotEnabled, "mascotEnabled", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref moodByCount, "moodByCount", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (mascotEnabled == null)
                    mascotEnabled = new Dictionary<string, bool>();
                if (moodByCount == null)
                    moodByCount = new List<float>();

                // 마스코트 수가 변경되면 무드 테이블 전체 리셋
                if (moodByCount.Count != DefaultMood.Length)
                {
                    moodByCount.Clear();
                }

                InitDefaults();
            }
        }
    }

    public class CozyCompanionsMod_Settings : Mod
    {
        public static CozyCompanionsSettings Settings { get; private set; }

        // 스크롤 위치
        private Vector2 scrollPosition = Vector2.zero;

        public CozyCompanionsMod_Settings(ModContentPack content) : base(content)
        {
            Settings = GetSettings<CozyCompanionsSettings>();
        }

        public override string SettingsCategory()
        {
            return "Cozy Companions";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            // 내부 컨텐츠 높이 계산
            int mascotCount = CozyMascotRegistry.Mascots.Count;
            // 헤더(30) + GapLine(12) + 체크박스(24*7) + GapLine(12) + 헤더(30) + Gap(4)
            // + 슬라이더(레이블24 + 슬라이더28 = 52 per) * 7 + GapLine(12) + 버튼(30) + 여유(40)
            float contentHeight = 30f + 12f + (mascotCount * 26f) + 12f
                                + 30f + 4f + (mascotCount * 56f) + 12f + 35f + 40f;

            Rect viewRect = new Rect(0f, 0f, inRect.width - 16f, contentHeight);
            Widgets.BeginScrollView(inRect, ref scrollPosition, viewRect);

            Listing_Standard listing = new Listing_Standard();
            listing.Begin(viewRect);

            // ── 섹션 1: 마스코트 등장 ──
            Text.Font = GameFont.Medium;
            listing.Label("Cozy_Settings_MascotToggle_Header".Translate());
            Text.Font = GameFont.Small;
            listing.GapLine();

            for (int i = 0; i < mascotCount; i++)
            {
                CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.Mascots[i];
                bool enabled = Settings.IsEnabled(info.defName);
                bool newVal = enabled;
                listing.CheckboxLabeled(info.DisplayName, ref newVal);
                if (newVal != enabled)
                    Settings.mascotEnabled[info.defName] = newVal;
            }

            listing.GapLine();

            // ── 섹션 2: 단계별 무드 수치 ──
            Text.Font = GameFont.Medium;
            listing.Label("Cozy_Settings_MoodStages_Header".Translate());
            Text.Font = GameFont.Small;
            listing.Gap(4f);

            for (int i = 0; i < mascotCount; i++)
            {
                int count = i + 1;
                float curVal = Settings.moodByCount[i];

                string label = "Cozy_Settings_MoodStage".Translate(
                    count.ToString(), curVal.ToString("F0"));
                listing.Label(label);
                Settings.moodByCount[i] = Mathf.Round(listing.Slider(curVal, 0f, 20f));
            }

            listing.GapLine();

            // ── 리셋 버튼 ──
            if (listing.ButtonText("Cozy_Settings_Reset".Translate()))
            {
                Settings.mascotEnabled.Clear();
                Settings.mascotEnabled = new Dictionary<string, bool>();
                Settings.moodByCount.Clear();
                Settings.moodByCount = new List<float>();

                for (int i = 0; i < CozyMascotRegistry.Mascots.Count; i++)
                    Settings.mascotEnabled[CozyMascotRegistry.Mascots[i].defName] = true;
                for (int i = 0; i < CozyCompanionsSettings.DefaultMood.Length; i++)
                    Settings.moodByCount.Add(CozyCompanionsSettings.DefaultMood[i]);
            }

            listing.End();
            Widgets.EndScrollView();
        }
    }
}
