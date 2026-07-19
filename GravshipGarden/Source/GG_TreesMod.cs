using RimWorld;
using Verse;

namespace GGSpecialTrees
{
    // 특수나무 거리 제거용 "연구 완료?" 헬퍼.
    // ※ Harmony 부트스트랩은 GravshipGarden.GravshipGardenMod 의 PatchAll() 이
    //    어셈블리 전체를 패치하므로 여기서는 따로 두지 않는다(중복 PatchAll 방지).
    public static class GG_TreesMod
    {
        private static ResearchProjectDef research;
        private static ResearchProjectDef Research
        {
            get
            {
                if (research == null)
                {
                    research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("GG_HarmonicMeditation");
                }
                return research;
            }
        }

        public static bool Unlocked => Research != null && Research.IsFinished;
    }
}
