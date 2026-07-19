using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace GGSpecialTrees
{
    // 정화나무(Polux) 빨간 경고선 제거.
    //
    // [원인]
    //   Plant_TreePolux 는 placeWorkers 에 PlaceWorker_PollutionPumpArtificialBuildings 를
    //   등록하고, drawPlaceWorkersWhileSelected=true 이므로 "나무를 선택만 해도"
    //   PlaceWorker.DrawGhost 가 호출된다. 그 DrawGhost 가 주변 인공건물마다
    //   GenDraw.DrawLineBetween(..., SimpleColor.Red) 로 빨간선을 긋는다.
    //   (CompPollutionPump 자체엔 그리기 메서드가 없어 이 PlaceWorker 가 유일 출처.)
    //
    // [해결]
    //   조화로운 명상 연구(GG_HarmonicMeditation) 완료 시, 건물 패널티가 이미
    //   사라졌으므로 빨간 경고선도 무의미하다. DrawGhost 를 Prefix 로 가로채
    //   흰색 반경 링만 다시 그리고 원본을 스킵한다(= 빨간선 미실행).
    //
    //   ※ 반경 링까지 모두 숨기려면 아래 DrawRadiusRing 줄을 지우고 return false 만 두면 된다.
    //   ※ 부트스트랩은 GravshipGarden.GravshipGardenMod 의 PatchAll() 이 담당.
    [HarmonyPatch(typeof(PlaceWorker_PollutionPumpArtificialBuildings),
                  nameof(PlaceWorker_PollutionPumpArtificialBuildings.DrawGhost))]
    public static class Patch_PolluxGhostFix
    {
        public static bool Prefix(ThingDef def, IntVec3 center)
        {
            // 연구 전: 바닐라 동작 그대로(경고선 표시).
            if (!GG_TreesMod.Unlocked)
            {
                return true;
            }

            // 연구 완료: 흰색 반경 링만 유지하고 빨간 경고선은 생략.
            CompProperties_PollutionPump props = def.GetCompProperties<CompProperties_PollutionPump>();
            if (props != null)
            {
                GenDraw.DrawRadiusRing(center, props.radius, Color.white, null);
            }

            return false; // 원본 DrawGhost 스킵 → DrawLineBetween(빨간선) 미실행
        }
    }
}
