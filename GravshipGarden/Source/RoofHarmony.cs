using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GravshipGarden
{
    // ============================================================
    // 자연 조화 — 천장 아래에서도 특수 나무를 심을 수 있게
    //
    // [문제]
    //   중력부양선 안에 정원을 꾸미는 것이 이 모드의 컨셉인데,
    //   영혼나무를 실내에 심으면 "지붕에 막힘" 이라며 거부당한다.
    //
    // [원인 — 디컴파일로 확인]
    //   CompPlantable.CanPlantAt(IntVec3 cell, Map map) 의 흐름:
    //       plantDefToSpawn.plant.interferesWithRoof  →  cell.Roofed()  →  거부
    //   광량도 온도도 아니고, PlantProperties.interferesWithRoof 라는
    //   플래그 하나가 지붕을 막고 있다.
    //
    // [해결]
    //   XML 로 interferesWithRoof 를 꺼버리면 간단하지만, 그러면
    //   연구와 무관하게 처음부터 아무 데나 심을 수 있게 된다.
    //   "자연 조화" 연구를 마쳐야 비로소 천장 아래에서도 뿌리내린다 —
    //   그것이 이 연구의 서사에 맞다.
    //
    //   그래서 XML 은 바닐라 그대로 두고,
    //   판정이 이루어지는 그 순간에만 플래그를 잠시 내렸다가 되돌린다.
    //     Prefix  : 연구가 끝났으면 interferesWithRoof = false 로 잠시 바꾼다
    //     Finalizer: 예외가 나든 말든 반드시 원래 값으로 되돌린다
    //
    //   이 방식이면 다른 모드나 바닐라의 def 값을 영구히 바꾸지 않는다.
    //
    // [남는 조건]
    //   지붕이 열렸다고 공짜는 아니다.
    //   실내에서 자라려면 여전히 광량(태양등)과 온도가 필요하다.
    //   정원을 제대로 갖추라는 조건은 그대로 남는다.
    // ============================================================

    [DefOf]
    public static class GG_HarmonyDefOf
    {
        public static ResearchProjectDef GG_HarmonicMeditation;

        static GG_HarmonyDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(GG_HarmonyDefOf)); }
    }

    public static class RoofHarmonyUtil
    {
        // 자연 조화 연구가 끝났는가
        public static bool HarmonyResearched =>
            GG_HarmonyDefOf.GG_HarmonicMeditation != null
            && GG_HarmonyDefOf.GG_HarmonicMeditation.IsFinished;

        // 지붕 제약을 풀어줄 특수 나무들
        // (DLC 가 없으면 def 자체가 없으므로 자동으로 무해하다)
        private static readonly string[] SpecialTreeNames =
        {
            "Plant_TreeAnima",       // 영혼나무
            "Plant_TreeGauranlen",   // 요정나무
            "Plant_TreePolux",       // 정화나무
            "Plant_TreeHarbinger",   // 하빈저나무
            "Plant_TreeArchean",     // 시생나무
        };

        private static HashSet<ThingDef> cache;

        public static bool IsSpecialTree(ThingDef def)
        {
            if (def == null) return false;
            if (cache == null)
            {
                cache = new HashSet<ThingDef>();
                foreach (string n in SpecialTreeNames)
                {
                    ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                    if (d != null) cache.Add(d);
                }
            }
            return cache.Contains(def);
        }
    }

    // ---------- 심기 판정 동안만 지붕 제약을 내린다 ----------
    //   instance AcceptanceReport CompPlantable.CanPlantAt(IntVec3 cell, Map map)
    public static class Patch_CanPlantAt_Roof
    {
        // Prefix 에서 값을 바꾸고, Finalizer 에서 되돌린다.
        // (Postfix 가 아니라 Finalizer 를 쓰는 이유: 원본이 예외를 던져도
        //  def 값이 바뀐 채로 남으면 안 되기 때문이다.)
        public static void Prefix(CompPlantable __instance, out PlantRoofState __state)
        {
            __state = default(PlantRoofState);

            if (!RoofHarmonyUtil.HarmonyResearched) return;

            ThingDef plantDef = __instance?.Props?.plantDefToSpawn;
            if (plantDef?.plant == null) return;
            if (!RoofHarmonyUtil.IsSpecialTree(plantDef)) return;
            if (!plantDef.plant.interferesWithRoof) return;   // 이미 꺼져 있으면 건드릴 것 없다

            // 잠시 내린다
            __state.plant = plantDef.plant;
            __state.changed = true;
            plantDef.plant.interferesWithRoof = false;
        }

        public static void Finalizer(PlantRoofState __state)
        {
            // 무슨 일이 있었든 원래대로 되돌린다
            if (__state.changed && __state.plant != null)
                __state.plant.interferesWithRoof = true;
        }
    }

    // Prefix → Finalizer 사이에 값을 넘기기 위한 작은 상자
    public struct PlantRoofState
    {
        public PlantProperties plant;
        public bool changed;
    }

    [StaticConstructorOnStartup]
    public static class GG_RoofPatches
    {
        static GG_RoofPatches()
        {
            Harmony h = new Harmony("GG.GravshipGarden.roof");
            try
            {
                h.Patch(
                    AccessTools.Method(typeof(CompPlantable), "CanPlantAt"),
                    prefix: new HarmonyMethod(typeof(Patch_CanPlantAt_Roof),
                                              nameof(Patch_CanPlantAt_Roof.Prefix)),
                    finalizer: new HarmonyMethod(typeof(Patch_CanPlantAt_Roof),
                                                 nameof(Patch_CanPlantAt_Roof.Finalizer)));
            }
            catch (System.Exception e)
            {
                Log.Error("[GravshipGarden] roof patch failed: " + e);
            }
        }
    }
}
