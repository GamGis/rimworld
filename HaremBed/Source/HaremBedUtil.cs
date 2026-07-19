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
        /// 침대가 인접 그룹에 속해있는지 (= 하렘 침대인지).
        /// </summary>
        public static bool IsGroupBed(Building_Bed bed)
        {
            return GetGroup(bed) != null;
        }

        /// <summary>
        /// pawn이 해당 침대를 사용할 자격이 있는지 (그룹 기반).
        /// - 그룹 아님: 바닐라 판정에 맡김 (true 반환하여 개입 안 함)
        /// - 그룹인데 owner 없음: 누구나 가능
        /// - 그룹 멤버(owner 또는 owner의 연인): 가능
        /// - 그 외: 차단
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

        // 더미 합류 시 누울 셀 — 실제 침대 셀에 분배(겹침). thingID로 결정적 배분.
        public static IntVec3 GetPileCellFor(Building_Bed bed, Pawn pawn)
        {
            int slots = bed.SleepingSlotsCount;
            if (slots < 1) return bed.Position;
            int idx = (pawn.thingIDNumber % slots + slots) % slots;
            return bed.GetSleepingSlotPos(idx);
        }
}
}
