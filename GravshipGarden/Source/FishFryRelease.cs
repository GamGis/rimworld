using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace GravshipGarden
{
    // 치어 방류.
    //
    // [왜 필요한가]
    //   중력선 물은 `Patch_GravshipWaterBodyType` 덕분에 이제 수역으로 인정되지만,
    //   수역이 생겼다고 물고기가 사는 것은 아니다.
    //   `WaterBody.SetFishTypes` 가 어군 보유 여부를 크기로 추첨한다.
    //
    //     shouldHaveFish = Rand.Chance(ChanceForCommonFishFromWaterBodySizeCurve.Evaluate(Size));
    //
    //   그 곡선은 75칸 미만에서 0, 75칸에서 0.05, 200칸에서야 1이다.
    //   중력선 연못은 사실상 영원히 빈 물이다. 그래서 직접 어군을 들이는 수단이 필요하다.
    //
    // [무엇을 하는가]
    //   비어 있는 수역에 그 바이옴의 흔한 어종 하나를 심고 개체수를 채운다.
    //   이미 어군이 있는 수역에는 개체수만 보충한다. 없던 어종을 늘려 주지는 않는다.
    //
    //   어종 목록과 개체수는 `WaterBody` 의 private 필드다. 바닐라에 이걸 여는 공개 경로가
    //   `SetFishTypes()` 뿐인데 그 안에서 크기 추첨을 다시 하므로 쓸 수 없다.
    //   그래서 필드를 직접 다룬다. 값은 바닐라가 쓰는 것과 같은 범위 안에 둔다.
    internal static class FishFryUtility
    {
        private static readonly AccessTools.FieldRef<WaterBody, bool> ShouldHaveFishRef =
            AccessTools.FieldRefAccess<WaterBody, bool>("shouldHaveFish");

        private static readonly AccessTools.FieldRef<WaterBody, List<ThingDef>> CommonFishRef =
            AccessTools.FieldRefAccess<WaterBody, List<ThingDef>>("commonFish");

        // 방류가 채워 주는 개체수 비율. 상한을 넘기지는 않는다.
        public const float PopulationFillPct = 0.5f;

        public static WaterBody WaterBodyAt(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map))
            {
                return null;
            }

            return cell.GetWaterBody(map);
        }

        // 대상 지정 단계에서는 "눈에 보이는 물 칸인가"만 판정한다.
        // 개체수나 지역 어종까지 validator에서 막으면 클릭 콜백이 실행되지 않아
        // 이미 가득 참/어종 없음 같은 번역된 거절 사유를 플레이어에게 보여 줄 수 없다.
        public static bool IsWaterCell(IntVec3 cell, Map map)
        {
            return map != null
                   && cell.InBounds(map)
                   && GridsUtility.GetWaterBodyType(cell, map) != WaterBodyType.None;
        }

        // 이 칸에 치어를 풀 수 있는가. 막히면 사유를 돌려준다.
        public static AcceptanceReport CanReleaseAt(IntVec3 cell, Map map)
        {
            if (!ModsConfig.OdysseyActive)
            {
                return false;
            }

            WaterBody body = WaterBodyAt(cell, map);
            if (body == null || body.waterBodyType == WaterBodyType.None)
            {
                return new AcceptanceReport("GG_FishFry_NotWater".Translate());
            }

            // 이미 어군이 있고 개체수도 충분하면 낭비다.
            if (body.HasFish && body.Population >= body.MaxPopulation * 0.99f)
            {
                return new AcceptanceReport("GG_FishFry_AlreadyStocked".Translate());
            }

            // 이미 어군이 있는 수역은 기존 어종의 개체수만 보충하므로
            // 새로 심을 지역 어종이 필요하지 않다.
            if (!body.HasFish && !HasFishFor(body))
            {
                return new AcceptanceReport("GG_FishFry_NoSpecies".Translate());
            }

            return true;
        }

        private static List<FishChance> FishPoolFor(WaterBody body)
        {
            BiomeFishTypes fishTypes = body?.map?.Biome?.fishTypes;
            if (fishTypes == null)
            {
                return null;
            }

            return
                body.waterBodyType == WaterBodyType.Saltwater
                    ? fishTypes.saltwater_Common
                    : fishTypes.freshwater_Common;
        }

        private static bool HasFishFor(WaterBody body)
        {
            List<FishChance> pool = FishPoolFor(body);
            if (pool == null)
            {
                return false;
            }

            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i]?.fishDef != null)
                {
                    return true;
                }
            }

            return false;
        }

        // 이 수역에 심을 어종. 바이옴의 흔한 어종에서 고른다.
        // 바닐라 `SetFishTypes` 와 같은 목록을 쓰므로 이 맵에 없던 물고기가 나오지 않는다.
        // 실제 방류 시 한 번만 추첨한다. 대상 미리보기와 잡 실패 검사는 RNG를 소비하지 않는다.
        private static ThingDef PickFishFor(WaterBody body)
        {
            List<FishChance> pool = FishPoolFor(body);

            if (pool == null || !pool.TryRandomElement(out FishChance chosen))
            {
                return null;
            }

            return chosen.fishDef;
        }

        public static bool Release(IntVec3 cell, Map map)
        {
            WaterBody body = WaterBodyAt(cell, map);
            if (body == null || body.waterBodyType == WaterBodyType.None)
            {
                return false;
            }

            if (!body.HasFish)
            {
                ThingDef fish = PickFishFor(body);
                if (fish == null)
                {
                    return false;
                }

                List<ThingDef> common = CommonFishRef(body);
                if (common == null)
                {
                    return false;
                }

                if (!common.Contains(fish))
                {
                    common.Add(fish);
                }

                ShouldHaveFishRef(body) = true;
            }

            // Population 세터가 0~MaxPopulation 으로 클램프하므로 상한을 넘지 않는다.
            float target = Mathf.Max(
                body.Population + body.MaxPopulation * PopulationFillPct,
                FishingUtility.MinFishPopulationPerWaterBody);
            body.Population = target;

            return true;
        }
    }
}
