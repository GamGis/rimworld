using System.Collections.Generic;
using RimWorld;
using Verse;

namespace HaremBed
{
    public class BedGroupManager : MapComponent
    {
        private Dictionary<Building_Bed, BedGroup> bedToGroup = new Dictionary<Building_Bed, BedGroup>();
        private List<BedGroup> allGroups = new List<BedGroup>();
        private bool dirty = true;

        public BedGroupManager(Map map) : base(map) { }

        public void SetDirty() { dirty = true; }

        public BedGroup GetGroup(Building_Bed bed)
        {
            if (bed == null) return null;
            if (dirty) Rebuild();
            bedToGroup.TryGetValue(bed, out var group);
            return group;
        }

        private void Rebuild()
        {
            dirty = false;
            bedToGroup.Clear();
            allGroups.Clear();

            var allBeds = new List<Building_Bed>();
            foreach (var b in map.listerBuildings.AllBuildingsColonistOfClass<Building_Bed>())
            {
                if (b.def.building.bed_humanlike && b.SleepingSlotsCount >= 2)
                    allBeds.Add(b);
            }
            if (allBeds.Count == 0) return;

            var cellToBed = new Dictionary<IntVec3, Building_Bed>();
            for (int i = 0; i < allBeds.Count; i++)
                foreach (var cell in allBeds[i].OccupiedRect())
                    cellToBed[cell] = allBeds[i];

            // Union-Find (배열)
            var idx = new Dictionary<Building_Bed, int>(allBeds.Count);
            var par = new int[allBeds.Count];
            var rnk = new int[allBeds.Count];
            for (int i = 0; i < allBeds.Count; i++) { idx[allBeds[i]] = i; par[i] = i; }

            int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra == rb) return;
                if (rnk[ra] < rnk[rb]) par[ra] = rb;
                else if (rnk[ra] > rnk[rb]) par[rb] = ra;
                else { par[rb] = ra; rnk[ra]++; }
            }

            for (int i = 0; i < allBeds.Count; i++)
                foreach (var cell in allBeds[i].OccupiedRect())
                    for (int d = 0; d < 4; d++)
                    {
                        var adj = cell + GenAdj.CardinalDirections[d];
                        if (cellToBed.TryGetValue(adj, out var nb) && nb != allBeds[i])
                            Union(i, idx[nb]);
                    }

            var rootToGroup = new Dictionary<int, BedGroup>();
            for (int i = 0; i < allBeds.Count; i++)
            {
                int root = Find(i);
                if (!rootToGroup.TryGetValue(root, out var g))
                {
                    g = new BedGroup();
                    rootToGroup[root] = g;
                    allGroups.Add(g);
                }
                g.beds.Add(allBeds[i]);
                bedToGroup[allBeds[i]] = g;
            }

            for (int i = allGroups.Count - 1; i >= 0; i--)
            {
                if (allGroups[i].beds.Count <= 1)
                {
                    // 하렘침대로 지정된 단독 침대는 '자기 자신과의 그룹'으로 유지
                    // → v3 기계장치(lovin'·무드·혼자잠 억제)가 단일 침대에도 적용됨
                    if (allGroups[i].beds.Count == 1 && Comp_HaremBed.IsHaremBed(allGroups[i].beds[0]))
                        continue;

                    for (int j = 0; j < allGroups[i].beds.Count; j++)
                        bedToGroup.Remove(allGroups[i].beds[j]);
                    allGroups.RemoveAt(i);
                }
            }
        }
    }
}
