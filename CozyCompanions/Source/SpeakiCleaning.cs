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

        // StartJob, EndCurrentJob 패치가 모든 폰의 잡마다 부른다. Def 참조 집합으로 찾는다.
        private static HashSet<ThingDef> cleanerDefs;

        public static bool IsCleaningMascot(Pawn pawn)
        {
            if (pawn == null || pawn.def == null) return false;
            if (cleanerDefs == null)
            {
                if (!PlayDataLoader.Loaded) return CleanerDefNames.Contains(pawn.def.defName);

                var resolved = new HashSet<ThingDef>();
                foreach (string defName in CleanerDefNames)
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                    if (def != null) resolved.Add(def);
                }
                cleanerDefs = resolved;
            }
            return cleanerDefs.Contains(pawn.def);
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
        public static void Postfix(Pawn_JobTracker __instance, Job newJob, Pawn ___pawn)
        {
            if (!CleaningMascotUtil.IsCleaningMascot(___pawn)) return;
            if (___pawn.Faction == null || !___pawn.Faction.IsPlayer) return;

            string hediffName = CleaningMascotUtil.GetCleaningHediffDefName(___pawn);
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
            if (hediffDef == null) return;

            if (newJob?.def == JobDefOf.Clean)
            {
                if (!___pawn.health.hediffSet.HasHediff(hediffDef))
                {
                    ___pawn.health.AddHediff(hediffDef);
                }
            }
            else
            {
                Hediff hediff = ___pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                if (hediff != null)
                {
                    ___pawn.health.RemoveHediff(hediff);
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
        public static void Postfix(Pawn_JobTracker __instance, Pawn ___pawn)
        {
            if (!CleaningMascotUtil.IsCleaningMascot(___pawn)) return;

            string hediffName = CleaningMascotUtil.GetCleaningHediffDefName(___pawn);
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
            if (hediffDef == null) return;

            if (__instance.curJob?.def != JobDefOf.Clean)
            {
                Hediff hediff = ___pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                if (hediff != null)
                {
                    ___pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
