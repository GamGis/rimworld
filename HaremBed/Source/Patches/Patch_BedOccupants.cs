using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace HaremBed.Patches
{
    // 하렘침대의 CurOccupants를 확장: 슬롯 2개가 아니라
    // 침대 OccupiedRect 위에 누운 '모든' in-bed 폰을 반환.
    // → v3 로직(GetPartnerInMyBed, GotSomeLovin 확산 등)이 더미 전원을 인식.
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.CurOccupants), MethodType.Getter)]
    public static class Patch_Bed_CurOccupants
    {
        public static IEnumerable<Pawn> Postfix(IEnumerable<Pawn> __result, Building_Bed __instance)
        {
            if (!Comp_HaremBed.IsHaremBed(__instance) || !__instance.Spawned)
            {
                foreach (Pawn p in __result) yield return p;
                yield break;
            }

            HashSet<Pawn> seen = new HashSet<Pawn>();
            foreach (Pawn p in __result)
                if (p != null && seen.Add(p)) yield return p;

            Map map = __instance.Map;
            foreach (IntVec3 cell in __instance.OccupiedRect())
            {
                List<Thing> things = map.thingGrid.ThingsListAt(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    Pawn pawn = things[i] as Pawn;
                    if (pawn != null && pawn.CurJob != null
                        && pawn.GetPosture().InBed() && seen.Add(pawn))
                        yield return pawn;
                }
            }
        }
    }
}
