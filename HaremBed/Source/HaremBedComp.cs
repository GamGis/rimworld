using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace HaremBed
{
    public class CompProperties_HaremBed : CompProperties
    {
        public CompProperties_HaremBed() { compClass = typeof(Comp_HaremBed); }
    }

    // 침대를 '하렘침대'로 지정하는 컴포넌트 + 기즈모 토글.
    public class Comp_HaremBed : ThingComp
    {
        public bool isHaremBed;

        private Building_Bed Bed => parent as Building_Bed;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref isHaremBed, "haremBed_isHaremBed", false);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Building_Bed bed = Bed;
            if (bed == null || bed.Faction != Faction.OfPlayer) yield break;
            if (bed.def.building == null || !bed.def.building.bed_humanlike) yield break;

            yield return new Command_Toggle
            {
                defaultLabel = "HaremBed_ToggleLabel".Translate(),
                defaultDesc = "HaremBed_ToggleDesc".Translate(),
                // 임시 아이콘(바닐라) — 추후 전용 텍스쳐로 교체 가능
                icon = ContentFinder<Texture2D>.Get("UI/Commands/ForPrisoners", true),
                isActive = () => isHaremBed,
                toggleAction = delegate
                {
                    isHaremBed = !isHaremBed;
                    bed.Map?.GetComponent<BedGroupManager>()?.SetDirty();
                }
            };
        }

        public static bool IsHaremBed(Building_Bed bed)
        {
            if (bed == null) return false;
            Comp_HaremBed comp = bed.GetComp<Comp_HaremBed>();
            return comp != null && comp.isHaremBed;
        }
    }
}
