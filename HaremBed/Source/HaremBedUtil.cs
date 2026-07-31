using RimWorld;
using Verse;

namespace HaremBed
{
    /// <summary>
    /// v3 유틸리티: 그룹 기반 판정.
    /// 모든 판정을 BedGroupManager 경유로 통일.
    /// </summary>
    public static class HaremBedUtil
    {
        /// <summary>
        /// 맵의 BedGroupManager를 가져온다.
        /// </summary>
        public static BedGroupManager GetManager(Map map)
        {
            return map?.GetComponent<BedGroupManager>();
        }

        /// <summary>
        /// 침대가 속한 그룹을 반환. 그룹 없으면 null.
        /// </summary>
        public static BedGroup GetGroup(Building_Bed bed)
        {
            if (bed?.Map == null) return null;
            return GetManager(bed.Map)?.GetGroup(bed);
        }

        /// <summary>
        /// 침대가 활성화된 하렘 침대인지.
        /// </summary>
        public static bool IsGroupBed(Building_Bed bed)
        {
            return GetGroup(bed) != null;
        }

        /// <summary>
        /// pawn이 실제 배정된 하렘 침대 소유자인지.
        /// </summary>
        public static bool IsAllowedInGroup(Building_Bed bed, Pawn pawn)
        {
            var group = GetGroup(bed);
            if (group == null) return true; // 그룹 아님, 개입 안 함
            return group.IsMember(pawn);
        }
    
        // ===== v2: 한 침대 더미 =====
        // 하렘침대 한 개에 들어갈 수 있는 최대 인원 (예약 캡으로 사용)
        public const int HaremBedCapacity = 8;

        public static int GetAssignmentCapacity(Building_Bed bed)
        {
            return Comp_HaremBed.IsHaremBed(bed) ? HaremBedCapacity : bed.SleepingSlotsCount;
        }

        public static int NormalizePhysicalSlot(Building_Bed bed, int index)
        {
            int slots = bed?.SleepingSlotsCount ?? 0;
            if (slots < 1) return 0;
            int normalized = index % slots;
            return normalized < 0 ? normalized + slots : normalized;
        }

        public static int CountPileOccupants(Building_Bed bed)
        {
            if (bed == null || !bed.Spawned) return 0;
            int count = 0;
            foreach (IntVec3 cell in bed.OccupiedRect())
            {
                var things = bed.Map.thingGrid.ThingsListAt(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    Pawn pawn = things[i] as Pawn;
                    if (pawn != null && pawn.CurJob != null && pawn.GetPosture().InBed())
                        count++;
                }
            }
            return count;
        }

        // 배정 순서가 바뀌어도 잠자리가 흔들리지 않도록 pawn ID로 물리 슬롯을 고른다.
        public static IntVec3 GetPileCellFor(Building_Bed bed, Pawn pawn)
        {
            if (bed == null) return IntVec3.Invalid;
            return bed.GetSleepingSlotPos(NormalizePhysicalSlot(bed, pawn.thingIDNumber));
        }
    }
}
