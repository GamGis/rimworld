using UnityEngine;
using Verse;

namespace MechLovers
{
    public class MechLoversSettings : ModSettings
    {
        public bool personalitiesEnabled = true;
        public bool personaRerollEnabled = true;   // 인격 재부여/부여 허용

        // 메카가 바닐라 사회 상호작용(잡담/대화)에 참여할지 여부.
        //   이것이 켜져 있어야 함께 지내며 의견(opinion)이 쌓이고,
        //   각성과 고백이 의미를 갖는다.
        //   메카를 아주 많이 굴리는 플레이에서는 상호작용 대상 자체가 늘어나므로,
        //   성능이 신경 쓰인다면 끌 수 있게 한다.
        public bool mechSocialEnabled = true;

        // 기본 체급 제한(Light/Medium)을 넘어 Heavy/UltraHeavy도 충전 침대에 허용한다.
        // 큰 기체의 시각적 겹침을 감수하는 사용자 선택이므로 기본값은 꺼 둔다.
        public bool allowAllMechWeightClassesInChargingBed = false;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref personalitiesEnabled, "personalitiesEnabled", true);
            Scribe_Values.Look(ref personaRerollEnabled, "personaRerollEnabled", true);
            Scribe_Values.Look(ref mechSocialEnabled, "mechSocialEnabled", true);
            Scribe_Values.Look(
                ref allowAllMechWeightClassesInChargingBed,
                "allowAllMechWeightClassesInChargingBed",
                false);
            base.ExposeData();
        }
    }

    public class MechLoversMod : Mod
    {
        public static MechLoversSettings Settings;

        public MechLoversMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<MechLoversSettings>();
        }

        public static bool PersonalitiesOn =>
            Settings != null && Settings.personalitiesEnabled;

        // 인격 재부여기/부여기 사용 허용 여부
        public static bool PersonaRerollOn =>
            Settings != null && Settings.personaRerollEnabled;

        // 메카 사회 상호작용 허용 여부 (끄면 잡담/대화가 일어나지 않는다)
        public static bool MechSocialOn =>
            Settings == null || Settings.mechSocialEnabled;

        public static bool AllMechWeightClassesInChargingBedOn =>
            Settings != null && Settings.allowAllMechWeightClassesInChargingBed;

        // 설정 목록에 뜨는 이름. 하드코딩하면 한국어 게임에서도 영어로 나오므로 번역 키를 쓴다.
        public override string SettingsCategory() => "MechLovers_ModName".Translate();

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard l = new Listing_Standard();
            l.Begin(inRect);
            l.CheckboxLabeled(
                "MechLovers_Setting_Personalities".Translate(),
                ref Settings.personalitiesEnabled,
                "MechLovers_Setting_Personalities_Tip".Translate());
            l.CheckboxLabeled(
                "MechLovers_Setting_PersonaReroll".Translate(),
                ref Settings.personaRerollEnabled,
                "MechLovers_Setting_PersonaReroll_Tip".Translate());

            l.GapLine();
            l.CheckboxLabeled(
                "MechLovers_Setting_MechSocial".Translate(),
                ref Settings.mechSocialEnabled,
                "MechLovers_Setting_MechSocial_Tip".Translate());

            l.GapLine();
            l.CheckboxLabeled(
                "MechLovers_Setting_AllChargingBedWeightClasses".Translate(),
                ref Settings.allowAllMechWeightClassesInChargingBed,
                "MechLovers_Setting_AllChargingBedWeightClasses_Tip".Translate());
            l.End();
            Settings.Write();
        }
    }
}
