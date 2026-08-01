using System.Collections.Generic;
using RimWorld;
using Verse;

namespace HaremBed
{
    /// <summary>
    /// 인접한 침대들의 그룹. 최대한 가볍게.
    /// </summary>
    public class BedGroup
    {
        public readonly List<Building_Bed> beds = new List<Building_Bed>();

        /// <summary>
        /// 실제로 이 침대에 배정된 폰인지.
        /// </summary>
        public bool IsMember(Pawn pawn)
        {
            if (pawn == null) return false;
            for (int i = 0; i < beds.Count; i++)
                if (beds[i].IsOwner(pawn)) return true;
            return false;
        }

        /// <summary>
        /// 그룹 내에 pawn의 연인이 한 명이라도 누워있는지 (할당 없음).
        /// </summary>
        public bool HasPartnerLyingInGroup(Pawn pawn)
        {
            for (int i = 0; i < beds.Count; i++)
            {
                foreach (var occupant in beds[i].CurOccupants)
                {
                    if (occupant != null && occupant != pawn &&
                        LovePartnerRelationUtility.LovePartnerRelationExists(pawn, occupant))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 그룹 내에서 누워있는 pawn의 연인 목록 (lovin' 확장용).
        /// 호출 빈도 낮음 (lovin' 시작 시 1회).
        /// </summary>
        public List<Pawn> GetPartnersLyingInGroup(Pawn pawn)
        {
            var result = new List<Pawn>();
            for (int i = 0; i < beds.Count; i++)
            {
                foreach (var occupant in beds[i].CurOccupants)
                {
                    if (occupant != null && occupant != pawn &&
                        LovePartnerRelationUtility.LovePartnerRelationExists(pawn, occupant))
                        result.Add(occupant);
                }
            }
            return result;
        }

        /// <summary>
        /// 그룹 내에서 pawn이 사용 가능한 빈 침대 찾기.
        /// </summary>
        public Building_Bed FindAvailableBed(Pawn pawn)
        {
            for (int i = 0; i < beds.Count; i++)
            {
                var bed = beds[i];
                if (bed.Destroyed || !bed.Spawned || bed.Medical) continue;
                if (bed.IsOwner(pawn) && HasFreeSlot(bed, pawn))
                    return bed;
            }
            return null;
        }

        public bool HasAnyOwner()
        {
            for (int i = 0; i < beds.Count; i++)
            {
                var owners = beds[i].OwnersForReading;
                if (owners != null && owners.Count > 0) return true;
            }
            return false;
        }

        private bool HasFreeSlot(Building_Bed bed, Pawn forPawn)
        {
            if (bed.IsOwner(forPawn) && forPawn.GetPosture().InBed()
                && bed.OccupiedRect().Contains(forPawn.Position)) return true;
            return HaremBedUtil.CountPileOccupants(bed) < HaremBedUtil.ConfiguredCapacity;
        }
    }
}
