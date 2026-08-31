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

            Pawn mascot = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                kind: kindDef,
                faction: null,
                context: PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true
            ));

            if (mascot == null) return false;

            GenSpawn.Spawn(mascot, spawnCell, map, Rot4.Random);

            Log.Message($"[CozyCompanions] Incident: Mascot '{chosen.defName}' spawned at {spawnCell} on map {map.uniqueID}");
            return true;
        }

        /// <summary>
        /// 스폰 가능한 마스코트 후보 목록.
        ///
        /// 제외 조건:
        ///   1. Settings 에서 비활성화
        ///   2. 어떤 맵이든 존재 (야생·길들인 상태 불문)
        ///   3. 맵 밖에 존재 (캐러밴, 수송 포드, 월드 이벤트 등)
        ///
        /// → 도주(DeSpawn)해서 어디에도 없으면 다시 후보에 오른다.
        ///
        /// [순회 방식]
        /// 종전에는 마스코트마다 모든 맵의 폰 목록과 Find.WorldPawns.AllPawnsAlive 를
        /// 각각 다시 훑어, 마스코트 수만큼 전수 검색이 반복됐다. AllPawnsAlive 는 접근할
        /// 때마다 리스트를 새로 만들기 때문에 그 반복이 특히 비쌌다.
        ///
        /// 지금은 맵과 월드를 한 번씩만 훑어 "존재하는 마스코트 종족명" 집합을 만든 뒤,
        /// 후보를 그 집합과 대조한다. 결과는 종전과 같고 비용만 줄어든다.
        /// </summary>
        private List<CozyMascotRegistry.MascotInfo> GetCandidates(Map map)
        {
            HashSet<string> present = CollectPresentMascotDefNames();

            List<CozyMascotRegistry.MascotInfo> result =
                new List<CozyMascotRegistry.MascotInfo>();

            for (int i = 0; i < CozyMascotRegistry.Mascots.Count; i++)
            {
                CozyMascotRegistry.MascotInfo info = CozyMascotRegistry.Mascots[i];

                if (CozyCompanionsMod_Settings.Settings != null
                    && !CozyCompanionsMod_Settings.Settings.IsEnabled(info.defName))
                {
                    continue;
                }

                if (present.Contains(info.defName)) continue;

                result.Add(info);
            }

            return result;
        }

        /// <summary>
        /// 지금 어디에든 존재하는 마스코트의 종족명. 맵과 월드를 한 번씩만 훑는다.
        /// </summary>
        private static HashSet<string> CollectPresentMascotDefNames()
        {
            HashSet<string> present = new HashSet<string>();

            List<Map> maps = Find.Maps;
            if (maps != null)
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    Map m = maps[i];
                    if (m == null) continue;

                    IReadOnlyList<Pawn> spawned = m.mapPawns.AllPawnsSpawned;
                    for (int j = 0; j < spawned.Count; j++)
                    {
                        Pawn pawn = spawned[j];
                        if (pawn == null || pawn.Dead || pawn.def == null) continue;
                        if (CozyMascotRegistry.IsMascot(pawn.def))
                        {
                            present.Add(pawn.def.defName);
                        }
                    }
                }
            }

            // 캐러밴·수송 포드·도주 등으로 맵 밖에 있는 개체. 도주한 마스코트도
            // WorldPawns 에 남을 수 있으므로 중복 스폰을 막으려면 함께 본다.
            if (Find.WorldPawns != null)
            {
                List<Pawn> worldPawns = Find.WorldPawns.AllPawnsAlive;
                for (int i = 0; i < worldPawns.Count; i++)
                {
                    Pawn pawn = worldPawns[i];
                    if (pawn?.def == null) continue;
                    if (CozyMascotRegistry.IsMascot(pawn.def))
                    {
                        present.Add(pawn.def.defName);
                    }
                }
            }

            return present;
        }
    }
}
