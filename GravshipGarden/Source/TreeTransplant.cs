using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // ============================================================
    // 특수나무 이식 — 연구 게이트
    //
    // [설계]
    //  파내기/재설치 자체는 전부 바닐라가 처리한다.
    //    XML 패치로 특수나무에 minifiedDef(MinifiedTree)를 달아주면
    //    바닐라 Designator_Uninstall → MinifiedTree(InnerTree 보관) → 재설치 흐름을 탄다.
    //    성장도, 구라넬렌 연결강도/드라이어드, 아니마 영혼풀 진행도까지
    //    나무 객체가 통째로 보관되므로 전부 자동 유지된다.
    //    또한 MinifiedTree.ticksTillDeath 로 "너무 오래 들고 있으면 죽는다"는
    //    긴장감도 바닐라가 이미 제공한다.
    //
    //  이 파일이 하는 일은 하나뿐이다:
    //    "특수 수목 이식" 연구를 끝내기 전에는 특수나무를 파낼 수 없게 막는다.
    // ============================================================

    [DefOf]
    public static class GG_TransplantDefOf
    {
        public static ResearchProjectDef GG_TreeTransplant;

        static GG_TransplantDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(GG_TransplantDefOf));
        }
    }

    public static class TransplantGate
    {
        // 이식 연구가 필요한 특수나무들 (DLC 없으면 def 자체가 없으므로 자동 무해)
        private static readonly string[] SpecialTrees =
        {
            "Plant_TreeAnima",
            "Plant_TreeGauranlen",
            "Plant_TreePolux",
            "Plant_TreeHarbinger",
            "Plant_TreeArchean",
        };

        private static HashSet<ThingDef> cache;

        public static bool IsSpecialTree(ThingDef def)
        {
            if (def == null) return false;
            if (cache == null)
            {
                cache = new HashSet<ThingDef>();
                foreach (string n in SpecialTrees)
                {
                    ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                    if (d != null) cache.Add(d);
                }
            }
            return cache.Contains(def);
        }

        public static bool ResearchDone =>
            GG_TransplantDefOf.GG_TreeTransplant == null
            || GG_TransplantDefOf.GG_TreeTransplant.IsFinished;
    }

    // ---------- 연구 전에는 파내기 지정 불가 ----------
    // Designator_Uninstall.CanDesignateThing 에 Postfix 를 걸어
    // 특수나무 + 연구 미완료면 거부한다.
    [StaticConstructorOnStartup]
    public static class GG_TransplantPatches
    {
        static GG_TransplantPatches()
        {
            Harmony h = new Harmony("GG.GravshipGarden.transplant");
            try
            {
                h.Patch(
                    AccessTools.Method(typeof(Designator_Uninstall), "CanDesignateThing"),
                    postfix: new HarmonyMethod(typeof(GG_TransplantPatches),
                                               nameof(Postfix_CanDesignateThing)));
            }
            catch (System.Exception e)
            {
                Log.Error("[GravshipGarden] transplant gate patch failed: " + e);
            }
        }

        public static void Postfix_CanDesignateThing(Thing t, ref AcceptanceReport __result)
        {
            if (!__result.Accepted) return;
            if (t == null) return;
            if (!TransplantGate.IsSpecialTree(t.def)) return;
            if (TransplantGate.ResearchDone) return;

            __result = new AcceptanceReport("GG_NeedTransplantResearch".Translate());
        }
    }
}
