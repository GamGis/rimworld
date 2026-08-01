using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace CozyCompanions
{
    public class CozyCompanionsSettings : ModSettings
    {
        // ── 마스코트별 등장 ON/OFF ──
        public Dictionary<string, bool> mascotEnabled = new Dictionary<string, bool>();

        // ── 단계별 무드 수치 ──
        public List<float> moodByCount = new List<float>();

        // ── 이벤트 등장 확률 ──
        public float incidentChance = DefaultIncidentChance;
        public float minRefireDays = DefaultMinRefireDays;

        // ── 전투 각성 - 림월드풍 일러스트 사용 ──
        public bool battleFormRimworldStyle = false;

        // 기본값
        public static readonly float[] DefaultMood = { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f, 13f, 14f };
        public const float DefaultIncidentChance = 0.5f;
        public const float DefaultMinRefireDays = 5f;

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
            Scribe_Values.Look(ref incidentChance, "incidentChance", DefaultIncidentChance);
            Scribe_Values.Look(ref minRefireDays, "minRefireDays", DefaultMinRefireDays);
            Scribe_Values.Look(ref battleFormRimworldStyle, "battleFormRimworldStyle", false);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (mascotEnabled == null)
                    mascotEnabled = new Dictionary<string, bool>();
                if (moodByCount == null)
                    moodByCount = new List<float>();

                // Preserve existing player adjustments when mascots are added.
                // InitDefaults adds only the newly required default entries.
                if (moodByCount.Count > DefaultMood.Length)
                {
                    moodByCount.RemoveRange(DefaultMood.Length, moodByCount.Count - DefaultMood.Length);
                }

                InitDefaults();
            }
        }

        /// <summary>
        /// 설정값을 IncidentDef에 직접 반영.
        /// IncidentDef.baseChance / minRefireDays를 런타임에 덮어쓴다.
        /// </summary>
        public void ApplyIncidentSettings()
        {
            IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail("CozyMascotArrival");
            if (def == null) return;
            def.baseChance = incidentChance;
            def.minRefireDays = minRefireDays;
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
            // 하드코딩하면 한국어 게임에서도 영어로 나오므로 번역 키를 쓴다.
            return "Cozy_ModName".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            // 내부 컨텐츠 높이 계산
            int mascotCount = CozyMascotRegistry.Mascots.Count;
            float contentHeight = 30f + 12f + (mascotCount * 26f) + 12f
                                + 30f + 4f + (mascotCount * 56f) + 12f
                                + 30f + 4f + (2 * 56f) + 12f   // 이벤트 확률 섹션
                                + 30f + 12f                    // 전투 각성 스타일 섹션
                                + 35f + 40f;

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

            // ── 섹션 3: 이벤트 등장 확률 ──
            Text.Font = GameFont.Medium;
            listing.Label("Cozy_Settings_Incident_Header".Translate());
            Text.Font = GameFont.Small;
            listing.Gap(4f);

            // 등장 확률 (0.1~3.0, 기본 0.5)
            float prevChance = Settings.incidentChance;
            string chanceLabel = "Cozy_Settings_IncidentChance".Translate(
                Settings.incidentChance.ToString("F1"));
            listing.Label(chanceLabel);
            Settings.incidentChance = Mathf.Round(listing.Slider(Settings.incidentChance, 0.1f, 3.0f) * 10f) / 10f;

            // 최소 재발동 일수 (1~30, 기본 5)
            float prevRefire = Settings.minRefireDays;
            string refireLabel = "Cozy_Settings_MinRefireDays".Translate(
                Settings.minRefireDays.ToString("F0"));
            listing.Label(refireLabel);
            Settings.minRefireDays = Mathf.Round(listing.Slider(Settings.minRefireDays, 1f, 30f));

            // 값이 변경되면 IncidentDef에 즉시 반영
            if (prevChance != Settings.incidentChance || prevRefire != Settings.minRefireDays)
            {
                Settings.ApplyIncidentSettings();
            }

            listing.GapLine();

            // ── 섹션 4: 전투 각성 스타일 ──
            bool prevRw = Settings.battleFormRimworldStyle;
            listing.CheckboxLabeled(
                "Cozy_Settings_BattleFormRW".Translate(),
                ref Settings.battleFormRimworldStyle,
                "Cozy_Settings_BattleFormRW_Tip".Translate());
            if (prevRw != Settings.battleFormRimworldStyle)
            {
                RefreshBattleFormGraphics();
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

                Settings.incidentChance = CozyCompanionsSettings.DefaultIncidentChance;
                Settings.minRefireDays = CozyCompanionsSettings.DefaultMinRefireDays;
                bool wasRw = Settings.battleFormRimworldStyle;
                Settings.battleFormRimworldStyle = false;
                Settings.ApplyIncidentSettings();
                if (wasRw)
                {
                    RefreshBattleFormGraphics();
                }
            }

            listing.End();
            Widgets.EndScrollView();
        }

        // 토글 변경 시 전투 변신 중인 마스코트의 그래픽을 즉시 갱신한다.
        private static void RefreshBattleFormGraphics()
        {
            if (Current.ProgramState != ProgramState.Playing || Find.Maps == null)
            {
                return;
            }

            foreach (Map map in Find.Maps)
            {
                IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
                if (pawns == null)
                {
                    continue;
                }

                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn pawn = pawns[i];
                    if (pawn != null && CozyMascotRegistry.IsMascot(pawn.def))
                    {
                        pawn.TryGetComp<CompCozyAppearance>()?.RefreshAppearance();
                    }
                }
            }
        }
    }
}
