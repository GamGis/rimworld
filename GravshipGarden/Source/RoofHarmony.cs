using System.Collections.Generic;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // ============================================================
    // 자연 조화 — 천장 아래에서도 특수 나무를 심을 수 있게
    //
    // [문제]
    //   중력부양선 안에 정원을 꾸미는 것이 이 모드의 컨셉인데,
    //   영혼나무 등을 실내에 심으면 "지붕에 막힘" 이라며 거부당한다.
    //
    // [원인 — 디컴파일로 확인]
    //   PlantProperties.interferesWithRoof 플래그 하나가 지붕을 막는다.
    //   그런데 이 플래그를 보는 곳이 여러 갈래다:
    //     · 씨앗   : CompPlantable.CanPlantAt
    //     · 파종   : WorkGiver_GrowerSow
    //     · 이식   : Designator_Replant / WorkGiver_Replant / JobDriver_Replant(매틱 FailOn)
    //     · 지붕건설: RoofUtility / Designator_AreaBuildRoof / Command_SetPlantToGrow
    //   전부 "배치·지붕 상호작용" 판정이며, 성장·명상·야생 생성·렌더링과는 무관하다.
    //
    // [해결 — 방식 변경 이력]
    //   예전엔 CompPlantable.CanPlantAt 만 Harmony 로 감싸 그 순간에만 플래그를 내렸다.
    //   → 씨앗 심기는 됐지만 "파낸 나무 이식"은 별도 경로라 여전히 막혔고,
    //     특히 JobDriver_Replant 의 FailOn 은 매 틱 평가되는 람다라 임시 플래그로는 못 잡았다.
    //   그래서 연구 상태에 맞춰 def 값 자체를 세팅하는 방식으로 바꿨다.
    //   interferesWithRoof 가 순수 배치 판정 플래그임을 전수 확인했으므로 부작용이 없고,
    //   씨앗·파종·이식·지붕건설 전 경로를 한 번에, 비동기 문제 없이 커버한다.
    //
    // [연구 게이트]
    //   "자연 조화"(GG_HarmonicMeditation) 연구를 마쳐야 풀린다.
    //   세이브마다 연구 상태가 다르므로 게임 로드 시(FinalizeInit)와, 연구가 중간에
    //   완료되는 경우를 위해 주기적으로(2500틱) 현재 게임 기준으로 다시 적용한다.
    //
    // [남는 조건]
    //   지붕이 열렸다고 공짜는 아니다. 실내에서 자라려면 여전히 광량(태양등)과 온도가 필요하다.
    // ============================================================

    [DefOf]
    public static class GG_HarmonyDefOf
    {
        public static ResearchProjectDef GG_HarmonicMeditation;

        static GG_HarmonyDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(GG_HarmonyDefOf)); }
    }

    public static class RoofHarmonyUtil
    {
        // 지붕 제약을 풀어줄 특수 나무들 (DLC 가 없으면 def 자체가 없어 자동 무해)
        private static readonly string[] SpecialTreeNames =
        {
            "Plant_TreeAnima",       // 영혼나무 (Ideology)
            "Plant_TreeGauranlen",   // 요정나무 (Ideology)
            "Plant_TreePolux",       // 정화나무 (Biotech)
            "Plant_TreeHarbinger",   // 하빈저나무 (Anomaly)
            "Plant_TreeArchean",     // 시생나무 (Odyssey)
        };

        private static List<PlantProperties> targets;

        public static bool HarmonyResearched =>
            GG_HarmonyDefOf.GG_HarmonicMeditation != null
            && GG_HarmonyDefOf.GG_HarmonicMeditation.IsFinished;

        private static List<PlantProperties> Targets
        {
            get
            {
                if (targets == null)
                {
                    targets = new List<PlantProperties>();
                    foreach (string n in SpecialTreeNames)
                    {
                        ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                        if (d?.plant != null)
                        {
                            targets.Add(d.plant);
                        }
                    }
                }

                return targets;
            }
        }

        // 현재 게임의 연구 상태에 맞춰 지붕 제약을 적용(연구 완료 시 해제)/복구한다.
        public static void Apply()
        {
            bool allowUnderRoof = HarmonyResearched;
            List<PlantProperties> list = Targets;
            for (int i = 0; i < list.Count; i++)
            {
                list[i].interferesWithRoof = !allowUnderRoof;
            }
        }
    }

    // GameComponent 는 (Game) 생성자를 가지면 RimWorld 가 게임마다 자동 인스턴스화한다.
    public class GameComponent_RoofHarmony : GameComponent
    {
        private bool hasApplied;
        private bool lastResearched;

        public GameComponent_RoofHarmony(Game game) { }

        public override void FinalizeInit()
        {
            RoofHarmonyUtil.Apply();
            lastResearched = RoofHarmonyUtil.HarmonyResearched;
            hasApplied = true;
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 2500 != 0)
            {
                return;
            }

            // 연구가 중간에 완료/변경된 경우에만 다시 적용한다.
            bool now = RoofHarmonyUtil.HarmonyResearched;
            if (!hasApplied || now != lastResearched)
            {
                RoofHarmonyUtil.Apply();
                lastResearched = now;
                hasApplied = true;
            }
        }
    }
}
