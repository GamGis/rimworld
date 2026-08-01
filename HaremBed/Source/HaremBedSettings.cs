using UnityEngine;
using Verse;

namespace HaremBed
{
    public class HaremBedSettings : ModSettings
    {
        public const int DefaultCapacity = 8;
        public const int MinCapacity = 2;
        public const int MaxCapacity = 20;

        public int capacity = DefaultCapacity;

        public int Capacity => Mathf.Clamp(capacity, MinCapacity, MaxCapacity);

        public override void ExposeData()
        {
            Scribe_Values.Look(ref capacity, "capacity", DefaultCapacity);
            capacity = Mathf.Clamp(capacity, MinCapacity, MaxCapacity);
        }
    }

    public class HaremBedSettingsMod : Mod
    {
        internal static HaremBedSettings Settings;

        public HaremBedSettingsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<HaremBedSettings>();
        }

        public override string SettingsCategory()
        {
            return "HaremBed_SettingsCategory".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            float selected = listing.Slider(Settings.Capacity,
                HaremBedSettings.MinCapacity, HaremBedSettings.MaxCapacity);
            Settings.capacity = Mathf.RoundToInt(selected);
            listing.Label("HaremBed_CapacityLabel".Translate(Settings.Capacity));
            listing.Gap(6f);
            listing.Label("HaremBed_CapacityDesc".Translate());

            listing.End();
        }

        public override void WriteSettings()
        {
            Settings.capacity = Settings.Capacity;
            base.WriteSettings();
        }
    }
}
