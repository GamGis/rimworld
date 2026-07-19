using HarmonyLib;
using RimWorld;
using Verse;

namespace GiverFarewellnReunion
{
    /// <summary>
    /// 기버가 전용 침대(WB_GiverBed)에 누워 있는 동안 '따뜻해서 잠이 잘 와요' 헤디프를 붙인다.
    /// 침대를 벗어나면 제거. TickRare(250틱)마다 기버에 한해 가볍게 검사.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TickRare))]
    public static class Patch_GiverBedCozy
    {
        private static HediffDef _cozy;
        private static HediffDef Cozy =>
            _cozy ?? (_cozy = DefDatabase<HediffDef>.GetNamedSilentFail("WB_GiverBedCozy"));

        static void Postfix(Pawn __instance)
        {
            // 기버만 검사 (다른 폰은 즉시 통과 — 성능 부담 없음)
            if (__instance == null || __instance.def != GiverResurrect.GiverDef) return;
            if (__instance.health == null) return;

            HediffDef cozy = Cozy;
            if (cozy == null) return;

            Building_Bed bed = __instance.CurrentBed();
            bool inGiverBed = bed?.def != null && bed.def.defName == "WB_GiverBed";

            Hediff h = __instance.health.hediffSet.GetFirstHediffOfDef(cozy);
            if (inGiverBed)
            {
                if (h == null) __instance.health.AddHediff(cozy);

                // 실제 수면(자고 있을 때)만 누적 → 침대 각인('흔적 남김' 메시지, 침대당 1회)
                if (bed is Building_GiverBed gb && !__instance.Awake())
                    gb.NotifyGiverSleeping(__instance, 250); // TickRare 간격 ≈ 250틱
            }
            else if (h != null)
            {
                __instance.health.RemoveHediff(h);
            }
        }
    }
}
