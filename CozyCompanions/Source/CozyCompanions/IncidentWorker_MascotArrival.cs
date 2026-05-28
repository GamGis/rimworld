using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;
using RimWorld.Planet;

namespace CozyCompanions
{
    public class IncidentWorker_MascotArrival : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            if (map == null) return false;
            return GetCandidates(map).Count > 0;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            if (map == null) return false;

            List<CozyMascotRegistry.MascotInfo> candidates = GetCandidates(map);
            if (candidates.Count == 0) return false;

            CozyMascotRegistry.MascotInfo chosen = candidates.RandomElement();

            PawnKindDef kindDef = DefDatabase<PawnKindDef>.AllDefsListForReading
                .FirstOrDefault(k => k.race != null && k.race.defName == chosen.defName);

            if (kindDef == null)
            {
                Log.Warning($"[CozyCompanions] PawnKindDef not found for mascot '{chosen.defName}'");
                return false;
            }

            IntVec3 spawnCell;
            if (!CellFinder.TryFindRandomCellNear(
                    map.Center, map, Mathf.RoundToInt(map.Size.x * 0.4f),
                    (IntVec3 c) => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    out spawnCell))
            {
                if (!CellFinderLoose.TryGetRandomCellWith(
                        (IntVec3 c) => c.Standable(map) && !c.Fogged(map),
                        map, 1000, out spawnCell))
                {
                    return false;
                }
            }

            Pawn mascot;
            try
            {
                MascotSpawnGuard.AllowMascotSpawn = true;
                mascot = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind: kindDef,
                    faction: null,
                    context: PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true
                ));
            }
            finally
            {
                MascotSpawnGuard.AllowMascotSpawn = false;
            }

            if (mascot == null) return false;

            GenSpawn.Spawn(mascot, spawnCell, map, Rot4.Random);

            Log.Message($"[CozyCompanions] Incident: Mascot '{chosen.defName}' spawned at {spawnCell} on map {map.uniqueID}");
            return true;
        }

        /// <summary>
        /// 스폰 가능한 마스코트 후보 목록.
        /// 
        /// 제외 조건 (3단계):
        ///   1. Settings에서 비활성화
        ///   2. 어떤 맵이든 존재 (야생/길들인 상태 불문)
        ///   3. 맵 외부에 플레이어 소유로 존재 (캐러밴, 수송포드, 월드 이벤트 등)
        /// 
        /// → 도주(DeSpawn)하고 어디에도 없으면 다시 후보에 올라옴.
        /// </summary>
        private List<CozyMascotRegistry.MascotInfo> GetCandidates(Map map)
        {
            List<CozyMascotRegistry.MascotInfo> result = new List<CozyMascotRegistry.MascotInfo>();

            for (int i = 0; i < CozyMascotRegistry.Mascots.Count; i++)
            {
                CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.Mascots[i];

                // 1. Settings 비활성화 체크
                if (CozyCompanionsMod_Settings.Settings != null
                    && !CozyCompanionsMod_Settings.Settings.IsEnabled(info.defName))
                    continue;

                // 2. 어떤 맵이든 존재하면 제외 (야생이든 길들인 상태든)
                bool existsOnAnyMap = false;
                List<Map> maps = Find.Maps;
                for (int j = 0; j < maps.Count; j++)
                {
                    if (maps[j] != null && CozyMascotRegistry.MascotExistsOnMap(maps[j], info.defName))
                    {
                        existsOnAnyMap = true;
                        break;
                    }
                }
                if (existsOnAnyMap) continue;

                // 3. 맵 외부 (캐러밴, 수송포드, 월드 이벤트 등)에 플레이어 소유로 존재하면 제외
                //    Find.WorldPawns.AllPawnsAlive: 1.6 안정 API, 가장 넓은 범위
                bool ownedOffMap = false;
                if (Find.WorldPawns != null)
                {
                    List<Pawn> worldPawns = Find.WorldPawns.AllPawnsAlive;
                    for (int k = 0; k < worldPawns.Count; k++)
                    {
                        Pawn p = worldPawns[k];
                        if (p.def != null && p.def.defName == info.defName
                            && p.Faction != null && p.Faction.IsPlayer)
                        {
                            ownedOffMap = true;
                            break;
                        }
                    }
                }
                if (ownedOffMap) continue;

                result.Add(info);
            }

            return result;
        }
    }
}
