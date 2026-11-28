using UnityEngine;
using Verse;

namespace MechSkillGrowth
{
    public sealed class MechSkillGrowthSettings : ModSettings
    {
        public float experienceFactor = 1f;
        public bool levelUpMessages = true;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref experienceFactor, "experienceFactor", 1f);
            Scribe_Values.Look(ref levelUpMessages, "levelUpMessages", true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                experienceFactor = Mathf.Clamp(experienceFactor, 0.25f, 4f);
            }
        }
    }

    public sealed class MechSkillGrowthMod : Mod
    {
        public static MechSkillGrowthSettings Settings { get; private set; }

        public MechSkillGrowthMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<MechSkillGrowthSettings>();
        }

        public override string SettingsCategory()
        {
            return "MechSkillGrowth_ModName".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.Label("MechSkillGrowth_Settings_XpRate".Translate(Settings.experienceFactor.ToStringPercent()));
            Settings.experienceFactor = listing.Slider(Settings.experienceFactor, 0.25f, 4f);
            listing.Gap();
            listing.CheckboxLabeled(
                "MechSkillGrowth_Settings_LevelUpMessages".Translate(),
                ref Settings.levelUpMessages,
                "MechSkillGrowth_Settings_LevelUpMessagesDesc".Translate());
            listing.End();
        }
    }
}
