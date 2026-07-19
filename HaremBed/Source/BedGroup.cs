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

        // 멤버 캐시 (HashSet O(1) lookup)
        private HashSet<Pawn> cachedMemberSet;
        private int cachedOwnerHash;
        private int cachedTick = -1;

        /// <summary>
        /// pawn이 이 그룹의 멤버인지 (O(1)).
        /// 그룹에 owner 없으면 누구나 true.
        /// </summary>
        public bool IsMember(Pawn pawn)
        {
            if (pawn == null) return false;
            if (!HasAnyOwner()) return true;
            EnsureCache();
            return cachedMemberSet.Contains(pawn);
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
            Building_Bed unowned = null;
            for (int i = 0; i < beds.Count; i++)
            {
                var bed = beds[i];
                if (bed.Destroyed || !bed.Spawned || bed.Medical) continue;

                var owners = bed.OwnersForReading;
                if (owners != null && owners.Contains(pawn) && HasFreeSlot(bed, pawn))
                    return bed;
                if (unowned == null && (owners == null || owners.Count == 0) && HasFreeSlot(bed, pawn))
                    unowned = bed;
            }
            return unowned;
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
            int occupied = 0;
            foreach (var p in bed.CurOccupants)
            {
                if (p == forPawn) return true;
                occupied++;
            }
            return occupied < bed.SleepingSlotsCount;
        }

        private void EnsureCache()
        {
            int tick = Find.TickManager?.TicksGame ?? -1;
            if (tick == cachedTick && cachedMemberSet != null) return;
            cachedTick = tick;

            int hash = ComputeOwnerHash();
            if (cachedMemberSet != null && hash == cachedOwnerHash) return;
            cachedOwnerHash = hash;
            RebuildMemberCache();
        }

        private int ComputeOwnerHash()
        {
            int hash = 0;
            for (int i = 0; i < beds.Count; i++)
            {
                var owners = beds[i].OwnersForReading;
                if (owners == null) continue;
                for (int j = 0; j < owners.Count; j++)
                    if (owners[j] != null) hash ^= owners[j].thingIDNumber * 397;
            }
            return hash;
        }

        private void RebuildMemberCache()
        {
            if (cachedMemberSet == null) cachedMemberSet = new HashSet<Pawn>();
            else cachedMemberSet.Clear();

            for (int i = 0; i < beds.Count; i++)
            {
                var owners = beds[i].OwnersForReading;
                if (owners == null) continue;
                for (int j = 0; j < owners.Count; j++)
                    if (owners[j] != null) cachedMemberSet.Add(owners[j]);
            }

            var snapshot = new List<Pawn>(cachedMemberSet);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var rels = snapshot[i].relations?.DirectRelations;
                if (rels == null) continue;
                for (int j = 0; j < rels.Count; j++)
                {
                    var other = rels[j].otherPawn;
                    if (other != null && LovePartnerRelationUtility.LovePartnerRelationExists(snapshot[i], other))
                        cachedMemberSet.Add(other);
                }
            }
        }
    }
}
