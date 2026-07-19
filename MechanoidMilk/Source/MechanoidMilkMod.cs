using UnityEngine;
using Verse;

namespace MechanoidMilk
{
    public class MechanoidMilkSettings : ModSettings
    {
        // Global multipliers (1.0 = default)
        public static float milkAmountMult = 1.0f;
        public static float intervalMult = 1.0f;

        // 메카노이드 아기 모드 호환 옵션 — 출산 경험 있는 메카만 착유 가능
        // (메카노이드 아기 모드가 활성화된 경우에만 적용됨)
        public static bool requireMotherhood = false;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref milkAmountMult, "milkAmountMult", 1.0f);
            Scribe_Values.Look(ref intervalMult, "intervalMult", 1.0f);
            Scribe_Values.Look(ref requireMotherhood, "requireMotherhood", false);
        }
    }

    public class MechanoidMilkMod : Mod
    {
        public static MechanoidMilkMod Instance;
        public MechanoidMilkSettings settings;

        public MechanoidMilkMod(ModContentPack content) : base(content)
        {
            Instance = this;
            settings = GetSettings<MechanoidMilkSettings>();
            Log.Message("[MechanoidMilk] Mod loaded.");
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("MechMilk_SettingsTitle".Translate());
            listing.GapLine();

            // === Global Sliders ===
            listing.Label("MechMilk_IntervalMult".Translate(
                (MechanoidMilkSettings.intervalMult * 100f).ToString("F0")));
            MechanoidMilkSettings.intervalMult = listing.Slider(
                MechanoidMilkSettings.intervalMult, 0.1f, 3.0f);

            listing.Label("MechMilk_AmountMult".Translate(
                (MechanoidMilkSettings.milkAmountMult * 100f).ToString("F0")));
            MechanoidMilkSettings.milkAmountMult = listing.Slider(
                MechanoidMilkSettings.milkAmountMult, 0.5f, 5.0f);

            listing.GapLine();

            // === 메카노이드 아기 모드 호환 옵션 (메카아기 활성화 시만 표시) ===
            if (MechBabyCompat.IsMechBabyLoaded)
            {
                listing.Label("MechMilk_MechBabyCompat".Translate());
                bool requireMotherhood = MechanoidMilkSettings.requireMotherhood;
                listing.CheckboxLabeled(
                    "MechMilk_RequireMotherhood".Translate(),
                    ref requireMotherhood,
                    "MechMilk_RequireMotherhood_Tooltip".Translate());
                MechanoidMilkSettings.requireMotherhood = requireMotherhood;
                listing.GapLine();
            }

            // === Registered Mechanoid List ===
            listing.Label("MechMilk_RegisteredInfo".Translate());
            listing.Gap(8f);

            foreach (MilkEntry entry in MilkRegistry.AllEntries)
            {
                ThingDef mechDef = DefDatabase<ThingDef>.GetNamedSilentFail(entry.mechDefName);
                string mechLabel = mechDef?.label?.CapitalizeFirst() ?? entry.mechDefName;

                ThingDef milkDef = entry.MilkDef;
                string milkLabel = milkDef?.label?.CapitalizeFirst() ?? entry.milkDefName;

                float intervalDays = (float)entry.EffectiveIntervalTicks / 60000f;

                listing.Label($"  • {mechLabel} → {milkLabel} (x{entry.EffectiveMilkAmount}, {intervalDays:F1}" +
                    "MechMilk_Days".Translate() + ")");
            }
            listing.End();
        }

        public override string SettingsCategory()
        {
            return "MechMilk_ModName".Translate();
        }
    }
}
