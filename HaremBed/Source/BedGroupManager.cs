using RimWorld;
using Verse;

namespace HaremBed
{
    public class BedGroupManager : MapComponent
    {
        private readonly System.Collections.Generic.Dictionary<Building_Bed, BedGroup> bedToGroup =
            new System.Collections.Generic.Dictionary<Building_Bed, BedGroup>();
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
