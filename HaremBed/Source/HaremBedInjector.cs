using System.Collections.Generic;
using RimWorld;
using Verse;

namespace HaremBed
{
    // 모든 휴머노이드 침대 ThingDef에 Comp_HaremBed를 주입 (바닐라+모드 침대 커버).
    // def.comps를 수정하므로 세이브 로드 시 침대 재생성에도 반영됨.
    [StaticConstructorOnStartup]
    public static class HaremBedInjector
    {
        static HaremBedInjector()
        {
            int count = 0;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.thingClass == null) continue;
                if (!typeof(Building_Bed).IsAssignableFrom(def.thingClass)) continue;
                if (def.building == null || !def.building.bed_humanlike) continue;
                if (def.HasComp(typeof(Comp_HaremBed))) continue;

                if (def.comps == null) def.comps = new List<CompProperties>();
                def.comps.Add(new CompProperties_HaremBed());
                count++;
            }
            Log.Message("[HaremBed] HaremBed comp injected into " + count + " bed defs.");
        }
    }
}
