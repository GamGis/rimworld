using UnityEngine;
using Verse;

namespace MechBaby
{
    public class MechBabySettings : ModSettings
    {
        // IFnL(Intimacy - Friends n' Lovers)이 함께 설치됐을 때 IFnL의 메카 관계 경로를 억제할지.
        //   켜짐(기본): MechBaby가 메카 상호작용의 단일 창구가 된다. 규칙이 하나라 헷갈리지 않는다.
        //   꺼짐: IFnL의 자율 메카 관계와 우클릭 메뉴가 되살아난다. IFnL 경로는 담당 메카나이터
        //         조건도, 2인용 침대 조건도 없고 메카끼리도 성립하므로 그쪽을 원하는 플레이어를 위한 선택지다.
        public bool suppressIFnLMechPaths = true;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref suppressIFnLMechPaths, "suppressIFnLMechPaths", true);
            base.ExposeData();
        }
    }

    public class MechBabyMod : Mod
    {
        public static MechBabySettings Settings;

        public MechBabyMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<MechBabySettings>();
        }

        // 설정을 아직 못 읽은 시점에도 안전하게 기존 동작(억제)을 유지한다.
        public static bool SuppressIFnLMechPathsOn =>
            Settings == null || Settings.suppressIFnLMechPaths;

        // 설정 목록에 뜨는 이름. 하드코딩하면 한국어 게임에서도 영어로 나오므로 번역 키를 쓴다.
        public override string SettingsCategory() => "MechBaby_ModName".Translate();

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard l = new Listing_Standard();
            l.Begin(inRect);
            l.CheckboxLabeled(
                "MechBaby_Setting_SuppressIFnL".Translate(),
                ref Settings.suppressIFnLMechPaths,
                "MechBaby_Setting_SuppressIFnL_Tip".Translate());
            l.End();
            Settings.Write();
        }
    }
}
