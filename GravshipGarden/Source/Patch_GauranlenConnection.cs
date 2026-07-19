using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GGSpecialTrees
{
    // 요정나무(Gauranlen) 주변 "인공 건물" 패널티 + 빨간 경고선 제거.
    //
    // 효과 경로와 표시(빨간선) 경로가 GauranlenUtility 안에서 분리돼 있어(디컴 확인)
    // 두 메서드를 각각 패치한다.

    // ────────────────────────────────────────────────────────────────────
    // [1] 효과 + 인스펙트 텍스트 제거.
    //   GauranlenUtility.BuildingsAffectingConnectionStrengthAt 의 결과(주변 인공건물 목록)는
    //     · CompTreeConnection.ConnectionStrengthLossPerDay  (연결강도 손실 가산)
    //     · CompTreeConnection.AffectingBuildingsDescription (인스펙트 "연결강도 영향" 텍스트)
    //     · CompTreeConnection.PruningHoursToMaintain        (유지 가지치기 시간)
    //   세 곳에서 쓰인다. 목록을 비우면 셋 다 동시에 정리된다.
    //
    //   ⚠ 반환값은 listerArtificialBuildingsForMeditation 의 내부 캐시 리스트 '원본'이다.
    //     __result.Clear() 로 비우면 그 캐시가 파괴되어 영혼나무 focus 등 다른 명상
    //     시스템까지 함께 망가진다. 반드시 새 빈 리스트로 '교체'할 것.
    // ────────────────────────────────────────────────────────────────────
    [HarmonyPatch(typeof(GauranlenUtility),
                  nameof(GauranlenUtility.BuildingsAffectingConnectionStrengthAt))]
    public static class Patch_GauranlenBuildingsAffecting
    {
        public static void Postfix(ref List<Thing> __result)
        {
            if (GG_TreesMod.Unlocked)
            {
                __result = new List<Thing>(); // .Clear() 금지 — 캐시 원본 보호
            }
        }
    }

    // ────────────────────────────────────────────────────────────────────
    // [2] 건설 고스트 빨간 경고선 제거.
    //   빨간선은 [1]을 거치지 않고 GetConnectionsAffectedByBuilding → WillBeAffectedBy 로
    //   직접 거리 계산한다(경로 분리 확인). 그리기 메서드 자체를 연구 완료 시 건너뛴다.
    // ────────────────────────────────────────────────────────────────────
    [HarmonyPatch(typeof(GauranlenUtility),
                  nameof(GauranlenUtility.DrawConnectionsAffectedByBuildingOverlay))]
    public static class Patch_GauranlenOverlaySkip
    {
        public static bool Prefix()
        {
            return !GG_TreesMod.Unlocked; // 연구 완료 → false → 원본(빨간선 그리기) 스킵
        }
    }
}
