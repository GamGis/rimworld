using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;
using RimWorld;

namespace CozyCompanions
{
    /// <summary>
    /// 하우스키퍼캣 모드 참고: JobGiver_Work를 상속하여
    /// 바닐라 WorkGiver_CleanFilth → JobDriver_CleanFilth 경로를 그대로 타게 함.
    /// 이렇게 하면 동물도 바닐라 Clean Job을 정상 수행 가능.
    /// </summary>
    public class JobGiver_SpeakiClean : JobGiver_Work
    {
        // 스피키 전용 WorkGiver 목록 (CleanFilth만)
        private List<WorkGiver> cachedWorkGivers;

        private List<WorkGiver> GetWorkGivers()
        {
            if (cachedWorkGivers == null)
            {
                cachedWorkGivers = new List<WorkGiver>();
                WorkGiverDef cleanFilthDef = DefDatabase<WorkGiverDef>.GetNamedSilentFail("CleanFilth");
                if (cleanFilthDef != null)
                {
                    cachedWorkGivers.Add(cleanFilthDef.Worker);
                }
                else
                {
                    Log.Warning("[CozyCompanions] WorkGiverDef 'CleanFilth' not found!");
                }
            }
            return cachedWorkGivers;
        }

        private static readonly HashSet<string> CleanerDefNames = new HashSet<string> { "Speaki", "Crepe" };

        public override ThinkResult TryIssueJobPackage(Pawn pawn, JobIssueParams jobParams)
        {
            // 청소 가능한 마스코트만 처리
            if (pawn.def == null || !CleanerDefNames.Contains(pawn.def.defName))
                return ThinkResult.NoJob;
            if (pawn.Faction == null || !pawn.Faction.IsPlayer)
                return ThinkResult.NoJob;
            if (pawn.Downed || pawn.InMentalState)
                return ThinkResult.NoJob;

            List<WorkGiver> givers = GetWorkGivers();

            for (int i = 0; i < givers.Count; i++)
            {
                WorkGiver giver = givers[i];
                WorkGiver_Scanner scanner = giver as WorkGiver_Scanner;
                if (scanner == null) continue;

                try
                {
                    Job job = null;

                    if (scanner.def.scanThings)
                    {
                        // WorkGiver_CleanFilth는 scanThings = true
                        IEnumerable<Thing> things = scanner.PotentialWorkThingsGlobal(pawn);
                        if (things != null)
                        {
                            Thing closest = GenClosest.ClosestThing_Global_Reachable(
                                pawn.Position,
                                pawn.Map,
                                things,
                                scanner.PathEndMode,
                                TraverseParms.For(pawn, scanner.MaxPathDanger(pawn)),
                                maxDistance: 30f,
                                validator: (Thing t) =>
                                {
                                    if (t.IsForbidden(pawn)) return false;
                                    if (!t.Position.InAllowedArea(pawn)) return false;
                                    return scanner.HasJobOnThing(pawn, t, false);
                                }
                            );

                            if (closest != null)
                            {
                                job = scanner.JobOnThing(pawn, closest, false);
                            }
                        }
                    }

                    if (job != null)
                    {
                        job.locomotionUrgency = LocomotionUrgency.Walk;
                        return new ThinkResult(job, this, giver.def.tagToGive);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"[CozyCompanions] Speaki clean error: {ex}");
                }
            }

            return ThinkResult.NoJob;
        }
    }
}
