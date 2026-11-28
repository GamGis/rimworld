using RimWorld;
using Verse;

namespace GravshipGarden
{
    // 우리 지형(토양/얕은 물/온천수, 그리고 비옥한 토양과 병행)을 '맨 밑에 중력부양선
    // 코어의 유효 하부구조에 속하고 두꺼운 바위 지붕이 없는 칸만 허용한다.
    //
    // [이유]
    //   designationCategory=Floors 만 추가하면 자연 행성 바닥 어디에든 깔려버린다.
    //   GravshipGarden 의 의도는 '중력선 위 정원'이므로, 하부구조가 깔린 칸으로 한정한다.
    //
    // 패치(GG_GravshipSoil.xml)의 각 지형 <placeWorkers> 에서 참조.
    // 기존 세이브에 이미 깔린 지형은 영향 없음(새 건설만 검사).
    public class PlaceWorker_OnlyOnSubstructure : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(
            BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map,
            Thing thingToIgnore = null, Thing thing = null)
        {
            return GravshipGardenArea.AllowsConstruction(loc, map);
        }
    }
}
