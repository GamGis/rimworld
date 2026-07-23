using System;
using HarmonyLib;
using Verse;

namespace GravshipGarden
{
    // GG-002: 중력선 substructure(Foundation) 위 지형의 경계가 자연 지형처럼 부드럽게 이어지지 않고
    // 날카롭게 잘려 보이는 문제.
    //
    // 원인(디컴파일 확인): Verse.SectionLayer_Terrain.Regenerate 의 경계 페이드 조건에
    //   ... && terrainGrid.FoundationAt(item) == null && terrainGrid.FoundationAt(c) == null && ...
    // 가 있어, 어느 한쪽 칸이라도 Foundation(중력선 바닥)이면 페이드 submesh 를 만들지 않는다.
    // GG 정원 타일은 substructure 를 보존하려고 Foundation 위에 layerable 로 얹히므로(안전상 필수)
    // 이 조건을 절대 통과하지 못한다 → 하드 엣지.
    //
    // 해법: 이 렌더 메서드가 도는 동안에만 FoundationAt 을 null 로 취급한다.
    //  - Regenerate 는 화면 메시를 만드는 렌더 전용 코드이고, 그 안에서 FoundationAt 은 위 경계
    //    조건 한 곳에서만 호출된다(전체 파일에서 유일). 따라서 렌더 스코프 동안 null 로 바꿔도
    //    중력선 로직/세이브에는 전혀 영향이 없고, edgeType!=Hard 인 지형(우리 흙·물·비옥토양·온천)만
    //    자연스럽게 섞인다. 건설 바닥은 edgeType=Hard 라 원래 제외되어 영향 없음.
    //
    // 안전장치:
    //  - 스레드로컬 플래그로 Regenerate 실행 구간만 한정.
    //  - Finalizer 로 예외가 나도 플래그를 반드시 리셋(예외는 그대로 전파).
    //  - 대상 메서드를 못 찾으면 PatchAll 이 조용히 건너뛰도록 TargetMethod 로 널 가드.

    [HarmonyPatch]
    public static class Patch_TerrainEdgeFade_Scope
    {
        [ThreadStatic] public static bool InRegenerate;

        static bool Prepare() => AccessTools.Method(typeof(SectionLayer_Terrain), "Regenerate") != null;

        static System.Reflection.MethodBase TargetMethod()
            => AccessTools.Method(typeof(SectionLayer_Terrain), "Regenerate");

        [HarmonyPrefix]
        public static void Prefix() => InRegenerate = true;

        // 원본이 예외를 던져도 반드시 실행되어 플래그를 리셋한다. __exception 을 그대로 반환해
        // 예외를 삼키지 않고 전파한다.
        [HarmonyFinalizer]
        public static Exception Finalizer(Exception __exception)
        {
            InRegenerate = false;
            return __exception;
        }
    }

    [HarmonyPatch]
    public static class Patch_TerrainEdgeFade_FoundationNull
    {
        static bool Prepare()
            => AccessTools.Method(typeof(TerrainGrid), nameof(TerrainGrid.FoundationAt), new[] { typeof(IntVec3) }) != null;

        static System.Reflection.MethodBase TargetMethod()
            => AccessTools.Method(typeof(TerrainGrid), nameof(TerrainGrid.FoundationAt), new[] { typeof(IntVec3) });

        // 렌더 중이고, 그 칸의 지형이 "우리 정원 지형"일 때만 Foundation 을 없는 것으로 보고한다.
        // (GPT 검토 반영: 범위를 우리 지형으로 한정해 다른 모드/바닐라 지형 렌더에 영향 원천 차단.)
        [HarmonyPrefix]
        public static bool Prefix(TerrainGrid __instance, IntVec3 c, ref TerrainDef __result)
        {
            if (!Patch_TerrainEdgeFade_Scope.InRegenerate)
            {
                return true;
            }

            TerrainDef terrain = __instance.TerrainAt(c);
            if (terrain == null || !Patch_GravshipSoilUnderGrid.FadeTerrains.Contains(terrain.defName))
            {
                return true;
            }

            __result = null;
            return false; // 원본 스킵
        }
    }
}
