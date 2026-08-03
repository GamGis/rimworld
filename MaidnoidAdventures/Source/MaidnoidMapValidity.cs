using System.Collections.Generic;
using Verse;

namespace MaidnoidAdventures
{
    // 캠페인 퀘스트가 붙들고 있는 맵이 아직 쓸 수 있는지 판정한다.
    //
    //   `Map.IsPlayerHome` 만으로는 부족하다. 바닐라 구현이
    //       if (!wasSpawnedViaGravShipLanding && ...) return PlayerHasGravEngine(this);
    //       return true;
    //   이고 `wasSpawnedViaGravShipLanding` 은 맵에 저장된 필드이므로, 중력부양선으로 만든 맵은
    //   게임에서 제거된 뒤에도 IsPlayerHome 이 계속 true 를 반환한다.
    //
    //   그래서 중력함으로 떠난 저장에서 퀘스트가 죽은 맵을 계속 유효하다고 믿고,
    //   그 맵에 습격을 소환하려다 pathGrid 가 null 이라 매 틱 NullReferenceException 이 났다.
    //   재조준도 일어나지 않아 해당 장의 퀘스트가 영영 도착하지 않았다.
    //
    //   실제로 살아 있는지는 Find.Maps 에 들어 있는지로만 확실히 알 수 있다.
    internal static class MaidnoidMapValidity
    {
        // 이 맵이 현재 게임에 존재하는가. 제거된 맵을 걸러내는 유일하게 믿을 수 있는 검사다.
        public static bool Exists(Map map)
        {
            if (map == null)
            {
                return false;
            }

            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return false;
            }

            for (int index = 0; index < maps.Count; index++)
            {
                if (maps[index] == map)
                {
                    return true;
                }
            }

            return false;
        }

        // 캠페인 사건을 일으켜도 되는 홈 맵인가.
        // 존재 검사를 먼저 하므로 제거된 맵에서 IsPlayerHome 이 true 로 남아 있어도 걸러진다.
        public static bool IsUsableHome(Map map)
        {
            return Exists(map) && map.IsPlayerHome;
        }
    }
}
