using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;
using RimWorld;
using HarmonyLib;

namespace CozyCompanions
{
    // ========================================================================
    // 청소 마스코트 공용 유틸
    // ========================================================================
    public static class CleaningMascotUtil
    {
        private static readonly HashSet<string> CleanerDefNames = new HashSet<string> { "Speaki", "Crepe" };

        public static bool IsCleaningMascot(Pawn pawn)
        {
            if (pawn == null || pawn.def == null) return false;
            return CleanerDefNames.Contains(pawn.def.defName);
        }

        /// <summary>
        /// 마스코트별 청소 Hediff defName 반환.
        /// </summary>
        public static string GetCleaningHediffDefName(Pawn pawn)
        {
            if (pawn.def.defName == "Crepe") return "Cozy_CrepeCleaning";
            return "Cozy_SpeakiCleaning"; // 스피키 기본값
        }
    }

    // ========================================================================
    // 패치 6: 청소 마스코트 — 청소 중 Hediff 부착/제거
    // ========================================================================
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    public static class Patch_JobTracker_StartJob_CleanerHediff
    {
        public static void Postfix(Pawn_JobTracker __instance, Job newJob)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (!CleaningMascotUtil.IsCleaningMascot(pawn)) return;
            if (pawn.Faction == null || !pawn.Faction.IsPlayer) return;

            string hediffName = CleaningMascotUtil.GetCleaningHediffDefName(pawn);
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
            if (hediffDef == null) return;

            if (newJob?.def == JobDefOf.Clean)
            {
                if (!pawn.health.hediffSet.HasHediff(hediffDef))
                {
                    pawn.health.AddHediff(hediffDef);
                }
            }
            else
            {
                Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }

    // ========================================================================
    // 패치 7: 청소 마스코트 — Job 종료 시 Hediff 제거 (안전망)
    // ========================================================================
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob))]
    public static class Patch_JobTracker_EndJob_CleanerHediff
    {
        public static void Postfix(Pawn_JobTracker __instance)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (!CleaningMascotUtil.IsCleaningMascot(pawn)) return;

            string hediffName = CleaningMascotUtil.GetCleaningHediffDefName(pawn);
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
            if (hediffDef == null) return;

            if (__instance.curJob?.def != JobDefOf.Clean)
            {
                Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                if (hediff != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
