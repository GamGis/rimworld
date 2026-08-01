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
        // 설정이 아직 생성되지 않은 로딩 초반에는 기존 기본값 8명을 사용한다.
        public static int ConfiguredCapacity =>
            HaremBedSettingsMod.Settings?.Capacity ?? HaremBedSettings.DefaultCapacity;

        public static int GetAssignmentCapacity(Building_Bed bed)
        {
            return Comp_HaremBed.IsHaremBed(bed) ? ConfiguredCapacity : bed.SleepingSlotsCount;
        }

        /// <summary>
        /// 같은 예약 대상은 모든 예약이 동일한 maxPawns 값을 써야 한다.
        /// 설정을 플레이 중 바꿨다면 현재 예약이 끝날 때까지만 기존 값을 유지한다.
        /// </summary>
        public static int GetReservationCapacity(Building_Bed bed)
        {
            if (bed?.Map != null)
            {
                var reservations = bed.Map.reservationManager.ReservationsReadOnly;
                for (int i = 0; i < reservations.Count; i++)
                {
                    var reservation = reservations[i];
                    if (reservation.Target.Thing == bed)
                        return reservation.MaxPawns;
                }
            }

            return ConfiguredCapacity;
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

        /// <summary>
        /// 다인 점유를 위해 GetCurOccupantAt을 비운 하렘침대에서도 현재 침대를 찾는다.
        /// 실제 소유자이면서 침대 위에 누운 폰만 인정한다.
        /// </summary>
        public static Building_Bed GetCurrentHaremBed(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.CurJob == null
                || !pawn.GetPosture().InBed())
                return null;

            var things = pawn.Position.GetThingList(pawn.Map);
            for (int i = 0; i < things.Count; i++)
            {
                var bed = things[i] as Building_Bed;
                if (Comp_HaremBed.IsHaremBed(bed) && bed.IsOwner(pawn))
                    return bed;
            }

            return null;
        }
    }
}
