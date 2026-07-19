using RimWorld;
using Verse;

namespace GravshipGarden
{
    // 비옥한 토양(SoilRich)은 '토양(Soil)' 위에만 깔 수 있게 제한한다.
    // 패치(GG_GravshipSoil.xml)의 SoilRich <placeWorkers> 에서 참조.
    public class PlaceWorker_GravshipRichSoil : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(
            BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map,
            Thing thingToIgnore = null, Thing thing = null)
        {
            // 현재 칸의 상부 지형이 토양일 때만 허용.
            // (우리 모드로 깐 토양이든 자연 토양이든 동일하게 Soil 이면 OK)
            if (loc.GetTerrain(map) == TerrainDefOf.Soil)
            {
                return true;
            }

            return new AcceptanceReport("GG_MustPlaceOnSoil".Translate());
        }
    }
}
