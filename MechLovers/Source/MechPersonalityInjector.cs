using System.Collections.Generic;
using Verse;

namespace MechLovers
{
    // 모든 기계 ThingDef에 성격 Comp를 런타임 주입 (XML 일일이 패치 불필요)
    [StaticConstructorOnStartup]
    public static class MechPersonalityInjector
    {
        static MechPersonalityInjector()
        {
            foreach (ThingDef td in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (td.race == null || !td.race.IsMechanoid) continue;
                if (td.comps == null) td.comps = new List<CompProperties>();

                bool has = false;
                for (int i = 0; i < td.comps.Count; i++)
                {
                    if (td.comps[i] is CompProperties_MechPersonality) { has = true; break; }
                }
                if (!has) td.comps.Add(new CompProperties_MechPersonality());
            }
        }
    }
}
