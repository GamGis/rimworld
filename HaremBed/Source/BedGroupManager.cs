using RimWorld;
using Verse;

namespace HaremBed
{
    public class BedGroupManager : MapComponent
    {
        private readonly System.Collections.Generic.Dictionary<Building_Bed, BedGroup> bedToGroup =
            new System.Collections.Generic.Dictionary<Building_Bed, BedGroup>();
        private bool dirty = true;
        private System.Collections.Generic.List<Building_Bed> pendingReconcile;

        public BedGroupManager(Map map) : base(map)
        {
            // 세이브를 불러오거나 새 게임을 시작할 때 이전 게임의 침대와 폰을 붙든
            // 정적 캐시를 비운다. 플레이 중 새 지도가 생길 때는 건드리지 않는다.
            if (Current.ProgramState != ProgramState.Playing)
            {
                HaremBedUtil.ClearStaticCaches();
            }
        }

        public void QueueReconcile(Building_Bed bed)
        {
            if (bed == null) return;
            if (pendingReconcile == null)
                pendingReconcile = new System.Collections.Generic.List<Building_Bed>();
            if (!pendingReconcile.Contains(bed)) pendingReconcile.Add(bed);
        }

        public override void MapComponentTick()
        {
            if (pendingReconcile == null || pendingReconcile.Count == 0) return;

            // 판정이 배정을 바꾸며 다시 예약할 수 있으므로 목록을 떼어 놓고 돈다.
            var beds = pendingReconcile;
            pendingReconcile = null;
            for (int i = 0; i < beds.Count; i++)
            {
                Building_Bed bed = beds[i];
                if (bed != null && bed.Spawned && bed.Map == map
                    && Comp_HaremBed.IsHaremBed(bed))
                    bed.GetComp<Comp_HaremBed>()?.ReconcileLoveAssignments();
            }
        }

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

            foreach (var b in map.listerBuildings.AllBuildingsColonistOfClass<Building_Bed>())
            {
                if (b.def.building.bed_humanlike && b.SleepingSlotsCount >= 2
                    && Comp_HaremBed.IsHaremBed(b))
                {
                    var group = new BedGroup();
                    group.beds.Add(b);
                    bedToGroup.Add(b, group);
                }
            }
        }
    }
}
