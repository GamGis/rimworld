using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    /// <summary>
    /// 하렘 침대의 실제 점유자를 한 틱 동안 한 번만 계산한다.
    /// CurOccupants뿐 아니라 AnyUnoccupiedSleepingSlot도 같은 목록을 사용해야 한다.
    /// 서로 다른 캐시를 두면 취침 잡마다 침대 칸을 다시 훑게 된다.
    /// </summary>
    internal static class HaremBedOccupancyCache
    {
        private sealed class Entry
        {
            public int Tick = -1;
            public readonly List<Pawn> Pawns = new List<Pawn>();
        }

        private static readonly Dictionary<Building_Bed, Entry> Cache =
            new Dictionary<Building_Bed, Entry>();

        public static List<Pawn> Get(Building_Bed bed)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (!Cache.TryGetValue(bed, out Entry entry))
            {
                entry = new Entry();
                Cache[bed] = entry;
            }

            if (entry.Tick == now)
            {
                return entry.Pawns;
            }

            entry.Tick = now;
            entry.Pawns.Clear();

            Map map = bed.Map;
            if (map == null)
            {
                return entry.Pawns;
            }

            foreach (IntVec3 cell in bed.OccupiedRect())
            {
                List<Thing> things = map.thingGrid.ThingsListAt(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn pawn
                        && pawn.CurJob != null
                        && pawn.GetPosture().InBed()
                        && !entry.Pawns.Contains(pawn))
                    {
                        entry.Pawns.Add(pawn);
                    }
                }
            }

            return entry.Pawns;
        }

        public static void Forget(Building_Bed bed)
        {
            if (bed != null)
            {
                Cache.Remove(bed);
            }
        }

        public static void Clear()
        {
            Cache.Clear();
        }
    }

    // 하렘침대의 CurOccupants를 확장: 슬롯 2개가 아니라
    // 침대 OccupiedRect 위에 누운 '모든' in-bed 폰을 반환.
    // → v3 로직(GetPartnerInMyBed, GotSomeLovin 확산 등)이 더미 전원을 인식.
    //
    // [성능]
    //   `CurOccupants` 는 취침 중 매 틱 여러 번 불린다.
    //   침대 칸을 매번 훑으면 인원이 늘수록 비용이 곱으로 커진다.
    //   실측에서 `JobDriver_JoinHaremBed` 가 호출당 74us, 전체 틱의 30% 를 먹고 있었다.
    //   바닐라 `JobDriver_LayDown` 이 25us 인 것과 비교하면 3배다.
    //
    //   한 틱 안에서 침대 위 폰 구성은 바뀌지 않는다. 틱 번호로 캐시한다.
    //   캐시는 침대별로 들고, 틱이 바뀌면 그 침대의 항목만 다시 만든다.
    //   맵 전체를 도는 정리 루프는 두지 않는다. 침대가 사라지면 항목은
    //   다음 접근이 없으므로 그대로 남지만, 개수가 침대 수만큼이라 무시할 수 있다.
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.CurOccupants), MethodType.Getter)]
    public static class Patch_Bed_CurOccupants
    {
        public static IEnumerable<Pawn> Postfix(
            IEnumerable<Pawn> __result, Building_Bed __instance)
        {
            if (!Comp_HaremBed.IsHaremBed(__instance) || !__instance.Spawned)
            {
                return __result;
            }

            return HaremBedOccupancyCache.Get(__instance);
        }

        // 침대가 사라지면 항목을 버린다. 남겨 두면 죽은 침대를 계속 붙들고 있게 된다.
        public static void Forget(Building_Bed bed)
        {
            HaremBedOccupancyCache.Forget(bed);
            HaremBedUtil.ForgetPhysicalSlots(bed);
        }
    }

    // 침대가 맵에서 빠질 때 캐시 항목을 정리한다.
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.DeSpawn))]
    public static class Patch_Bed_DeSpawn_ForgetOccupants
    {
        public static void Prefix(Building_Bed __instance)
        {
            Patch_Bed_CurOccupants.Forget(__instance);
        }
    }
}
