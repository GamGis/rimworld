using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace GravshipGarden
{
    public class CompProperties_FishFry : CompProperties
    {
        public CompProperties_FishFry()
        {
            compClass = typeof(CompFishFry);
        }
    }

    // 치어 꾸러미에 "방류" 기즈모를 붙인다.
    //
    // 바닐라 `CompPlantable` 을 상속하지 않는 이유는 그쪽 잡 드라이버가 식물 전용이기 때문이다.
    // `JobDriver_PlantSeed` 는 `job.plantDefToSow.CanEverPlantAt(...)` 와
    // `PlantUtility.AdjacentSowBlocker(...)` 로 실패 조건을 건다. 물 칸은 식물을 심을 수 없으므로
    // 무엇을 넘겨도 즉시 실패한다. 그래서 같은 조작감만 가져오고 잡은 따로 둔다.
    public class CompFishFry : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (!ModsConfig.OdysseyActive)
            {
                yield break;
            }

            if (parent.MapHeld == null || parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            var command = new Command_Action
            {
                defaultLabel = "GG_FishFry_Gizmo".Translate(),
                defaultDesc = "GG_FishFry_Gizmo_Desc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Install", false),
                action = BeginTargeting
            };

            yield return command;
        }

        private void BeginTargeting()
        {
            Map map = parent.MapHeld;
            if (map == null)
            {
                return;
            }

            var parameters = new TargetingParameters
            {
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                canTargetLocations = true,
                validator = target =>
                    target.Cell.IsValid
                    && FishFryUtility.CanReleaseAt(target.Cell, map).Accepted
            };

            Find.Targeter.BeginTargeting(
                parameters,
                delegate (LocalTargetInfo chosen) { OnCellChosen(chosen.Cell, map); },
                null, null, null, null,
                null, true, null, null);
        }

        private void OnCellChosen(IntVec3 cell, Map map)
        {
            AcceptanceReport report = FishFryUtility.CanReleaseAt(cell, map);
            if (!report.Accepted)
            {
                Messages.Message(
                    report.Reason.NullOrEmpty()
                        ? "GG_FishFry_NotWater".Translate().ToString()
                        : report.Reason,
                    new TargetInfo(cell, map),
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            // 가장 가까운 일할 수 있는 정착민에게 맡긴다. 운반과 동일한 기준이다.
            Pawn worker = FindWorker(cell, map);
            if (worker == null)
            {
                Messages.Message(
                    "GG_FishFry_NoWorker".Translate(),
                    new TargetInfo(cell, map),
                    MessageTypeDefOf.RejectInput,
                    false);
                return;
            }

            Job job = JobMaker.MakeJob(GG_JobDefOf.GG_ReleaseFishFry, parent, cell);
            job.count = 1;
            worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private Pawn FindWorker(IntVec3 cell, Map map)
        {
            Pawn best = null;
            float bestDist = float.MaxValue;

            foreach (Pawn candidate in map.mapPawns.FreeColonistsSpawned)
            {
                if (candidate.Downed || candidate.InMentalState)
                {
                    continue;
                }

                if (!candidate.CanReserveAndReach(
                        parent, PathEndMode.ClosestTouch, Danger.Deadly))
                {
                    continue;
                }

                if (!candidate.CanReach(cell, PathEndMode.Touch, Danger.Deadly))
                {
                    continue;
                }

                float dist = candidate.Position.DistanceToSquared(cell);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = candidate;
                }
            }

            return best;
        }
    }

    [DefOf]
    public static class GG_JobDefOf
    {
        public static JobDef GG_ReleaseFishFry;

        static GG_JobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(GG_JobDefOf));
        }
    }
}
