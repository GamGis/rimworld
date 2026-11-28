using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using HaremBed.Patches;

namespace HaremBed
{
    /// <summary>
    /// v3 유틸리티: 그룹 기반 판정.
    /// 모든 판정을 BedGroupManager 경유로 통일.
    /// </summary>
    public static class HaremBedUtil
    {
        private sealed class ActivePhysicalSlot
        {
            public int Slot;
            public int JobLoadId;
        }

        // 배정 목록은 침대 사용 자격만 소유한다. 실제 좌우 자리는 그때그때
        // 침대로 들어가는 폰에게 배정하고, 그 수면 세션 동안만 유지한다.
        private static readonly Dictionary<Building_Bed,
            Dictionary<Pawn, ActivePhysicalSlot>> ActivePhysicalSlots =
                new Dictionary<Building_Bed,
                    Dictionary<Pawn, ActivePhysicalSlot>>();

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
            return HaremBedOccupancyCache.Get(bed).Count;
        }

        /// <summary>
        /// 하렘 침대의 실제 좌우 자리를 정한다.
        /// 현재 침대로 들어가거나 누워 있는 인원만 세고, 덜 붐비는 물리 슬롯을
        /// 고른다. 한 번 고른 자리는 해당 수면 세션 동안 유지하므로 다른 사람이
        /// 일어나도 이미 누운 폰이 반대쪽으로 순간이동하지 않는다.
        /// </summary>
        public static int GetPhysicalSlotFor(Building_Bed bed, Pawn pawn)
        {
            int slots = bed?.SleepingSlotsCount ?? 0;
            if (slots < 1) return 0;

            if (pawn != null && IsActivelyUsingBed(bed, pawn))
            {
                if (!ActivePhysicalSlots.TryGetValue(
                        bed,
                        out Dictionary<Pawn, ActivePhysicalSlot> assignments))
                {
                    assignments = new Dictionary<Pawn, ActivePhysicalSlot>();
                    ActivePhysicalSlots[bed] = assignments;
                }

                if (assignments.TryGetValue(
                        pawn,
                        out ActivePhysicalSlot existing)
                    && AssignmentStillCurrent(bed, pawn, existing))
                {
                    return NormalizePhysicalSlot(bed, existing.Slot);
                }

                assignments.Remove(pawn);
                PruneInactiveAssignments(bed, assignments);

                // 이미 한 칸 위에 있는 폰은 그 칸을 쓴다. 쓰러진 폰을 눕힐 때 바닐라는
                // 침대 잡이 없는 상태로 칸을 골라 순간이동시킨 뒤 LayDown을 시작하는데,
                // 그 잡의 첫 단계가 다시 칸을 물으면 덜 붐비는 다른 칸이 나올 수 있다.
                // 그러면 GotoBed가 쓰러진 폰에게 이동을 시켜 "tried to path while downed"
                // 오류가 반복된다. 서 있는 칸을 그대로 받아 두 조회를 일치시킨다.
                for (int index = 0; index < slots; index++)
                {
                    if (pawn.Position == bed.GetSleepingSlotPos(index))
                    {
                        assignments[pawn] = new ActivePhysicalSlot
                        {
                            Slot = index,
                            JobLoadId = pawn.CurJob?.loadID ?? -1
                        };
                        return index;
                    }
                }

                int[] useCounts = new int[slots];
                foreach (ActivePhysicalSlot assignment in assignments.Values)
                {
                    useCounts[NormalizePhysicalSlot(bed, assignment.Slot)]++;
                }

                int selected = 0;
                for (int index = 1; index < useCounts.Length; index++)
                {
                    if (useCounts[index] < useCounts[selected])
                    {
                        selected = index;
                    }
                }

                assignments[pawn] = new ActivePhysicalSlot
                {
                    Slot = selected,
                    JobLoadId = pawn.CurJob?.loadID ?? -1
                };
                return selected;
            }

            // 배정 UI처럼 아직 침대를 사용하지 않는 조회는 런타임 자리표를
            // 만들지 않는다. 실제 취침 잡이 시작될 때 다시 공석을 고른다.
            var owners = bed.OwnersForReading;
            int ownerIndex = owners?.IndexOf(pawn) ?? -1;
            return NormalizePhysicalSlot(
                bed,
                ownerIndex >= 0
                    ? ownerIndex
                    : pawn?.thingIDNumber ?? 0);
        }

        public static void ClearStaticCaches()
        {
            ActivePhysicalSlots.Clear();
            HaremBedOccupancyCache.Clear();
        }

        public static void ForgetPhysicalSlots(Building_Bed bed)
        {
            if (bed != null)
            {
                ActivePhysicalSlots.Remove(bed);
            }
        }

        private static void PruneInactiveAssignments(
            Building_Bed bed,
            Dictionary<Pawn, ActivePhysicalSlot> assignments)
        {
            List<Pawn> stale = null;
            foreach (KeyValuePair<Pawn, ActivePhysicalSlot> pair
                in assignments)
            {
                if (AssignmentStillCurrent(bed, pair.Key, pair.Value))
                {
                    continue;
                }

                if (stale == null)
                {
                    stale = new List<Pawn>();
                }
                stale.Add(pair.Key);
            }

            if (stale == null)
            {
                return;
            }

            for (int index = 0; index < stale.Count; index++)
            {
                assignments.Remove(stale[index]);
            }
        }

        private static bool AssignmentStillCurrent(
            Building_Bed bed,
            Pawn pawn,
            ActivePhysicalSlot assignment)
        {
            if (assignment == null || !IsActivelyUsingBed(bed, pawn))
            {
                return false;
            }

            if (pawn.CurJob?.loadID == assignment.JobLoadId)
            {
                return true;
            }

            // 취침 잡이 러빈 잡으로 바뀌는 동안에도 이미 누운 쪽은 유지한다.
            return pawn.Spawned
                && pawn.Map == bed.Map
                && pawn.GetPosture().InBed()
                && pawn.Position == bed.GetSleepingSlotPos(
                    NormalizePhysicalSlot(bed, assignment.Slot));
        }

        private static bool IsActivelyUsingBed(
            Building_Bed bed,
            Pawn pawn)
        {
            if (bed?.Spawned != true
                || pawn?.Spawned != true
                || pawn.Map != bed.Map)
            {
                return false;
            }

            Job job = pawn.CurJob;
            if (job != null
                && (job.targetA.Thing == bed
                    || job.targetB.Thing == bed
                    || job.targetC.Thing == bed))
            {
                return true;
            }

            return pawn.GetPosture().InBed()
                && bed.OccupiedRect().Contains(pawn.Position);
        }

        public static IntVec3 GetPileCellFor(Building_Bed bed, Pawn pawn)
        {
            if (bed == null) return IntVec3.Invalid;
            return bed.GetSleepingSlotPos(GetPhysicalSlotFor(bed, pawn));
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
